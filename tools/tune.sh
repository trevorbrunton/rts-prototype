#!/bin/zsh
# LLM tuning loop for self-play. See docs/selfplay/tuning/README.md.
#   tools/tune.sh build
#   tools/tune.sh estimate --phase balance
#   tools/tune.sh round --round 1 --phase balance --provider claude-cli --budget 6
#   tools/tune.sh catalog
PYTHONPATH="$(cd "$(dirname "$0")" && pwd)${PYTHONPATH:+:$PYTHONPATH}" exec python3 -m tune "$@"
