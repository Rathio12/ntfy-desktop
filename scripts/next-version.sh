#!/bin/sh
# Prints the tag for the next release, or nothing when this commit already has one.
# It is the newest tag with its patch number raised, or the version at the top of
# CHANGELOG.md when that is higher.
set -eu
if git tag --points-at HEAD | grep -q '^v'; then exit 0; fi
latest=$(git tag -l 'v*.*.*' --sort=-v:refname | head -n 1)
latest=${latest#v}
latest=${latest:-0.0.0}
next="${latest%.*}.$((${latest##*.} + 1))"
written=$(awk '/^## /{print $2; exit}' CHANGELOG.md)
printf 'v%s\n' "$(printf '%s\n%s\n' "$next" "$written" | sort -V | tail -n 1)"
