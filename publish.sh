#!/usr/bin/env bash
# Publishes dist/Clipr-Setup.exe as a GitHub release. Every installed Clipr sees it at next launch.
# Usage: ./publish.sh "Notes de version"   (version is read from Clipr.csproj)
set -euo pipefail
cd "$(dirname "$0")"
REPO=${REPO:-Dwenyx/clipr}
VER=$(grep -oP '(?<=<Version>)[^<]+' Clipr.csproj)
NOTES=${1:-"Clipr $VER"}
ID=$(gh api -X POST "repos/$REPO/releases" -f tag_name="v$VER" -f name="Clipr $VER" -f body="$NOTES" --jq .id)
curl -sS --fail -X POST -H "Authorization: Bearer $(gh auth token)" -H "Content-Type: application/octet-stream" \
  --data-binary @dist/Clipr-Setup.exe "https://uploads.github.com/repos/$REPO/releases/$ID/assets?name=Clipr-Setup.exe" > /dev/null
echo "Published v$VER"
