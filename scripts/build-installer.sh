#!/usr/bin/env bash
# Build RouteFit-Setup-x64.exe from source on any host with .NET 8 + NSIS.
# Usage: ./scripts/build-installer.sh [VERSION]
set -euo pipefail
set -x
VERSION="${1:-1.0.0}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

# Only set a local DOTNET_ROOT if one exists; CI already provides dotnet.
if [ -z "${DOTNET_ROOT:-}" ] && [ -x "$ROOT/../.dotnet/dotnet" ]; then
  export DOTNET_ROOT="$ROOT/../.dotnet"
fi
if [ -n "${DOTNET_ROOT:-}" ] && [ -d "$DOTNET_ROOT" ]; then
  export PATH="$DOTNET_ROOT:$PATH"
fi

if [ -f publish/app/RouteFit.dll ] || [ -f publish/app/RouteFit.exe ]; then
  echo "Using existing publish output."
else
  echo "Publishing app, service, CLI (win-x64)…"
  dotnet publish src/RouteFit.App     -c Release -r win-x64 --self-contained false -o publish/app     -nologo -v q || exit 1
  dotnet publish src/RouteFit.Service -c Release -r win-x64 --self-contained false -o publish/service -nologo -v q || exit 1
  dotnet publish src/RouteFit.Cli     -c Release -r win-x64 --self-contained false -o publish/cli     -nologo -v q || exit 1
fi

echo "Building installer with NSIS…"
# On Windows (Git Bash), makensis is a native exe and needs a native path, not /d/...
PUB="$ROOT/publish"
if command -v cygpath >/dev/null 2>&1; then
  PUB="$(cygpath -m "$ROOT/publish")"
fi
MAKENSIS="$(command -v makensis || true)"
if [ -z "$MAKENSIS" ]; then
  for c in "/c/ProgramData/chocolatey/bin/makensis.exe" \
           "/c/Program Files (x86)/NSIS/makensis.exe" \
           "/c/Program Files/NSIS/makensis.exe"; do
    [ -x "$c" ] && MAKENSIS="$c" && break
  done
fi
if [ -z "$MAKENSIS" ]; then
  echo "makensis not found; PATH=$PATH" >&2
  exit 1
fi
echo "Using makensis: $MAKENSIS"
"$MAKENSIS" -DPUBLISH="$PUB" -DVERSION="$VERSION" installer/routefit.nsi

cp installer/RouteFit-Setup-x64.exe ./RouteFit-Setup-x64.exe

# Portable zip of the app folder (service still requires install).
if command -v zip >/dev/null 2>&1; then
  ( cd publish/app && zip -qr ../../RouteFit-Portable-x64.zip . )
elif command -v powershell >/dev/null 2>&1; then
  powershell -NoProfile -Command "Compress-Archive -Path publish/app/* -DestinationPath RouteFit-Portable-x64.zip -Force"
fi

{ sha256sum RouteFit-Setup-x64.exe 2>/dev/null; [ -f RouteFit-Portable-x64.zip ] && sha256sum RouteFit-Portable-x64.zip; } > SHA256SUMS.txt
echo "Built RouteFit-Setup-x64.exe (v$VERSION)"
cat SHA256SUMS.txt
