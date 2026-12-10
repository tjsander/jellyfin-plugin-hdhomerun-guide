# Jellyfin HDHomeRun Guide plugin

Free Live TV guide data for Jellyfin from the listings SiliconDust provides to HDHomeRun
tuners (about 36–48 hours ahead). The plugin writes an XMLTV file on a schedule; Jellyfin's
built-in XMLTV provider reads it.

Targets Jellyfin 12.4 (.NET 10). Uses SiliconDust's undocumented `api.hdhomerun.com/api/guide`
endpoint, which could change without notice.

## Install from the plugin repository

1. Dashboard → Plugins → Repositories → **+**, URL:
   `https://raw.githubusercontent.com/tjsander/jellyfin-plugin-hdhomerun-guide/gh-pages/manifest.json`
2. Catalog → **HDHomeRun Guide** → Install, then restart Jellyfin.
3. Plugins → HDHomeRun Guide. If your HDHomeRun is already under Live TV → Tuner Devices, the
   plugin finds it and builds the guide on startup; otherwise enter its address and save, and the
   guide is built right away. The Status section shows the result. Note the output path.
4. Live TV → TV Guide Data Providers → **+** → XMLTV, path = the output path. Map any channels
   that don't match automatically (XMLTV channel ids are the tuner's guide numbers, e.g. 2.1).

The file is also rebuilt at startup and every 6 hours, then Jellyfin's Refresh Guide task runs.

## Build locally

    ./build.sh [version]   # tests + package in a podman .NET 10 SDK container → dist/

Live test against a real tuner:

    podman run --rm -v "$PWD":/work:Z -w /work -e HDHR_TUNER=192.168.1.100 \
      mcr.microsoft.com/dotnet/sdk:10.0 dotnet test tests --filter LiveTests

## Release

Push an annotated tag; its message becomes the changelog:

    git tag -a v1.0.1 -m "What changed"
    git push origin v1.0.1

The Release workflow tests, builds, attaches the zip to a GitHub release, and adds the version
to `manifest.json` on the `gh-pages` branch. When Jellyfin moves to a new ABI, update
`TARGET_ABI` in `scripts/plugin.env` and the `Jellyfin.*` package versions in the csproj.
