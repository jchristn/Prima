#!/usr/bin/env bash
# Sends changes made in third_party/TorchSharp upstream as a branch on your TorchSharp fork.
#
#   eng/torchsharp/upstream.sh <branch> <prima-commit>... [--pr]
#
# Each Prima commit is turned into a patch relative to third_party/TorchSharp, applied with 'git am' on top of
# dotnet/TorchSharp's main branch in a work clone (third_party/TorchSharp/bin/upstream, git-ignored), and pushed to
# <branch> on your fork. Authorship and commit messages are kept. With --pr, also
# opens a pull request against dotnet/TorchSharp with the GitHub CLI (title and body from the first commit;
# edit it on GitHub afterwards if needed).
#
# Environment: TORCHSHARP_FORK (default: <your GitHub login>/TorchSharp), TORCHSHARP_UPSTREAM (default dotnet/TorchSharp).
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
UPSTREAM="${TORCHSHARP_UPSTREAM:-dotnet/TorchSharp}"
PR=0; BRANCH=""; COMMITS=()
for arg in "$@"; do
  case "$arg" in
    --pr) PR=1 ;;
    -h|--help) sed -n '2,13p' "$0"; exit 0 ;;
    *) if [ -z "$BRANCH" ]; then BRANCH="$arg"; else COMMITS+=("$arg"); fi ;;
  esac
done
[ -n "$BRANCH" ] && [ "${#COMMITS[@]}" -gt 0 ] || { sed -n '2,13p' "$0"; exit 2; }
FORK="${TORCHSHARP_FORK:-$(gh api user --jq .login)/TorchSharp}"
WORK="$ROOT/third_party/TorchSharp/bin/upstream"
PATCHES="$(mktemp -d)"

for c in "${COMMITS[@]}"; do
  git -C "$ROOT" diff --quiet "$c^" "$c" -- third_party/TorchSharp && { echo "$c does not change third_party/TorchSharp" >&2; exit 1; }
  git -C "$ROOT" format-patch -1 "$c" --relative=third_party/TorchSharp -o "$PATCHES" >/dev/null
done

if [ ! -d "$WORK/.git" ]; then
  git clone --filter=blob:none "https://github.com/$UPSTREAM.git" "$WORK"
fi
git -C "$WORK" remote get-url fork >/dev/null 2>&1 || git -C "$WORK" remote add fork "https://github.com/$FORK.git"
git -C "$WORK" fetch -q origin main
git -C "$WORK" checkout -q -B "$BRANCH" origin/main
git -C "$WORK" am -3 "$PATCHES"/*.patch
git -C "$WORK" push -f fork "$BRANCH"
echo "Pushed $BRANCH to $FORK ($(git -C "$WORK" rev-list --count origin/main..HEAD) commit(s) on top of $UPSTREAM main)."

if [ "$PR" = 1 ]; then
  first="$(git -C "$WORK" rev-list --reverse origin/main..HEAD | head -1)"
  gh pr create -R "$UPSTREAM" --head "${FORK%%/*}:$BRANCH" --base main \
    --title "$(git -C "$WORK" log -1 --format=%s "$first")" \
    --body "$(git -C "$WORK" log -1 --format=%b "$first")"
else
  echo "Open a pull request: gh pr create -R $UPSTREAM --head ${FORK%%/*}:$BRANCH --base main"
fi
