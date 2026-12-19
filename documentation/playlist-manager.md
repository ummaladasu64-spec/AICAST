# Playlist Manager

## Features

The Playlist Manager creates, renames, duplicates, selects, and deletes multiple playlists. It browses the Phase 2 media catalogue, adds one or more items at once, and allows the same media entry to appear multiple times. Playlist rows can be dragged to reorder or moved with the up/down controls; individual entries can be removed without touching the media library.

Playlists store an optional item-duration override, loop/repeat settings, and cut/fade transition configuration. A fade is an incoming transition for its item and is counted as overlap in the estimated playlist runtime (the first item's incoming fade has no preceding item). Fade duration cannot exceed a known item duration. Images have no source duration, so give image entries a duration before the total playlist runtime can be calculated. If any entry has an unknown duration, the playlist duration is shown as unknown. These settings are saved for the future Playout Engine; Phase 3 does not play, preview, or send content to screens.

## Storage and migrations

Playlist data shares `%LOCALAPPDATA%\\AICAST\\media-library.db` with the Media Manager. `SqlitePlaylistRepository` applies versioned schema migrations recorded in `playlist_schema_migrations`, separate from other feature migration histories. Playlist rows and ordered item rows are saved in one SQLite transaction. Duplicate media entries have independent playlist-item IDs and positions.

Media IDs are stored as references without a foreign key to the media catalogue. Removing a media library row therefore does not destroy a playlist or its sequence. Item snapshots retain the source path and display information; library refreshes resolve current metadata and mark deleted/moved media as missing.

## Transfer files

Use **Import playlist…** and **Export selected…** for versioned `.aicast-playlist.json` files (up to 64 MB). Export includes playlist settings, order, media IDs, and file-path references; it does not include media files. Repeat count represents total playlist plays when looping is enabled; a blank value means unlimited. Import validates the document version, item count, references, paths, metadata, durations, and transition settings before saving. Items that are not found in the current media library or whose files are unavailable are retained as missing references and reported to the operator. Matching media is resolved by stable library ID, then by full source path. Imported playlist and item IDs are regenerated so that importing the same transfer more than once cannot collide with database primary keys.

## Windows validation

The service and SQLite migrations can be tested in Codespaces. The WPF file dialogs, visual layout, multi-select media browser, and row drag-and-drop require Windows UI testing. Before event use, validate:

1. Create, rename, duplicate, delete, and reopen multiple playlists.
2. Add the same media multiple times, add an image and a video, set an image duration, and verify total runtime.
3. Reorder with drag/drop and up/down controls; remove one duplicate and verify the other remains.
4. Configure loop/repeat and cut/fade settings, restart the app, and verify persisted settings. These do not start playback.
5. Export/import a playlist with all media available and with a source missing or absent from the media library. Confirm import reports each unresolved reference and preserves sequence.
6. Remove a referenced media entry through Media Manager and confirm the playlist retains the row and marks it missing.

Playlist export is a portable plan, not a media package. Keep source media available separately on any Windows playout workstation.
