namespace AICAST.Playlist.Models;

public sealed record PlaylistImportResult(Playlist Playlist, IReadOnlyList<string> Warnings);
