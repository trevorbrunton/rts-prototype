"""The model that proposes tweaks. Every call goes through a Budget, which refuses a call once the round's
spending limit is reached. Providers:
  claude-cli   the Claude Code CLI on this Mac (`claude -p`): uses the signed-in Claude account, no API key
  anthropic    the Anthropic API through the official SDK (needs `pip install -U anthropic` and a key or `ant auth login`)
  replay:FILE  a saved reply (tests, re-running a round without asking again)
"""
import json
import os
import subprocess
import tempfile

from .proposals import extract_json

# $ per million tokens (input, output), first-party API rates
PRICES = {
    "claude-opus-5-5": (4.0, 20.0),
    "claude-sonnet-5-5": (2.0, 10.0),
    "claude-haiku-5-5": (0.10, 0.50),
    "claude-fable-5-2": (8.0, 40.0),
}


class BudgetExceeded(RuntimeError):
    pass


class CallFailed(RuntimeError):
    """A model call that failed after it may have cost money (refusal, CLI error): the cost still counts."""

    def __init__(self, message, cost=0.0):
        super().__init__(message)
        self.cost = float(cost or 0.0)


class Budget:
    def __init__(self, limit_usd):
        self.limit, self.spent, self.calls = float(limit_usd), 0.0, 0

    @property
    def left(self):
        return max(0.0, self.limit - self.spent)

    def check(self):
        if self.spent >= self.limit:
            raise BudgetExceeded(f"LLM budget used up: ${self.spent:.2f} of ${self.limit:.2f}")

    def add(self, cost):
        self.spent += float(cost or 0.0)
        self.calls += 1


def anthropic_cost(model, input_tokens, output_tokens):
    pin, pout = PRICES.get(model, PRICES["claude-opus-5-5"])
    return input_tokens / 1e6 * pin + output_tokens / 1e6 * pout


class Provider:
    name = "provider"

    def ask(self, system, user, schema, budget):
        """The model's reply as a dict. Refused if the budget is used up; the call's cost is added to it."""
        budget.check()
        try:
            text, cost = self._call(system, user, schema, budget.left) if self._takes_limit() else self._call(system, user, schema)
        except CallFailed as e:
            budget.add(e.cost)
            raise
        budget.add(cost)
        return extract_json(text)

    def _takes_limit(self):
        return False

    def _call(self, system, user, schema, *limit):
        raise NotImplementedError


class ClaudeCLIProvider(Provider):
    """`claude -p` with structured output, no tools that run commands, and the round's remaining budget as a cap."""
    name = "claude-cli"

    def __init__(self, model="opus", binary="claude"):
        self.model, self.binary = model, binary

    def command(self, schema, max_usd=None, system=None):
        # isolated: no tools that run commands, no MCP servers, skills or slash commands, no project or user
        # settings, nothing saved; the system text goes in as the system prompt
        cmd = [self.binary, "-p", "--output-format", "json", "--json-schema", json.dumps(schema),
               "--model", self.model, "--restricted", "--strict-mcp-config", "--setting-sources", "project",
               "--disable-slash-commands", "--no-session-persistence"]
        if system:
            cmd += ["--system-prompt", system]
        if max_usd is not None:
            cmd += ["--max-budget-usd", f"{max_usd:.2f}"]
        return cmd

    @staticmethod
    def read_reply(stdout):
        out = json.loads(stdout)
        if out.get("is_error"):
            raise CallFailed("claude -p failed: " + str(out.get("result", ""))[:500], out.get("total_cost_usd"))
        body = out.get("structured_output")
        text = json.dumps(body) if body is not None else out.get("result", "")
        return text, float(out.get("total_cost_usd") or 0.0)

    def _takes_limit(self):
        return True

    def _call(self, system, user, schema, limit=None):
        # run from an empty folder so no project instructions are picked up
        with tempfile.TemporaryDirectory() as d:
            r = subprocess.run(self.command(schema, limit, system), input=user, capture_output=True, text=True, cwd=d, timeout=1800)
        try:
            return self.read_reply(r.stdout)
        except (json.JSONDecodeError, ValueError):
            raise CallFailed(f"claude -p exited {r.returncode} without a readable reply: {(r.stderr or r.stdout)[:500]}")


class AnthropicProvider(Provider):
    """The Messages API with structured output; refusals fall back to another model on the server. Output is capped
    so that a reply of the full length stays inside the budget left, at the requested model's prices. The cost
    recorded is at the serving model's prices, since a fallback may have served it."""
    name = "anthropic"
    MAX_TOKENS = 64000

    def __init__(self, model="claude-opus-5-5", effort="high"):
        self.model, self.effort = model, effort

    @staticmethod
    def affordable_max_tokens(model, left_usd, input_chars):
        pin, pout = PRICES.get(model, PRICES["claude-opus-5-5"])
        input_cost = input_chars / 3.0 / 1e6 * pin   # about 3 characters a token, rounded toward more tokens
        n = int((left_usd - input_cost) / pout * 1e6)
        return max(0, min(AnthropicProvider.MAX_TOKENS, n))

    def _takes_limit(self):
        return True

    def _call(self, system, user, schema, limit=None):
        import anthropic  # only needed for this provider
        max_tokens = self.affordable_max_tokens(self.model, limit if limit is not None else 1e9, len(system) + len(user) + len(json.dumps(schema)))
        if max_tokens < 4000:
            raise CallFailed(f"budget left (${limit:.2f}) is too small for a useful reply")
        client = anthropic.Anthropic()
        with client.beta.messages.stream(
            model=self.model,
            max_tokens=max_tokens,
            system=system,
            messages=[{"role": "user", "content": user}],
            output_config={"effort": self.effort, "format": {"type": "json_schema", "schema": schema}},
            betas=["server-side-fallback-2026-07-01"],
            fallbacks="default",
        ) as stream:
            msg = stream.get_final_message()
        served = getattr(msg, "model", None) or self.model   # a fallback may have served it, at its own price
        cost = anthropic_cost(served if served in PRICES else self.model, msg.usage.input_tokens, msg.usage.output_tokens)
        if msg.stop_reason == "refusal":
            raise CallFailed(f"the model declined (category {getattr(msg.stop_details, 'category', None)})", cost)
        text = next((b.text for b in msg.content if b.type == "text"), "")
        return text, cost


class ReplayProvider(Provider):
    name = "replay"

    def __init__(self, path):
        self.path = path

    def _call(self, system, user, schema, *limit):
        with open(self.path) as f:
            return f.read(), 0.0


def make(spec, model=None):
    if spec == "claude-cli":
        return ClaudeCLIProvider(model or "opus")
    if spec == "anthropic":
        return AnthropicProvider(model or "claude-opus-5-5")
    if spec.startswith("replay:"):
        return ReplayProvider(os.path.expanduser(spec[7:]))
    raise ValueError(f"unknown provider {spec!r} (claude-cli, anthropic, replay:FILE)")
