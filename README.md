# AICAST

AICAST is a modular Windows WPF foundation for professional stadium and broadcast playout. It is developed mobile-first in GitHub Codespaces; Windows-only output and hardware behavior will be validated on Windows after the source-development stage.

The solution targets .NET 10 LTS.

## Phase 1, Phase 2, and Phase 3

Phase 1 created the solution structure, shared module navigation catalogue, dark control-room dashboard, and Windows CI build. Phase 2 added a SQLite-backed media library with recursive folder import, metadata, search/filter, categories, missing-file checks, and safe library-only rename/removal. Phase 3 adds saved playlists, ordering, repeat/transition settings, and JSON import/export connected to that library. See the [Media Manager guide](documentation/media-manager.md) and [Playlist Manager guide](documentation/playlist-manager.md).

Live playout, video playback, and screen output are not implemented; playlist repeat and transition settings are configuration for the future Playout Engine only.

See [the architecture overview](documentation/architecture.md) and [mobile development workflow](documentation/mobile-development.md).

## Projects

The `src/` directory contains the WPF desktop shell, shared core, infrastructure boundary, and separate projects for media, playlists, run orders, templates, scheduling, playout, rendering, screens, database, and reporting.

## Build

From a Codespaces terminal:

```sh
dotnet build AICAST.sln
dotnet test AICAST.sln
```

WPF runs only on Windows. The repository's Windows Actions workflow builds the solution on each push and pull request. Linux builds may need to download the Windows Desktop reference pack; display, DirectX, and hardware testing must wait for Windows.

The test projects target .NET 10. If a Codespace has only a newer runtime installed, run `DOTNET_ROLL_FORWARD=Major dotnet test AICAST.sln` or install the .NET 10 runtime.

## Roadmap

The implementation sequence follows the project brief: dashboard foundation; media and playback; playlists; Excel run orders; templates; scheduler; live playout; screen/output management; layers and rendering; reporting and reliability; deployment; then, in a future phase only, AI integration.
