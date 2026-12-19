# AICAST

AICAST is a modular Windows WPF foundation for professional stadium and broadcast playout. It is developed mobile-first in GitHub Codespaces; Windows-only output and hardware behavior will be validated on Windows after the source-development stage.

The solution targets .NET 10 LTS.

## Completed phases

Phase 1 created the solution structure, shared module navigation catalogue, dark control-room dashboard, and Windows CI build. Phase 2 added a SQLite-backed media library with recursive folder import, metadata, search/filter, categories, missing-file checks, and safe library-only rename/removal. Phase 3 adds saved playlists, ordering, repeat/transition settings, and JSON import/export connected to that library. See the [Media Manager guide](documentation/media-manager.md) and [Playlist Manager guide](documentation/playlist-manager.md).

Live playout, video playback, and screen output are not implemented; playlist repeat and transition settings are configuration for the future Preview and Program Engine and Live Playout Engine only.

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

The approved implementation sequence is:

| Phase | Delivery |
| --- | --- |
| 1 | Foundation, solution structure, dashboard and navigation |
| 2 | Media Manager |
| 3 | Playlist Manager |
| 4 | Excel Run Order Import |
| 5 | Advertisement Scheduler |
| 6 | Template Designer |
| 7 | Preview and Program Engine |
| 8 | LED Screen Management |
| 9 | Live Playout Engine |
| 10 | Reporting and Playback History |
| 11 | AI Assistant |
| 12 | Final Windows Validation |
| 13 | Mobile Remote Control |

The completed Phase 1–3 modules remain unchanged unless a later phase requires an explicit integration contract. Mobile remote control is documented in the [Mobile Remote Control technical plan](documentation/mobile-remote-control.md). It will integrate with the real Preview and Program Engine, LED Screen Manager, Live Playout Engine and AI Assistant; it will not implement or simulate playback.
