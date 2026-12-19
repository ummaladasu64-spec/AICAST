# AICAST Mobile Remote Control — Technical Plan

## Purpose

Phase 13 adds a secure Android remote control for the Windows AICAST workstation. The laptop or desktop remains the playout authority, owns FFmpeg/DirectX/display resources and sends output to connected LED and monitor hardware. The mobile phone is an operator client and never substitutes for the Windows playout engine.

This plan does not start implementation. No remote-control project, API host or Android client exists at present.

## Roadmap position

The approved roadmap is:

| Phase | Feature | Dependency on remote control |
| --- | --- | --- |
| 1 | Foundation, solution structure, dashboard and navigation | Completed |
| 2 | Media Manager | Completed |
| 3 | Playlist Manager | Completed |
| 4 | Excel Run Order Import | Remote only reads prepared run-order outputs later |
| 5 | Advertisement Scheduler | Remote status depends on real scheduler execution |
| 6 | Template Designer | Remote template discovery and requests depend on this module |
| 7 | Preview and Program Engine | Supplies preview/program state and operator action boundaries |
| 8 | LED Screen Management | Supplies screen identities and acknowledged blank/restore operations |
| 9 | Live Playout Engine | Supplies authoritative playback commands and status |
| 10 | Reporting and Playback History | Receives command and playback audit records |
| 11 | AI Assistant | Supplies typed text proposals and future voice-command interpretation |
| 12 | Final Windows Validation | Must verify real engine, screen and safety behavior |
| 13 | Mobile Remote Control | Adds secured Android access and remote command host |

Completed Phase 1–3 code remains unchanged unless a later phase changes a public contract that it consumes.

## Solution boundaries

### Platform-neutral remote contract module

Add `AICAST.RemoteControl` only when implementation begins. It will contain:

- Versioned command and status DTO contracts.
- Capability identifiers and engine capability snapshots.
- Playlist/template references.
- Per-output blank/restore state.
- Operator role and permission names.
- Command lifecycle states.
- Idempotency and state-revision types.
- Audit event DTOs.
- AI proposal DTOs and proposal risk/confirmation metadata.

The project will target .NET 10 and depend on `AICAST.Core`, but not WPF, HTTP servers or Android packages.

### Windows remote API host

Add `AICAST.RemoteControl.Host`, an ASP.NET Core host project started from or beside the WPF application. It will:

- Bind only to configured loopback/private-network endpoints.
- Expose versioned HTTPS REST endpoints and a SignalR status channel.
- Perform authentication, authorization and command validation.
- Dispatch commands through `IPlayoutEngine`, `IScreenManager`, `IPlaylistService` and `ITemplateService` contracts.
- Serialize live mutations through one command coordinator.
- Maintain idempotency keys and command lifecycle records.
- Publish signed/sequenced status snapshots and events.
- Record audit outcomes in SQLite through `AICAST.Database`/`AICAST.Reporting`.
- Refuse to start remote control if required engine capabilities are unavailable or unsafe.

The host will not contain DirectX, FFmpeg or LED hardware code. The host is a control adapter, not a second playout system.

### Android client

Add a separate Kotlin/Jetpack Compose project, for example `mobile/AICAST.Remote.Android`. It will use:

- REST calls for discovery and commands.
- SignalR or an approved WebSocket implementation for live status.
- Android Keystore for credential/session protection.
- AndroidX Security for local app protection where appropriate.
- QR or deep-link pairing for short-lived device enrollment.
- Jetpack Navigation and ViewModels for status, playlists, templates, screens and chat.
- A stale/offline overlay that prevents current status or command success from being inferred from old data.

Codespaces can compile Kotlin and run unit tests if Android tooling is prepared later. Android emulator, physical-device, VPN, notification, background-network and keystore behavior require Windows-side or Android-device validation.

## Secure internet connectivity

Do not expose the Windows workstation or remote API directly to the public internet.

The normal design is:

1. The playout workstation joins an operator-managed private VPN or overlay network.
2. The remote API listens only on loopback plus the private VPN interface.
3. The endpoint uses HTTPS, a private certificate or pinned host identity, and current transport security.
4. Router port forwarding and UPnP are not used.
5. The VPN provider, firewall and host must deny unauthorized network access by default.
6. Public internet connectivity is allowed only through the private overlay; the public Internet-facing side never contains or proxies raw playout commands.

Pairing should require access to the Windows machine and approval by a local administrator. QR pairing data is short-lived and single-use and establishes a device enrollment secret. VPN membership alone does not grant operator authorization.

## Authentication and permissions

Use revocable local operator accounts or an approved organization identity provider. Passwords must never be stored in plaintext. The host should use independently rotated, short-lived sessions rather than reusable passwords.

Initial roles:

| Role | Permitted operations |
| --- | --- |
| Viewer | Status, playlists/templates/screen discovery, command logs for permitted context |
| Operator | Play, pause, resume, next/previous where supported, select approved playlists, play approved templates |
| Supervisor | All Operator actions plus per-screen blank/restore and confirmed emergency blank-all |
| Administrator | Operator management, role changes, device pairing/revocation, network settings and audit configuration |

Authorization is evaluated on every command. Device revocation, role change and session expiry take effect at the host. Android biometric unlock is optional local convenience and does not replace server authorization.

## Command protocol

The API distinguishes:

- `Accepted` — the command passed authorization and validation.
- `Running` — the real engine is executing the transition.
- `Succeeded` — the real engine/adapter returned the requested state.
- `Rejected` — validation or authorization stopped the command.
- `Failed` — the engine or output adapter could not complete it.
- `Expired` — the command was not completed in time.
- `Unknown` — status confirmation timed out or could not be matched.

Every command contains:

- Unique client idempotency key.
- Operator and paired-device identity.
- Target and operation.
- Operation parameters.
- State-revision expectation.
- Approval context.
- Expiry.
- Correlation and command IDs.

Retries with the same idempotency key return the original command result. The command coordinator serializes state-changing operations and rejects stale revisions or incompatible concurrent operations. The API never reports success based only on HTTP request acceptance.

All state-changing operations publish a snapshot update or error only after the engine acknowledges the transition. Status events carry monotonic revisions and timestamps.

## Real engine state model

The mobile status snapshot is generated from:

- `AICAST.Playout` playback state.
- Preview/program identity and separation state.
- `AICAST.Playlist` selected playlist and missing-item status.
- `AICAST.Templates` active template identity and invalid dependencies.
- `AICAST.ScreenManager` display/output state.
- `AICAST.Scheduler` next/current scheduled action when applicable.
- `AICAST.Reporting` last acknowledged playback result.
- Host health and last engine heartbeat.

The Android client must display stale and disconnected states clearly. Status older than the configured heartbeat threshold is not presented as current live status.

## Playlist controls

The Android client can later list names and metadata from `AICAST.Playlist`, then request:

- Play selected playlist.
- Pause current playlist.
- Resume current playback.
- Stop playback.
- Next or previous only if Phase 9 exposes these operations safely.

Starting a playlist requires engine validation. Missing media, unknown image duration, incompatible format or invalid playlist state prevents execution or is reported as a required operator correction. The mobile client cannot edit, reorder or delete Phase 3 playlists in the first implementation.

The UI must show current and next media, playlist repeat state, position/countdown where available and missing or skipped items. It must not show a planned state as live output.

## Template controls

Template discovery reads `AICAST.Templates` only after Phase 6 and Phase 7 exist. The mobile client can request only approved template actions supported by the engine, such parameters and template IDs. It cannot upload or execute arbitrary code, markup or file paths.

Examples of later operations include playing a welcome template, taking it out and changing supported template fields that have explicit contracts. Preview and program operations remain separate; a preview request must not be sent to a live output.

## Blank and restore screen controls

Blank/restore belongs to `AICAST.ScreenManager` and actual output adapters, not the remote host.

The UI will expose:

- A prominent per-output blank button.
- A prominent per-output restore button.
- A supervisor-confirmed **blank all** button.
- A separate restore-all action.

Blanking masks or disables program output without deleting or stopping the underlying playback state. Restore removes the mask and reveals the current approved program state. Exact adapter behavior is Windows/hardware-specific and must be confirmed on the target output.

Blank-all and other emergency operations require:

- Supervisor or Administrator authorization.
- Explicit confirmation identifying affected screens.
- Idempotency.
- An audit record.
- An acknowledgment from every target output or a partial-failure result.

Timeout or partial failure is reported as failed/unknown, never success. The Windows workstation retains a local emergency blank control that works independently of network and mobile connectivity. Local blank/lockout state takes priority over remote restore; reconnect or a remote command cannot automatically restore screens.

## AI text commands

AI is Phase 11 and is mobile-enabled in Phase 13.

The AI Assistant:

- Converts recognized text to typed proposals.
- Returns the intended operation, exact target, assumptions, missing information and risk level.
- Resolves playlist/template names against real catalogues.
- Must not execute a command itself.
- Cannot grant permissions or approve its own action.
- Cannot confuse preview and program.
- Must ask for clarification instead of guessing ambiguous targets.

The mobile UI shows the proposed action and requires operator confirmation. Routine actions may use one confirmation. Blank-all, stop-all and other configured high-impact operations require the highest applicable confirmation and role.

Only after confirmation does the application submit a normal authenticated remote command through the command protocol. Denied, expired or stale proposals cannot execute.

AI provider calls are optional and must not block deterministic manual controls or local offline playout.

## Future voice commands

Voice is future work after text commands are stable:

- Android speech recognition produces text locally or through an explicitly disclosed provider.
- The text is sent through the same AI proposal/confirmation flow.
- Voice recognition alone never executes a command.
- A voice action is visually shown and explicitly confirmed.
- The system rejects unknown, repeated or low-confidence commands.
- Microphone privacy and network behavior are disclosed in app settings.

## Offline and disconnected behavior

Normal desktop playout must continue offline. The remote host is unavailable or stale if the Windows app, private network or host service is disconnected.

The Android client must show:

- Offline/disconnected state.
- Last known status age.
- Unavailable command controls.
- No fabricated success.
- A clear instruction to use local emergency controls when remote access is lost.

Network loss must not automatically blank, stop or restore output. The remote host can recover by fetching a full snapshot and beginning command operation only after local state revision is confirmed.

## Audit and recovery

Persist command and playback history:

- Operator/device identity.
- Proposal and confirmation record.
- Requested command and target.
- Engine state revision.
- Outcome and actual acknowledged state.
- Started, completed and expired timestamps.
- Rejection/failure reason.
- Sequence and correlation identifiers.

Do not log passwords, bearer tokens, pairing secrets or unnecessary AI provider payloads. Restrict audit access to authorized roles and support backup/recovery through existing database infrastructure.

## Implementation gates

No implementation begins in this planning stage.

1. Complete and test the real Phase 7 Preview and Program Engine.
2. Complete and test Phase 8 LED Screen Management, including per-output capability and confirmed blank/restore behavior.
3. Complete and test Phase 9 Live Playout Engine, including authoritative state, command lifecycle and conflict handling.
4. Add playlist/template/scheduler integrations required by remote status.
5. Complete the AI proposal and confirmation architecture in Phase 11.
6. Complete Windows/WPF validation in Phase 12.
7. Implement `AICAST.RemoteControl` contracts and `AICAST.RemoteControl.Host`.
8. Implement secure pairing, account login, permissions, audit and command safety.
9. Implement REST and status streaming.
10. Implement Android status, playlists, templates, playback controls and blank/restore controls.
11. Implement AI text chat and approved proposal execution.
12. Add voice command capture only after text behavior passes.

## Windows and Android verification

Codespaces can validate contracts, command state machines, HTTP unit behavior, SQLite persistence and Android source compilation where tooling permits. It cannot validate WPF output, live LED behavior or Android hardware.

Final event-use verification requires:

- Windows host and private-network/VPN connection tests.
- WPF and Android synchronized status tests.
- All playback and screen commands acknowledged by the real engine.
- Missing-media rejection and partial-failure reporting.
- Duplicate command/retry tests.
- Simultaneous remote/local operator tests.
- Revocation, role and session-expiry tests.
- Local and remote emergency blank tests.
- Restore behavior after network loss.
- Multiple screen/per-output tests.
- AI ambiguity, stale-proposal and confirmation tests.
- Text and later voice command tests.
- Shutdown, reconnect and database recovery tests.
