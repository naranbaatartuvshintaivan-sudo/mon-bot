#!/usr/bin/env bash
# Builds the installer and the update packages into artifacts/releases. Works on Windows (Git Bash) and Linux.
#
#   build/pack-windows.sh [version] [extra dotnet arguments]
#
# Needs the .NET 10 SDK and: dotnet tool install -g vpk --version 1.2.161   (same version as the Velopack package)
# Put the previous release in artifacts/releases first to also get a small delta package.
set -euo pipefail
cd "$(dirname "$0")/.."

project=src/DeskBot.App/DeskBot.App.csproj
version=${1:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$project")}
shift || true
out=artifacts/publish

rm -rf "$out"
# Not a single file: the updater replaces files, and deltas stay small.
dotnet publish "$project" -c Release -r win-x64 --self-contained true -o "$out" -p:Version="$version" "$@"

for f in "$out"/DeskBot*; do
  if tr -d '\0' < "$f" | grep -aqE 'sk-ant-[0-9A-Za-z_-]{20}|AIza[0-9A-Za-z_-]{35}'; then
    echo "An API key is inside $f. Not packing." >&2
    exit 1
  fi
done

# packId never changes: installed copies are found by it (docs/DECISIONS-windows.md, W-6).
vpk '[win]' pack --packId MonBot.Desktop --packVersion "$version" --packDir "$out" --mainExe DeskBot.exe \
  --packTitle MONBOT --packAuthors MONBOT --icon src/DeskBot.App/app.ico --runtime win-x64 --channel win \
  --noPortable --outputDir artifacts/releases
