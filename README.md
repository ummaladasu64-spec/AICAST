# AICAST

AICAST is a modular Windows WPF foundation for professional stadium and broadcast playout. It is developed mobile-first in GitHub Codespaces; Windows-only output and hardware behavior will be validated on Windows after the source-development stage.

The solution targets .NET 10 LTS.

## Phase 1

This phase creates the solution structure, shared module navigation catalogue, dark control-room dashboard, and a Windows CI build. The dashboard shows the planned workspaces and accurately marks unimplemented modules and program output as not configured. It does not play media or send output to a display.

See [the architecture overview](documentation/architecture.md) and [mobile development workflow](documentation/mobile-development.md).

## Projects

The `src/` directory contains the WPF desktop shell, shared core, infrastructure boundary, and separate projects for media, playlists, run orders, templates, scheduling, playout, rendering, screens, database, and reporting.

## Build

From a Codespaces terminal:

```sh
dotnet build AICAST.sln
```

WPF runs only on Windows. The repository's Windows Actions workflow builds the solution on each push and pull request. Linux builds may need to download the Windows Desktop reference pack; display, DirectX, and hardware testing must wait for Windows.

## Roadmap

The implementation sequence follows the project brief: dashboard foundation; media and playback; playlists; Excel run orders; templates; scheduler; live playout; screen/output management; layers and rendering; reporting and reliability; deployment; then, in a future phase only, AI integration.
