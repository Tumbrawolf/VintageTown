#!/usr/bin/env bash
# Type-checks the mod against the game's public source (1.22.7). Needs git and the .NET 10 SDK, not the game.
# Finds wrong names, types and arguments. It can't find mistakes that only show while playing.
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p game/patched

get() { # name, commit of "Updated to Version 1.22.7"
  [ -d "game/$1/.git" ] || git init -q "game/$1"
  if [ "$(git -C "game/$1" rev-parse HEAD 2>/dev/null || true)" != "$2" ]; then
    echo "Fetching $1..."
    git -C "game/$1" fetch -q --depth 1 "https://github.com/anegostudios/$1" "$2"
    git -C "game/$1" checkout -q --force FETCH_HEAD
  fi
}
get vsapi            63d33f70018c606fb0f70ead900fe90625fbd7b2
get vsessentialsmod  06673b67318e002332b6aa8b3d0308f11d2aba99
get vssurvivalmod    849fa8cad9e392368566efc7474e73db6404a145

# One delegate is declared twice across the projects; drop the second copy
grep -v 'delegate.*StackDisplayDelegate' game/vssurvivalmod/Systems/Handbook/Gui/MealstackTextComponent.cs > game/patched/MealstackTextComponent.cs

# Newtonsoft.Json comes with the SDK
sdk=$(dotnet --list-sdks | tail -1 | sed -E 's/^([^ ]+) \[(.*)\]$/\2\/\1/')
cp "$sdk/Newtonsoft.Json.dll" game/

dotnet build TypeCheck.csproj > game/build.log 2>&1 || true
# Declaration errors stop the compiler before it looks inside methods, so prove that it got that far
if ! grep -q 'error CS1061' game/build.log; then
  echo "The check didn't run properly. See tools/TypeCheck/game/build.log"; exit 2
fi
if grep -E 'error CS' game/build.log | grep -E '[\\/]VintageTowns[\\/]' | sed 's/ \[.*//' | sort -u | grep .; then
  echo "Mistakes found in the mod."; exit 1
fi
echo "No mistakes found in the mod."
