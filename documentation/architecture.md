# AICAST architecture

## Architecture principles

- Keep domain and module contracts independent of WPF and Windows APIs.
- Isolate operating-system and device integrations behind infrastructure adapters.
- Let each feature module own its own rules and services; share only cross-module contracts through `AICAST.Core`.
- Keep preview and program output as separate paths. A later live-output command must require an explicit operator action.
- Normal scheduled playout must work offline. AI is explicitly out of scope for the initial development phases.

## Solution map

| Project | Responsibility |
| --- | --- |
| `AICAST.Core` | Shared, platform-neutral contracts and application-level types |
| `AICAST.Infrastructure` | Logging, configuration, file-system and platform adapters |
| `AICAST.Media` | Media catalogue, probing, thumbnails and compatibility validation |
| `AICAST.Playlist` | Playlist models, persistence workflows and ordering |
| `AICAST.RunOrder` | Configurable spreadsheet mapping, validation and run-order preparation |
| `AICAST.Templates` | Reusable graphics templates and editable elements |
| `AICAST.Scheduler` | Deterministic time- and event-based scheduling |
| `AICAST.Playout` | Operator-controlled playback state and safety boundaries |
| `AICAST.Rendering` | Compositing and rendering abstractions; DirectX integration comes later |
| `AICAST.ScreenManager` | Display discovery, profiles and output assignments |
| `AICAST.Database` | SQLite schema, repositories and backup/recovery |
| `AICAST.Reporting` | Playback history and report export |
| `AICAST.Desktop` | Windows WPF application shell and operator interface |

The module libraries target .NET 10 and depend on `AICAST.Core`, not the desktop project. Windows-only implementations will be isolated in the desktop/infrastructure boundary or dedicated Windows-targeted adapters. This keeps domain logic buildable in Codespaces while Windows device behavior is validated on Windows.

## Phased implementation

The first release establishes the solution, shared navigation catalogue, dark WPF shell, project boundaries, and Windows CI build. The dashboard identifies modules as planned rather than implying unavailable functionality is operational. Feature modules should be implemented in the order specified in the project brief; add focused tests with each behavior. DirectX, display enumeration, and actual video output require Windows hardware validation and are not represented as working in Phase 1.

## Future AI boundary

AI is not included in this phase. Future AI assistance should produce reviewable proposals against existing module contracts; it must not have authority to control the live output path or bypass operator confirmation.
