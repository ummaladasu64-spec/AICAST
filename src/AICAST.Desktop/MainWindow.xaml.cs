using System.IO;
using System.Windows;
using AICAST.Database;
using AICAST.Desktop.ViewModels;
using AICAST.Media.Services;
using AICAST.Playlist.Services;

namespace AICAST.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        var applicationDataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AICAST");
        var repository = new SqliteMediaRepository(Path.Combine(applicationDataPath, "media-library.db"));
        var playlistRepository = new SqlitePlaylistRepository(Path.Combine(applicationDataPath, "media-library.db"));
        var mediaLibrary = new MediaLibraryService(
            repository,
            new MediaMetadataProbe(),
            new FfmpegVideoThumbnailGenerator(Path.Combine(applicationDataPath, "Thumbnails")));
        var mediaManager = new MediaManagerViewModel(mediaLibrary);
        var playlistService = new PlaylistService(playlistRepository, repository);
        var playlistManager = new PlaylistManagerViewModel(playlistService, mediaLibrary);
        DataContext = new MainWindowViewModel(mediaManager, playlistManager);
        Loaded += async (_, _) =>
        {
            await mediaManager.InitializeAsync();
            await playlistManager.InitializeAsync();
        };
    }
}
