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
