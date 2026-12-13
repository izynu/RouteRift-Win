#!/usr/bin/env bash
# Build RouteFit-Setup-x64.exe from source on any host with .NET 8 + NSIS.
# Usage: ./scripts/build-installer.sh [VERSION]
set -euo pipefail
VERSION="${1:-1.0.0}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

export DOTNET_ROOT="${DOTNET_ROOT:-$ROOT/../.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"

echo "Publishing app, service, CLI (win-x64)…"
dotnet publish src/RouteFit.App     -c Release -r win-x64 --self-contained false -o publish/app     -nologo -v q
dotnet publish src/RouteFit.Service -c Release -r win-x64 --self-contained false -o publish/service -nologo -v q
dotnet publish src/RouteFit.Cli     -c Release -r win-x64 --self-contained false -o publish/cli     -nologo -v q

echo "Building installer with NSIS…"
# On Windows (Git Bash), makensis is a native exe and needs a native path, not /d/...
PUB="$ROOT/publish"
if command -v cygpath >/dev/null 2>&1; then
  PUB="$(cygpath -m "$ROOT/publish")"
fi
MAKENSIS="$(command -v makensis || echo makensis)"
makensis -DPUBLISH="$PUB" -DVERSION="$VERSION" installer/routefit.nsi

cp installer/RouteFit-Setup-x64.exe ./RouteFit-Setup-x64.exe
sha256sum RouteFit-Setup-x64.exe > SHA256SUMS.txt
echo "Built RouteFit-Setup-x64.exe (v$VERSION)"
cat SHA256SUMS.txt
