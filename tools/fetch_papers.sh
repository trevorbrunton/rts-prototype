#!/usr/bin/env bash
# Downloads the ranked arXiv papers (docs/research/arxiv/papers.tsv) into docs/research/arxiv/pdf/.
# CC BY papers may be committed; the others are kept for reading only (git-ignored, see .gitignore).
# Run on a machine that can reach arxiv.org (the Mac's own terminal). Polite: one request every 3 s.
set -euo pipefail
cd "$(dirname "$0")/.."
dir=docs/research/arxiv/pdf
mkdir -p "$dir"
grep -v '^#' docs/research/arxiv/papers.tsv | while IFS=$'\t' read -r n id year licence _; do
  case "$licence" in CC-BY-4.0) name="$id.pdf" ;; *) name="$id.local.pdf" ;; esac
  out="$dir/$name"
  if [ -s "$out" ]; then echo "have  $name"; continue; fi
  echo "fetch $name ($licence)"
  curl -fsSL -A "rts-prototype-paper-fetch" -o "$out" "https://arxiv.org/pdf/$id" || { echo "  failed: $id"; rm -f "$out"; }
  sleep 3
done
echo "Done. Commit only the CC BY files: git add $dir/*[0-9].pdf"
