#!/usr/bin/env bash
# Downloads the ranked arXiv papers (docs/research/arxiv/papers.tsv) into docs/research/arxiv/pdf/.
# CC BY papers may be committed; the others are kept for reading only (git-ignored, see .gitignore).
# Run on a machine that can reach arxiv.org (the Mac's own terminal). Polite: one request every 3 s.
set -euo pipefail
cd "$(dirname "$0")/.."
dir=docs/research/arxiv/pdf
mkdir -p "$dir"
failed=0
[ -r docs/research/arxiv/papers.tsv ] || { echo "cannot read docs/research/arxiv/papers.tsv" >&2; exit 1; }
while IFS=$'\t' read -r n id year licence _; do
  case "$licence" in CC-BY-4.0) name="$id.pdf" ;; *) name="$id.local.pdf" ;; esac
  out="$dir/$name"
  if [ -s "$out" ]; then echo "have  $name"; continue; fi
  echo "fetch $name ($licence)"
  # download to a .part file and keep it only if it really is a PDF (arXiv can answer 200 with an HTML page)
  if curl -fsSL -A "rts-prototype-paper-fetch" -o "$out.part" "https://arxiv.org/pdf/$id" \
      && [ "$(head -c4 "$out.part")" = "%PDF" ]; then
    mv "$out.part" "$out"
  else
    echo "  failed: $id"; rm -f "$out.part"; failed=$((failed + 1))
  fi
  sleep 3
done < <(grep -v '^#' docs/research/arxiv/papers.tsv)
rm -f "$dir"/*.part
echo "Commit only the CC BY files: cd \"\$(git rev-parse --show-toplevel)\" && git add $dir/*[0-9].pdf"
if [ "$failed" -gt 0 ]; then echo "$failed download(s) failed; run again to retry." >&2; exit 1; fi
