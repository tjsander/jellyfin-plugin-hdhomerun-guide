#!/usr/bin/env bash
# Local build: tests and publishes in a .NET 10 SDK container, then packages into dist/.
# usage: ./build.sh [version]   (default 0.0.0.0, a local build)
set -euo pipefail
cd "$(dirname "$0")"

VERSION=${1:-0.0.0.0}
IMAGE=mcr.microsoft.com/dotnet/sdk:10.0

podman run --rm \
  -v "$PWD":/work:Z \
  -v hdhr-guide-nuget:/root/.nuget/packages \
  -w /work \
  "$IMAGE" \
  bash -c "dotnet test tests -c Release --nologo -v q \
    && dotnet publish src -c Release -o /work/out --nologo -v q \
         -p:Version=$VERSION -p:AssemblyVersion=$VERSION -p:FileVersion=$VERSION"

rm -rf dist
scripts/package.sh "$VERSION" out dist
