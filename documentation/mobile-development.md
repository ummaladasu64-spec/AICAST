# Mobile-first development workflow

AICAST source development is designed for GitHub Codespaces in a mobile browser. No laptop is needed for routine editing, Git, review, or cloud builds.

## In Codespaces

1. Open the repository in a Codespace from GitHub on the Android phone.
2. Edit and navigate source through the VS Code browser interface.
3. Use the integrated terminal for Git and .NET commands, for example `dotnet build AICAST.sln`.
4. Commit and push through the VS Code Source Control view or Git.
5. Use the Windows GitHub Actions workflow as the authoritative WPF compile check. WPF and display/DirectX behavior cannot run on the Linux Codespaces host.

The desktop project enables Windows targeting so cross-target compilation can be attempted from Linux when the Windows Desktop reference pack can be restored. Running the application, checking WPF rendering, enumerating displays, and validating video/LED output require Windows and are deferred to the post-development Windows test stage.

## Windows validation handoff

When a feature depends on Windows APIs or physical display hardware, keep its implementation, configuration notes, and test procedure in the repository. Do not mark the feature operational based only on a Linux build. Before live-event use, verify the program output, display mode, playback recovery, and operator confirmation behavior on the intended Windows machine and LED processor.

## Phase 1 limits

The current dashboard is an application foundation only. It has no media engine, database, scheduler, screen output, or live-playout capability yet. The interface states that output is not configured and distinguishes planned modules from available foundation features.

## Mobile remote-control scope

Mobile Remote Control is Phase 13. Its implementation is not active in the current repository state.

The Android client and Windows remote host must remain separate from the desktop playout modules:

- Android source and build configuration belong outside the WPF solution, for example in `mobile/AICAST.Remote.Android`.
- The Windows host is a dedicated remote-control service project that calls real Phase 7, 8 and 9 module services.
- A mobile status screen cannot be marked live unless the Windows engine has acknowledged and published the current state.
- A mobile play, pause, resume, stop, template or blank/restore command cannot be marked successful until the engine/output adapter confirms it.
- A VPN, API, or phone outage must not trigger an automatic restore or stop. The operator uses clear local controls on the Windows machine.

Before implementation, use the [Mobile Remote Control technical plan](mobile-remote-control.md) for the complete architecture, security, confirmation, testing and phase integration requirements.
