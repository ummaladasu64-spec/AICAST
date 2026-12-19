# AICAST architecture

## Architecture principles

- Keep domain and module contracts independent of WPF and Windows APIs.
- Isolate operating-system and device integrations behind infrastructure adapters.
- Let each feature module own its own rules and services; share only cross-module contracts through `AICAST.Core`.
- Keep preview and program output as separate paths. A later live-output command must require an explicit operator action.
- Normal scheduled playout must work offline. AI is explicitly out of scope until Phase 11.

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
| `AICAST.RemoteControl` | Mobile command contracts, capability metadata, permission and audit contracts |
| `AICAST.RemoteControl.Host` | Windows-hosted authenticated API and command dispatcher |

The feature libraries target .NET 10 and depend on `AICAST.Core`, not the desktop project. `AICAST.Database` references `AICAST.Media` and `AICAST.Playlist` to implement their repository contracts; neither domain depends on the database or WPF code. `AICAST.Playlist` consumes the media repository contract to validate and display references. `AICAST.Desktop` composes those services. Windows-only implementations remain at the desktop/infrastructure boundary or in dedicated Windows-targeted adapters. This keeps domain logic buildable in Codespaces while Windows device behavior is validated on Windows.

## Phased implementation

Phase 1 established the solution, shared navigation catalogue, dark WPF shell, project boundaries, and Windows CI build. Phase 2 implements the media catalogue in `AICAST.Media` and stores records with `AICAST.Database`. Phase 3 implements playlist behavior in `AICAST.Playlist`, versioned SQLite migrations and repository code in `AICAST.Database`, and the WPF workspace in `AICAST.Desktop`. Playlist media IDs are references without a destructive foreign key to media rows; snapshots let playlists report removed or unavailable media rather than losing item order. The service and repository contracts keep business rules testable without WPF.

The remaining roadmap is:

| Phase | Responsibility | Status |
| --- | --- | --- |
| 4 | Excel Run Order Import | Planned |
| 5 | Advertisement Scheduler | Planned |
| 6 | Template Designer | Planned |
| 7 | Preview and Program Engine | Planned |
| 8 | LED Screen Management | Planned |
| 9 | Live Playout Engine | Planned |
| 10 | Reporting and Playback History | Planned |
| 11 | AI Assistant | Planned |
| 12 | Final Windows Validation | Planned |
| 13 | Mobile Remote Control | Planned |

DirectX, FFmpeg/FFprobe integration, display enumeration, DirectShow/video output, and physical LED behavior require Windows and hardware validation. They must not be represented as working based only on an existing source or a successful Linux build.

## Mobile Remote Control boundary

The Windows AICAST application is the only authority for live and preview output. The Android client sends authenticated commands to a Windows-hosted remote-control service; it never sends media directly to displays and never contains a parallel playout engine.

The remote host dispatches commands through the existing module contracts:

- `AICAST.Playlist` supplies playlist discovery and item/validation metadata.
- `AICAST.Templates` supplies reusable template discovery and template operations.
- `AICAST.Playout` owns playback actions and authoritative playback state.
- `AICAST.ScreenManager` owns display identity, output capability and blank/restore operations.
- `AICAST.Reporting` and the database record command outcomes and playback history.
- `AICAST.RemoteControl` owns typed status and command contracts, operator authorization and audit-neutral transport data.

The host must not return success until the target engine or output adapter acknowledges the requested state transition. Stale status, network loss, rejected commands and unacknowledged commands are explicitly reported as not completed. Local desktop emergency controls remain available and take priority.

Phase 13 depends on real implementations from Phases 7–9 and uses AI proposal/confirmation contracts from Phase 11. It does not replace or weaken local playout safety.

## AI boundary

AI is implemented in Phase 11 and remote AI chat is integrated in Phase 13. AI produces reviewable typed proposals, including target, assumptions and impact, but never a privileged command. It must not change live output or grant permissions; the operator must confirm every action, and high-impact actions require an additional confirmation. Text commands come first. Voice recognition comes later and feeds the same text-to-proposal approval workflow.
