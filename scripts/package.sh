#!/usr/bin/env bash
# Packages a published build into the zip layout Jellyfin installs from a plugin repository
# (files at the root of the zip), plus an unzipped folder for manual installs.
#
# usage: scripts/package.sh <version> <publish-dir> <dist-dir>
set -euo pipefail

VERSION=$1
PUBLISH_DIR=$2
DIST_DIR=$3

source "$(dirname "$0")/plugin.env"

FOLDER="$DIST_DIR/${PLUGIN_NAME}_${VERSION}"
ZIP="$DIST_DIR/${ZIP_PREFIX}_${VERSION}.zip"

rm -rf "$FOLDER" "$ZIP"
mkdir -p "$FOLDER"
cp "$PUBLISH_DIR/Jellyfin.Plugin.HdHomeRunGuide.dll" "$FOLDER/"
cp "$(dirname "$0")/../assets/logo.png" "$FOLDER/logo.png"

cat > "$FOLDER/meta.json" <<EOF
{
  "category": "$PLUGIN_CATEGORY",
  "changelog": "",
  "description": "$PLUGIN_DESCRIPTION",
  "guid": "$PLUGIN_GUID",
  "imagePath": "logo.png",
  "name": "$PLUGIN_NAME",
  "overview": "$PLUGIN_OVERVIEW",
  "owner": "$PLUGIN_OWNER",
  "targetAbi": "$TARGET_ABI",
  "timestamp": "$(date -u +%Y-%m-%dT%H:%M:%SZ)",
  "version": "$VERSION",
  "status": "Active",
  "autoUpdate": true,
  "assemblies": ["Jellyfin.Plugin.HdHomeRunGuide.dll"]
}
EOF

# -j: store files at the zip root, no folder.
zip -qj "$ZIP" "$FOLDER"/*
echo "$ZIP"
