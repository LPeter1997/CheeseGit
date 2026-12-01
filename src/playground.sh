#!/bin/sh
# Builds a throwaway "cheese shop" repository with a bit of everything (staged and unstaged changes,
# branches that merge cleanly or conflict, a diverged remote, tags, stashes) for trying the app by hand.
# What it holds: FixtureGenerator.PlaygroundGuide, also printed here and saved as PLAYGROUND.txt.
#
#   ./playground.sh [dir] [--open]     default dir: $TMPDIR/cheesegit-playground
#
# An existing playground in dir is replaced; any other existing folder is refused. --open then runs the
# app (a Debug build) on it, which adds it as a tab to your settings.
set -e
cd "$(dirname "$0")"
dir="${TMPDIR:-/tmp}/cheesegit-playground"
open=0
for arg in "$@"; do
    case "$arg" in
        --open) open=1 ;;
        -h|--help) sed -n '2,9p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) dir="$arg" ;;
    esac
done
if [ -e "$dir" ]; then
    if [ ! -f "$dir/PLAYGROUND.txt" ]; then
        echo "playground.sh: $dir exists and is not a playground; pick another folder" >&2
        exit 1
    fi
    rm -rf "$dir"
fi
repo=$(dotnet run --project CheeseGit.Cli -v q -- fixture Playground "$dir")
echo "$repo"
if [ "$open" = 1 ]; then
    dotnet run --project CheeseGit.App -- "$repo"
fi
