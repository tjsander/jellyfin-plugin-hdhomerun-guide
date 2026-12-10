#!/usr/bin/env bash
# Builds and tests the plugin in a .NET 10 SDK container, then packages it into dist/.
set -euo pipefail
cd "$(dirname "$0")"

VERSION=1.0.0.0
TARGET_ABI=12.4.0.0
NAME="HDHomeRun Guide"
GUID=b1b36e63-73c3-48bf-b255-e110f7cdb698
IMAGE=mcr.microsoft.com/dotnet/sdk:10.0

podman run --rm \
  -v "$PWD":/work:Z \
  -v hdhr-guide-nuget:/root/.nuget/packages \
  -w /work \
  "$IMAGE" \
  bash -c "dotnet test tests -c Release --nologo -v q && dotnet publish src -c Release -o /work/out --nologo -v q"

PKG="dist/${NAME}_${VERSION}"
rm -rf dist && mkdir -p "$PKG"
cp out/Jellyfin.Plugin.HdHomeRunGuide.dll "$PKG/"

cat > "$PKG/meta.json" <<EOF
{
  "category": "Live TV",
  "changelog": "Initial release.",
  "description": "Writes an XMLTV guide file from the free guide data SiliconDust provides to HDHomeRun tuners.",
  "guid": "$GUID",
  "name": "$NAME",
  "overview": "Free HDHomeRun guide data for Jellyfin Live TV",
  "owner": "local",
  "targetAbi": "$TARGET_ABI",
  "timestamp": "$(date -u +%Y-%m-%dT%H:%M:%SZ)",
  "version": "$VERSION",
  "status": "Active",
  "autoUpdate": false,
  "assemblies": ["Jellyfin.Plugin.HdHomeRunGuide.dll"]
}
EOF

(cd dist && zip -qr "hdhomerun-guide_${VERSION}.zip" "${NAME}_${VERSION}")
echo "Built: $PWD/$PKG"
echo "Zip:   $PWD/dist/hdhomerun-guide_${VERSION}.zip"
