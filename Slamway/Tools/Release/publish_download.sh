#!/bin/bash
# Prepares the download on the GitHub releases page: packs Builds/Windows, then commits it in pieces to a throwaway
# repository. Pushing its branch (GitHub Desktop, "Publish branch") starts a job on GitHub that joins the pieces,
# replaces the "slamway" release and deletes the branch. The link to the download never changes.
set -e
cd "$(dirname "$0")/../.."
bash Tools/Release/make_tester_build.sh
ZIP=$PWD/Builds/Testers/Slamway-Windows.zip
UP=$HOME/moogames-upload
[ ! -e "$UP" ] || [ -f "$UP/.slamway-upload" ] || { echo "$UP is in use"; exit 1; }
# The folder is reused, so only the pieces from last time are replaced.
git init -q -b upload-slamway "$UP"; cd "$UP"; rm -f part-*
git config remote.origin.url "$(git -C "$HOME/moogames" remote get-url origin)"
git config user.name "$(git -C "$HOME/moogames" config user.name)"; git config user.email "$(git -C "$HOME/moogames" config user.email)"
git config core.autocrlf false
git config remote.origin.fetch +refs/heads/upload-slamway:refs/remotes/origin/upload-slamway # not the whole project
touch .slamway-upload; printf '* -text\n' > .gitattributes
split -b 90M -d "$ZIP" part-
(cd "$(dirname "$ZIP")" && sha256sum -t Slamway-Windows.zip) | sed 's/ \*/  /' > sum.txt
cat > notes.md <<'N'
**Download `Slamway-Windows.zip` below**, unzip the whole folder and run `Slamway.exe`.

Windows may warn that it doesn't know the publisher: choose **More info**, then **Run anyway**.

- **Race:** three laps against five rivals.
- **Road Rage:** no laps. Take down as many rivals as you can before your fifth crash. Press M or RB in the menu to switch.
- **Your own music:** drop .mp3, .wav or .ogg files into the `Music` folder next to `Slamway.exe`.

Needs 64-bit Windows and a graphics card. Controls are in `READ ME FIRST.txt`. Ignore the two "Source code" files.
N
mkdir -p .github/workflows
cat > .github/workflows/release.yml <<'W'
name: Publish Slamway download
on:
  push:
    branches: [upload-slamway]
permissions:
  contents: write
jobs:
  release:
    runs-on: ubuntu-latest
    env:
      GH_TOKEN: ${{ github.token }}
      GH_REPO: ${{ github.repository }}
    steps:
      - uses: actions/checkout@v4
      - run: cat part-* > Slamway-Windows.zip && sha256sum -c sum.txt
      - run: gh release delete slamway --yes --cleanup-tag || true
      - run: gh release create slamway Slamway-Windows.zip --target main --title "Slamway for Windows ($(date +%Y-%m-%d))" --notes-file notes.md
      - run: gh api -X DELETE "repos/$GH_REPO/git/refs/heads/upload-slamway"
W
git add -A; AMEND=; ! git rev-parse -q --verify HEAD > /dev/null || AMEND=--amend
git commit -q $AMEND -m "Slamway download" -m "Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>"
# Forget last time's pieces, and that the branch was ever on GitHub: the job there deletes it.
git update-ref -d refs/remotes/origin/upload-slamway; git config --unset branch.upload-slamway.merge || true; git config --unset branch.upload-slamway.remote || true
git reflog expire --expire=now --all; git gc -q --prune=now
ls -la; cat sum.txt
