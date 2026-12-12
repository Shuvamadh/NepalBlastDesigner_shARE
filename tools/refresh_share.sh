#!/usr/bin/env bash
# Re-snapshot master of the private NepalBlastDesigner repo into this share repo
# as ONE new commit containing only the main code (no history, no work branches,
# no private field data, no reference PDFs, no archives).
#
# Usage (run from anywhere inside a clone of NepalBlastDesigner-share):
#   bash tools/refresh_share.sh            # snapshot, commit, push
#   bash tools/refresh_share.sh --no-push  # snapshot and commit only
set -euo pipefail

SOURCE_URL="${SOURCE_URL:-https://github.com/Shuvamadh/NepalBlastDesigner.git}"
SOURCE_BRANCH="${SOURCE_BRANCH:-master}"

# Paths copied from master. Everything else is left out on purpose.
KEEP=(
  src
  tests
  NepalBlastDesigner.sln
  global.json
  Directory.Build.props
  NuGet.Config
  .gitattributes
  .editorconfig
  .gitignore
  README.md
  docs/ENGINEERING_STANDARDS.md
  docs/WARNING_CODES.md
  docs/CATALOGUES_AND_SITE_DELAYS.md
  docs/SMALL_RELIEF_PARALLEL_CUT.md
  docs/user
  verification/expected_oracle.csv
  verification/baselines
  verification/oracle.py
  THIRD_PARTY_NOTICES.md
  licenses
  packaging
  scripts/fetch_sim_tools.ps1
  scripts/sim-tools.lock
)

SHARE_ROOT="$(git rev-parse --show-toplevel)"
SCRIPT_REL="tools/refresh_share.sh"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

git clone --quiet --depth 1 --branch "$SOURCE_BRANCH" "$SOURCE_URL" "$TMP/src"
SHA="$(git -C "$TMP/src" rev-parse --short HEAD)"

# Wipe the share working tree (keep .git and this script), then copy the keep list.
cd "$SHARE_ROOT"
find . -mindepth 1 -maxdepth 1 ! -name .git ! -name .github ! -name tools -exec rm -rf {} +
for p in "${KEEP[@]}"; do
  if [ -e "$TMP/src/$p" ]; then
    mkdir -p "$(dirname "$p")"
    cp -a "$TMP/src/$p" "$p"
  else
    echo "warning: $p not found on $SOURCE_BRANCH, skipped" >&2
  fi
done

# verify-matrix needs the acceptance log. Copy only the ACCEPT lines, without names or notes.
{
  printf '# Defect ledger (shared snapshot)\n\nOnly the acceptance counts used by `--verify-matrix --allow-known-fails` are kept here.\n\n## Acceptance log\n\n'
  grep -E '^- ACCEPT [A-Za-z0-9]+: count=[0-9]+' "$TMP/src/DEFECT_LEDGER.md" \
    | sed -E 's/^- ACCEPT ([A-Za-z0-9]+): count=([0-9]+), ([A-Z]+-[0-9]+).*/- ACCEPT \1: count=\2, \3, owner - accepted known finding (see main repo)./'
} > DEFECT_LEDGER.md

# Remove names of real field projects and people from the public copy.
git ls-files -co --exclude-standard -- . ':!tools' | while read -r f; do
  grep -Iq . "$f" 2>/dev/null || continue
  sed -i -E 's/ \(C[L]AUDE\.md, core rules\)/ (engineering standards)/g; s/,? *agent `\.c[l]aude\/agents\/[^`]*`//g; s/C[L]AUDE\.md/AGENTS.md/g; s/UT1-style/field-style/g; s/Seti-HRT/trial-workbook/g; s/\bSeti workbook/trial workbook/g; s/\bSeti\b/field/g' "$f"
done
PRIVATE_NAMES='Cl[a]ude|Anth[r]opic|UT1|Doosan|Malun|Dona|CEC|Seti|Tanahu|Tamakoshi|Jagadulla|Solu|Shuvam|AAYU'
if grep -rIn -w -i -E "$PRIVATE_NAMES" --exclude-dir=.git --exclude-dir=.github --exclude-dir=tools . ; then
  echo "error: private names found above; fix the replacements before sharing." >&2
  exit 1
fi

# Short note at the top of the README for readers of the share copy.
{
  printf '> **Shared snapshot.** This repository holds only the main source code of NepalBlastDesigner, taken from `%s` at commit `%s`. Work branches, history, internal notes, private field data and reference PDFs are not included, so a few links and scripts mentioned below are absent here.\n>\n> **Just want to run it?** Go to [Releases](../../releases), download the newest `TUNDRA-beta-...-win-x64.zip`, extract it and run `NepalBlastDesigner.UI.exe` (Windows 10/11, 64-bit, no install). If SmartScreen warns, click More info > Run anyway.\n\n' "$SOURCE_BRANCH" "$SHA"
  sed "1s/^\xEF\xBB\xBF//" README.md
} > README.md.tmp && mv README.md.tmp README.md

git add -A
if git diff --cached --quiet; then
  echo "No changes since the last snapshot."
  exit 0
fi
git commit --quiet -m "Snapshot of $SOURCE_BRANCH at $SHA"
echo "Committed snapshot of $SOURCE_BRANCH at $SHA."
if [ "${1:-}" != "--no-push" ]; then
  git push origin HEAD
fi
