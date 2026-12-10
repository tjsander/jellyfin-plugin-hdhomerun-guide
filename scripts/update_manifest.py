#!/usr/bin/env python3
"""Add a release to a Jellyfin plugin repository manifest.json.

usage: update_manifest.py <manifest.json> <plugin.zip> <version> <source-url> [changelog]

Plugin identity comes from scripts/plugin.env. The manifest is a list of plugins, each with
a list of versions; Jellyfin checks the zip against the MD5 "checksum".
"""
import hashlib
import json
import pathlib
import shlex
import sys
from datetime import datetime, timezone


def load_env(path):
    env = {}
    for line in path.read_text().splitlines():
        line = line.strip()
        if line and not line.startswith("#") and "=" in line:
            key, value = line.split("=", 1)
            env[key] = shlex.split(value)[0] if value else ""
    return env


def version_key(v):
    return tuple(int(x) for x in v.split("."))


def main():
    if len(sys.argv) < 5:
        sys.exit(__doc__)

    manifest_path = pathlib.Path(sys.argv[1])
    zip_path = pathlib.Path(sys.argv[2])
    version, source_url = sys.argv[3], sys.argv[4]
    changelog = sys.argv[5] if len(sys.argv) > 5 else f"Release {version}"
    env = load_env(pathlib.Path(__file__).with_name("plugin.env"))

    manifest = json.loads(manifest_path.read_text()) if manifest_path.exists() else []
    plugin = next((p for p in manifest if p["guid"] == env["PLUGIN_GUID"]), None)
    if plugin is None:
        plugin = {"guid": env["PLUGIN_GUID"], "versions": []}
        manifest.append(plugin)

    plugin.update(
        name=env["PLUGIN_NAME"],
        description=env["PLUGIN_DESCRIPTION"],
        overview=env["PLUGIN_OVERVIEW"],
        owner=env["PLUGIN_OWNER"],
        category=env["PLUGIN_CATEGORY"],
        imageUrl=env.get("PLUGIN_IMAGE_URL", ""),
    )

    entry = {
        "version": version,
        "changelog": changelog,
        "targetAbi": env["TARGET_ABI"],
        "sourceUrl": source_url,
        "checksum": hashlib.md5(zip_path.read_bytes()).hexdigest(),
        "timestamp": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }
    versions = [v for v in plugin["versions"] if v["version"] != version] + [entry]
    plugin["versions"] = sorted(versions, key=lambda v: version_key(v["version"]), reverse=True)

    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n")
    print(f"{manifest_path}: {env['PLUGIN_NAME']} {version} ({entry['checksum']})")


if __name__ == "__main__":
    main()
