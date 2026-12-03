#!/bin/zsh
# LLM tuning loop for self-play. See docs/selfplay/tuning/README.md.
#   tools/tune.sh build
#   tools/tune.sh estimate --phase balance
#   tools/tune.sh round --round 1 --phase balance --provider claude-cli --budget 6
#   tools/tune.sh catalog
#   tools/tune.sh league --rival rhee --hours 8      (ML phase 3, overnight; see docs/selfplay/league/README.md)
#   tools/tune.sh balance --dials seamkin.purl.ore:60:90 --hours 6   (dial search to a win-rate target; see docs/selfplay/tuning/balance.md)
PYTHONPATH="$(cd "$(dirname "$0")" && pwd)${PYTHONPATH:+:$PYTHONPATH}" exec python3 -m tune "$@"
