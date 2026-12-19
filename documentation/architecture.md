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
| `AICAST.Playlist` | Playlist models, validation, ordering, media references and JSON transfer |
| `AICAST.RunOrder` | Configurable spreadsheet mapping, validation and run-order preparation |
| `AICAST.Templates` | Reusable graphics templates and editable elements |
| `AICAST.Scheduler` | Deterministic time- and event-based scheduling |
| `AICAST.Playout` | Operator-controlled playback state and safety boundaries |
| `AICAST.Rendering` | Compositing and rendering abstractions; DirectX integration comes later |
| `AICAST.ScreenManager` | Display discovery, profiles and output assignments |
| `AICAST.Database` | SQLite schema, repositories and backup/recovery |
| `AICAST.Reporting` | Playback history and report export |
| `AICAST.Desktop` | Windows WPF application shell and operator interface |

The feature libraries target .NET 10 and depend on `AICAST.Core`, not the desktop project. `AICAST.Database` references `AICAST.Media` and `AICAST.Playlist` to implement their repository contracts; neither domain depends on the database or WPF code. `AICAST.Playlist` consumes the media repository contract to validate and display references. `AICAST.Desktop` composes those services. Windows-only implementations remain at the desktop/infrastructure boundary or in dedicated Windows-targeted adapters. This keeps domain logic buildable in Codespaces while Windows device behavior is validated on Windows.

## Phased implementation

Phase 1 established the solution, shared navigation catalogue, dark WPF shell, project boundaries, and Windows CI build. Phase 2 implements the media catalogue in `AICAST.Media` and stores records with `AICAST.Database`. Phase 3 implements playlist behavior in `AICAST.Playlist`, versioned SQLite migrations and repository code in `AICAST.Database`, and the WPF workspace in `AICAST.Desktop`. Playlist media IDs are references without a destructive foreign key to media rows; snapshots let playlists report removed or unavailable media rather than losing item order. The service and repository contracts keep business rules testable without WPF. DirectX, display enumeration, and actual video output require Windows and hardware validation and are not represented as working.

## Future AI boundary

AI is not included in this phase. Future AI assistance should produce reviewable proposals against existing module contracts; it must not have authority to control the live output path or bypass operator confirmation.
