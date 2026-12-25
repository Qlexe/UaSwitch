#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
: "${GITHUB_OUTPUT:?Run through the fork-sync workflow}"
: "${GH_TOKEN:?Missing GitHub Actions token}"
repo=Qlexe/UaSwitch
base=plus
git config user.name 'github-actions[bot]'
git config user.email '41898282+github-actions[bot]@users.noreply.github.com'
git fetch --no-tags origin "refs/heads/$base:refs/remotes/origin/$base"
base_sha=$(git rev-parse "origin/$base")
test "$(git rev-parse HEAD)" = "$base_sha" || { echo 'Base moved; retry from latest plus.' >&2; exit 1; }

tag=$(gh api repos/uaswitch/UaSwitch/releases/latest --jq '.tag_name')
old_tag=$(python3 -c 'import json; print(json.load(open("fork/upstream.json"))["tag"])')
old_sha=$(python3 -c 'import json; print(json.load(open("fork/upstream.json"))["commit"])')
if [[ ! $tag =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ || ! $old_tag =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ || ! $old_sha =~ ^[a-f0-9]{40}$ ]]; then
    echo 'Unexpected upstream release metadata' >&2
    exit 1
fi
git merge-base --is-ancestor "$old_sha" HEAD
if ! python3 - "$tag" "$old_tag" <<'PY'
import sys
def version(s): return tuple(map(int, s[1:].split(".")))
sys.exit(0 if version(sys.argv[1]) > version(sys.argv[2]) else 1)
PY
then
    echo 'No newer stable release.'
    echo 'changed=false' >> "$GITHUB_OUTPUT"
    exit 0
fi

# Only integrate one release at a time so changes can be reviewed.
if [[ $(gh pr list --repo "$repo" --base "$base" --state open --json headRefName --jq '[.[] | select(.headRefName | startswith("sync/"))] | length') != 0 ]]; then
    echo 'An upstream integration PR is already open.'
    echo 'changed=false' >> "$GITHUB_OUTPUT"
    exit 0
fi

git fetch --no-tags https://github.com/uaswitch/UaSwitch.git "refs/tags/$tag"
new_sha=$(git rev-parse 'FETCH_HEAD^{commit}')
git merge-base --is-ancestor "$old_sha" "$new_sha" || { echo 'Upstream release history changed; investigate.' >&2; exit 1; }
git push origin "$new_sha:refs/heads/upstream"
branch="sync/$tag-${base_sha:0:12}"

# Resume a previously prepared candidate (e.g. after PR-creation permission errors).
if git ls-remote --exit-code origin "refs/heads/$branch" >/dev/null; then
    git fetch --no-tags origin "refs/heads/$branch"
    git checkout --detach FETCH_HEAD
    git merge-base --is-ancestor "$base_sha" HEAD
    git merge-base --is-ancestor "$new_sha" HEAD
    python3 - "$tag" "$new_sha" <<'PY'
import json, sys
meta = json.load(open("fork/upstream.json"))
assert meta == {"repository": "uaswitch/UaSwitch", "tag": sys.argv[1], "commit": sys.argv[2]}
PY
else
    rc=$?
    test "$rc" -eq 2
    if ! git merge --no-ff --no-commit "$new_sha"; then
        echo 'Merge conflict. Files requiring review:' >&2
        git diff --name-only --diff-filter=U
        if [[ -n ${GITHUB_STEP_SUMMARY:-} ]]; then
            echo "## Merge conflict for $tag" >> "$GITHUB_STEP_SUMMARY"
            git diff --name-only --diff-filter=U | sed 's/^/- /' >> "$GITHUB_STEP_SUMMARY"
        fi
        git merge --abort || true
        exit 1
    fi
    # Use validated inputs, without running any code from the merged release.
    python3 - "$tag" "$new_sha" <<'PY'
import json, sys
from pathlib import Path
Path("fork/upstream.json").write_text(json.dumps({"repository":"uaswitch/UaSwitch","tag":sys.argv[1],"commit":sys.argv[2]}, indent=2) + "\n")
PY
    git add fork/upstream.json
    git commit -m "Merge upstream stable $tag"
    git push origin "HEAD:refs/heads/$branch"
fi

{
    echo 'changed=true'
    echo "tag=$tag"
    echo "branch=$branch"
    echo "sha=$(git rev-parse HEAD)"
} >> "$GITHUB_OUTPUT"
