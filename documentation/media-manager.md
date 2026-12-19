# Media Manager

## What it does

The Media Manager imports JPG, JPEG, PNG, MP4, MOV, AVI, and MKV files from file or folder pickers. Folder imports recurse into subfolders. Files remain at their original locations; AICAST stores paths and metadata rather than copying or modifying source media.

The library supports title and category editing, search by title/category/path, image/video/category filters, duplicate skipping, missing-path scans at startup and on demand, source resolution and size for images, and persisted SQLite records. Renaming changes the AICAST display title only. Removing an entry requires confirmation and only removes the catalogue record; it never deletes the original media file.

## Architecture

- `AICAST.Media` owns media models, validation, supported formats, import/missing-file workflows, and metadata/thumbnail contracts.
- `AICAST.Database` implements `IMediaLibraryRepository` using SQLite. The database is stored at `%LOCALAPPDATA%\\AICAST\\media-library.db`; generated video thumbnails are stored under `%LOCALAPPDATA%\\AICAST\\Thumbnails`.
- `AICAST.Desktop` composes those services and provides native Windows file/folder dialogs, searchable filters, metadata columns, and explicit confirmation for catalogue removal.
- `AICAST.UnitTests` covers import validation, recursive folder imports, title/category edits, missing-file detection, image metadata, and the optional FFprobe-unavailable path.
- `AICAST.IntegrationTests` exercises SQLite persistence, category/type/search filters, missing-state updates, and safe catalogue removal.

## Video metadata and thumbnails

Video probing and thumbnail generation are isolated behind media interfaces. Install FFmpeg/FFprobe on the Windows workstation and make `ffmpeg` and `ffprobe` available on `PATH`, or configure `AICAST_FFMPEG_PATH` and `AICAST_FFPROBE_PATH` with executable paths. Each video probe has a 15-second limit; thumbnail generation has a 20-second limit.

If FFprobe is unavailable or cannot read a video, import still retains the source path and basic file details, shows a metadata warning, and leaves duration/resolution/frame rate blank. If FFmpeg is unavailable, the entry remains usable in the library but has no generated video thumbnail. Image previews use WPF decoding on Windows. AICAST does not play media in this phase.

## Validation and Windows test handoff

Run the unit and SQLite integration tests from Codespaces with `dotnet test AICAST.sln`. The Windows Actions workflow builds the WPF app and runs both test projects. The media services and database can be tested cross-platform; native file dialogs and thumbnail rendering require Windows.

Before using this module on the Windows event machine, verify:

1. Import supported and unsupported samples, plus a nested directory; check duplicates are skipped and invalid/truncated image structures are reported.
2. Confirm image dimensions and preview thumbnails, and confirm video duration, frame rate, resolution, and thumbnails with FFmpeg configured.
3. Restart AICAST and confirm the SQLite library persists. Move a source file and use **Scan for missing**; restore it and scan again.
4. Rename a library title, assign/filter a category, and remove an entry. Confirm the original file remains unchanged in every case.
5. Test with media on removable/network storage and verify permissions, disconnect/reconnect behavior, and large-library responsiveness.

Do not treat video metadata or thumbnails as complete when FFmpeg tools are unavailable. Live output, media playback, transcoding, and hardware-specific display behavior are outside Phase 2.
