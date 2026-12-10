# Jellyfin HDHomeRun Guide plugin

Free Live TV guide data for Jellyfin from the listings SiliconDust provides to HDHomeRun
tuners (about 36–48 hours ahead). The plugin writes an XMLTV file on a schedule; Jellyfin's
built-in XMLTV provider reads it.

Targets Jellyfin 12.4 (.NET 10). Uses SiliconDust's undocumented `api.hdhomerun.com/api/guide`
endpoint, which could change without notice.

## Build

    ./build.sh            # tests + package, in a podman .NET 10 SDK container

Live test against a real tuner:

    podman run --rm -v "$PWD":/work:Z -w /work -e HDHR_TUNER=192.168.1.29 \
      mcr.microsoft.com/dotnet/sdk:10.0 dotnet test tests --filter LiveTests

## Install

1. Stop Jellyfin. Copy `dist/HDHomeRun Guide_1.0.0.0/` into the server's `plugins/` folder.
2. Start Jellyfin. Dashboard → Plugins → HDHomeRun Guide: set the tuner address, save,
   and note the output path.
3. Scheduled Tasks → Live TV → run **Refresh HDHomeRun guide file**.
4. Live TV → TV Guide Data Providers → + → XMLTV, path = the output path. Map any channels
   that don't match automatically (XMLTV channel ids are the tuner's guide numbers, e.g. 2.1).

The file is rebuilt at startup and every 6 hours, then Jellyfin's Refresh Guide task runs.
