using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security;
using System.Windows.Data;
using AICAST.Desktop.Commands;
using AICAST.Media.Contracts;
using AICAST.Media.Models;
using AICAST.Playlist.Contracts;
using AICAST.Playlist.Exceptions;
using AICAST.Playlist.Models;
using PlaylistModel = AICAST.Playlist.Models.Playlist;

namespace AICAST.Desktop.ViewModels;

public sealed class PlaylistManagerViewModel : INotifyPropertyChanged
{
    private readonly IPlaylistService _playlistService;
    private readonly IMediaLibraryService _mediaLibrary;
    private readonly ICollectionView _availableMediaView;
    private PlaylistModel? _selectedPlaylist;
    private PlaylistItem? _selectedItem;
    private MediaItem? _selectedMedia;
    private string _playlistName = string.Empty;
    private string _mediaSearchText = string.Empty;
    private string _repeatCountText = "1";
    private string _itemDurationSeconds = string.Empty;
    private string _transitionDurationSeconds = "0.5";
    private PlaylistTransition _selectedTransition = PlaylistTransition.Cut;
    private bool _isLooping;
    private bool _isBusy;
    private string _statusMessage = "Connecting to the playlist library…";
    private string? _errorMessage;

    public PlaylistManagerViewModel(IPlaylistService playlistService, IMediaLibraryService mediaLibrary)
    {
        _playlistService = playlistService;
        _mediaLibrary = mediaLibrary;
        _availableMediaView = CollectionViewSource.GetDefaultView(AvailableMedia);
        _availableMediaView.Filter = MatchesMediaFilter;
        TransitionOptions = [PlaylistTransition.Cut, PlaylistTransition.Fade];
        CreatePlaylistCommand = new AsyncRelayCommand(CreatePlaylistAsync, () => IsIdle);
        RenamePlaylistCommand = new AsyncRelayCommand(RenamePlaylistAsync, () => IsIdle && SelectedPlaylist is not null);
        DuplicatePlaylistCommand = new AsyncRelayCommand(DuplicatePlaylistAsync, () => IsIdle && SelectedPlaylist is not null);
        DeletePlaylistCommand = new AsyncRelayCommand(DeleteSelectedPlaylistAsync, () => IsIdle && SelectedPlaylist is not null);
        MoveItemUpCommand = new AsyncRelayCommand(() => MoveSelectedItemAsync(-1), () => CanMoveSelectedItem(-1));
        MoveItemDownCommand = new AsyncRelayCommand(() => MoveSelectedItemAsync(1), () => CanMoveSelectedItem(1));
        RemoveItemCommand = new AsyncRelayCommand(RemoveSelectedItemAsync, () => IsIdle && SelectedItem is not null);
        SavePlaylistSettingsCommand = new AsyncRelayCommand(SavePlaylistSettingsAsync, () => IsIdle && SelectedPlaylist is not null);
        SaveItemSettingsCommand = new AsyncRelayCommand(SaveItemSettingsAsync, () => IsIdle && SelectedItem is not null);
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => IsIdle);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<PlaylistModel> Playlists { get; } = [];

    public ObservableCollection<MediaItem> AvailableMedia { get; } = [];

    public ObservableCollection<PlaylistItem> PlaylistItems { get; } = [];

    public ObservableCollection<PlaylistTransition> TransitionOptions { get; }

    public ICollectionView AvailableMediaView => _availableMediaView;

    public AsyncRelayCommand CreatePlaylistCommand { get; }

    public AsyncRelayCommand RenamePlaylistCommand { get; }

    public AsyncRelayCommand DuplicatePlaylistCommand { get; }

    public AsyncRelayCommand DeletePlaylistCommand { get; }

    public AsyncRelayCommand MoveItemUpCommand { get; }

    public AsyncRelayCommand MoveItemDownCommand { get; }

    public AsyncRelayCommand RemoveItemCommand { get; }

    public AsyncRelayCommand SavePlaylistSettingsCommand { get; }

    public AsyncRelayCommand SaveItemSettingsCommand { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public PlaylistModel? SelectedPlaylist
    {
        get => _selectedPlaylist;
        set
        {
            if (_selectedPlaylist == value)
            {
                return;
            }

            _selectedPlaylist = value;
            PlaylistName = value?.Name ?? string.Empty;
            IsLooping = value?.IsLooping ?? false;
            RepeatCountText = value?.RepeatCount?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            PlaylistItems.Clear();
            if (value is not null)
            {
                foreach (var item in value.Items.OrderBy(item => item.Position))
                {
                    PlaylistItems.Add(item);
                }
            }

            SelectedItem = null;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedPlaylist));
            OnPropertyChanged(nameof(CanDeleteSelectedPlaylist));
            OnPropertyChanged(nameof(CanExportSelectedPlaylist));
            OnPropertyChanged(nameof(CanAddSelectedMedia));
            OnPropertyChanged(nameof(PlaylistDurationDisplay));
            NotifyCommandStates();
        }
    }

    public PlaylistItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (_selectedItem == value)
            {
                return;
            }

            _selectedItem = value;
            ItemDurationSeconds = value?.DurationOverride is { } duration
                ? duration.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)
                : string.Empty;
            SelectedTransition = value?.Transition ?? PlaylistTransition.Cut;
            TransitionDurationSeconds = value?.TransitionDuration.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)
                ?? "0.5";
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedItem));
            NotifyCommandStates();
        }
    }

    public MediaItem? SelectedMedia
    {
        get => _selectedMedia;
        set
        {
            if (SetProperty(ref _selectedMedia, value))
            {
                OnPropertyChanged(nameof(HasSelectedMedia));
                OnPropertyChanged(nameof(CanAddSelectedMedia));
            }
        }
    }

    public string PlaylistName
    {
        get => _playlistName;
        set => SetProperty(ref _playlistName, value);
    }

    public string MediaSearchText
    {
        get => _mediaSearchText;
        set
        {
            if (SetProperty(ref _mediaSearchText, value))
            {
                _availableMediaView.Refresh();
            }
        }
    }

    public string RepeatCountText
    {
        get => _repeatCountText;
        set => SetProperty(ref _repeatCountText, value);
    }

    public string ItemDurationSeconds
    {
        get => _itemDurationSeconds;
        set => SetProperty(ref _itemDurationSeconds, value);
    }

    public string TransitionDurationSeconds
    {
        get => _transitionDurationSeconds;
        set => SetProperty(ref _transitionDurationSeconds, value);
    }

    public PlaylistTransition SelectedTransition
    {
        get => _selectedTransition;
        set
        {
            if (SetProperty(ref _selectedTransition, value) && value == PlaylistTransition.Cut)
            {
                TransitionDurationSeconds = "0";
            }
        }
    }

    public bool IsLooping
    {
        get => _isLooping;
        set => SetProperty(ref _isLooping, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(CanAddSelectedMedia));
                OnPropertyChanged(nameof(CanDeleteSelectedPlaylist));
                OnPropertyChanged(nameof(CanExportSelectedPlaylist));
                NotifyCommandStates();
            }
        }
    }

    public bool IsIdle => !IsBusy;

    public bool HasSelectedPlaylist => SelectedPlaylist is not null;

    public bool HasSelectedItem => SelectedItem is not null;

    public bool HasSelectedMedia => SelectedMedia is not null;

    public bool CanDeleteSelectedPlaylist => IsIdle && HasSelectedPlaylist;

    public bool CanExportSelectedPlaylist => IsIdle && HasSelectedPlaylist;

    public bool CanAddSelectedMedia => IsIdle && HasSelectedPlaylist && HasSelectedMedia;

    public string PlaylistDurationDisplay => SelectedPlaylist?.DurationDisplay ?? "—";

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public async Task InitializeAsync()
    {
        await RunOperationAsync(async () =>
        {
            await _playlistService.InitializeAsync();
            await _mediaLibrary.RefreshMissingStatusAsync();
            await RefreshContentsAsync();
            var missingCount = AvailableMedia.Count(item => item.IsMissing);
            StatusMessage = missingCount == 0
                ? $"{Playlists.Count} playlist(s) and {AvailableMedia.Count} media item(s) ready."
                : $"{Playlists.Count} playlist(s) and {AvailableMedia.Count} media item(s) ready; {missingCount} media source(s) are missing.";
        });
    }

    public async Task AddMediaAsync(IEnumerable<Guid> mediaIds)
    {
        if (SelectedPlaylist is not { } playlist)
        {
            return;
        }

        var ids = mediaIds.ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        await RunOperationAsync(async () =>
        {
            var updated = await _playlistService.AddMediaAsync(playlist.Id, ids);
            await RefreshContentsAsync(updated.Id, updated.Items.LastOrDefault()?.Id);
            StatusMessage = $"Added {ids.Length} playlist item(s). Repeated media is allowed.";
        });
    }

    public async Task ImportPlaylistAsync(string filePath)
    {
        await RunOperationAsync(async () =>
        {
            var result = await _playlistService.ImportAsync(filePath);
            await RefreshContentsAsync(result.Playlist.Id);
            StatusMessage = result.Warnings.Count == 0
                ? $"Imported “{result.Playlist.Name}” with {result.Playlist.Items.Count} item(s)."
                : $"Imported “{result.Playlist.Name}” with {result.Warnings.Count} missing media reference(s).";
            if (result.Warnings.Count > 0)
            {
                ErrorMessage = string.Join(Environment.NewLine, result.Warnings.Take(6));
                if (result.Warnings.Count > 6)
                {
                    ErrorMessage += $"{Environment.NewLine}…and {result.Warnings.Count - 6} more missing reference(s).";
                }
            }
        });
    }

    public async Task ExportSelectedAsync(string filePath)
    {
        if (SelectedPlaylist is not { } playlist)
        {
            return;
        }

        await RunOperationAsync(async () =>
        {
            await _playlistService.ExportAsync(playlist.Id, filePath);
            StatusMessage = $"Exported “{playlist.Name}” to {filePath}. Media files are not included.";
        });
    }

    public async Task ReorderItemAsync(Guid itemId, int newPosition)
    {
        if (SelectedPlaylist is not { } playlist)
        {
            return;
        }

        await RunOperationAsync(async () =>
        {
            var updated = await _playlistService.MoveItemAsync(playlist.Id, itemId, newPosition);
            await RefreshContentsAsync(updated.Id, itemId);
            StatusMessage = "Playlist order updated.";
        });
    }

    public async Task DeleteSelectedPlaylistAsync()
    {
        if (SelectedPlaylist is not { } playlist)
        {
            return;
        }

        await RunOperationAsync(async () =>
        {
            await _playlistService.DeleteAsync(playlist.Id);
            await RefreshContentsAsync();
            StatusMessage = $"Deleted playlist “{playlist.Name}”. The media library was not changed.";
        });
    }

    private async Task CreatePlaylistAsync()
    {
        await RunOperationAsync(async () =>
        {
            var playlist = await _playlistService.CreateAsync(PlaylistName);
            PlaylistName = string.Empty;
            await RefreshContentsAsync(playlist.Id);
            StatusMessage = $"Created playlist “{playlist.Name}”.";
        });
    }

    private async Task RenamePlaylistAsync()
    {
        if (SelectedPlaylist is not { } playlist)
        {
            return;
        }

        await RunOperationAsync(async () =>
        {
            var updated = await _playlistService.RenameAsync(playlist.Id, PlaylistName);
            await RefreshContentsAsync(updated.Id);
            StatusMessage = $"Renamed playlist to “{updated.Name}”.";
        });
    }

    private async Task DuplicatePlaylistAsync()
    {
        if (SelectedPlaylist is not { } playlist)
        {
            return;
        }

        await RunOperationAsync(async () =>
        {
            var duplicate = await _playlistService.DuplicateAsync(playlist.Id);
            await RefreshContentsAsync(duplicate.Id);
            StatusMessage = $"Duplicated “{playlist.Name}” as “{duplicate.Name}”.";
        });
    }

    private async Task RemoveSelectedItemAsync()
    {
        if (SelectedPlaylist is not { } playlist || SelectedItem is not { } item)
        {
            return;
        }

        await RunOperationAsync(async () =>
        {
            await _playlistService.RemoveItemAsync(playlist.Id, item.Id);
            await RefreshContentsAsync(playlist.Id);
            StatusMessage = $"Removed “{item.DisplayNameSnapshot}” from this playlist only.";
        });
    }

    private async Task MoveSelectedItemAsync(int offset)
    {
        if (SelectedPlaylist is not { } playlist || SelectedItem is not { } item)
        {
            return;
        }

        await RunOperationAsync(async () =>
        {
            var updated = await _playlistService.MoveItemAsync(playlist.Id, item.Id, item.Position + offset);
            await RefreshContentsAsync(updated.Id, item.Id);
            StatusMessage = "Playlist order updated.";
        });
    }

    private async Task SavePlaylistSettingsAsync()
    {
        if (SelectedPlaylist is not { } playlist)
        {
            return;
        }

        int? repeatCount = IsLooping ? null : 1;
        if (IsLooping && !string.IsNullOrWhiteSpace(RepeatCountText))
        {
            if (!int.TryParse(RepeatCountText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            {
                ErrorMessage = "Repeat count must be a whole number between 1 and 1000, or blank for unlimited.";
                return;
            }

            repeatCount = parsed;
        }

        await RunOperationAsync(async () =>
        {
            var updated = await _playlistService.UpdateSettingsAsync(playlist.Id, IsLooping, repeatCount);
            await RefreshContentsAsync(updated.Id, SelectedItem?.Id);
            StatusMessage = IsLooping
                ? repeatCount is null ? "Playlist looping enabled with unlimited repeats." : $"Playlist looping enabled for {repeatCount} play(s)."
                : "Playlist will play once.";
        });
    }

    private async Task SaveItemSettingsAsync()
    {
        if (SelectedPlaylist is not { } playlist || SelectedItem is not { } item)
        {
            return;
        }

        TimeSpan? itemDuration = null;
        if (!string.IsNullOrWhiteSpace(ItemDurationSeconds))
        {
            if (!double.TryParse(ItemDurationSeconds, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds) ||
                !double.IsFinite(seconds) ||
                seconds <= 0 ||
                seconds > TimeSpan.FromHours(24).TotalSeconds)
            {
                ErrorMessage = "Item duration must be greater than zero and no more than 24 hours, or blank to use source duration.";
                return;
            }

            itemDuration = TimeSpan.FromSeconds(seconds);
        }

        if (!double.TryParse(TransitionDurationSeconds, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var transitionSeconds) ||
            !double.IsFinite(transitionSeconds) ||
            transitionSeconds < 0 ||
            transitionSeconds > 30)
        {
            ErrorMessage = "Transition duration must be a number from 0 to 30 seconds.";
            return;
        }

        await RunOperationAsync(async () =>
        {
            var updated = await _playlistService.UpdateItemSettingsAsync(
                playlist.Id,
                item.Id,
                itemDuration,
                SelectedTransition,
                TimeSpan.FromSeconds(transitionSeconds));
            await RefreshContentsAsync(updated.Id, item.Id);
            StatusMessage = "Item duration and transition settings saved for future playout.";
        });
    }

    private async Task RefreshAsync()
    {
        await RunOperationAsync(async () =>
        {
            await _mediaLibrary.RefreshMissingStatusAsync();
            await RefreshContentsAsync(SelectedPlaylist?.Id, SelectedItem?.Id);
            var missingCount = AvailableMedia.Count(item => item.IsMissing);
            StatusMessage = $"Library scan complete. {AvailableMedia.Count} media item(s), {Playlists.Count} playlist(s), {missingCount} missing source(s).";
        });
    }

    private async Task RefreshContentsAsync(Guid? selectedPlaylistId = null, Guid? selectedItemId = null)
    {
        var playlists = await _playlistService.GetAllAsync();
        var media = await _mediaLibrary.GetAsync(new MediaFilter(IncludeMissing: true));

        Playlists.Clear();
        foreach (var playlist in playlists)
        {
            Playlists.Add(playlist);
        }

        AvailableMedia.Clear();
        foreach (var item in media)
        {
            AvailableMedia.Add(item);
        }

        SelectedPlaylist = selectedPlaylistId is { } playlistId
            ? Playlists.FirstOrDefault(playlist => playlist.Id == playlistId)
            : null;
        if (SelectedPlaylist is not null && selectedItemId is { } itemId)
        {
            SelectedItem = PlaylistItems.FirstOrDefault(item => item.Id == itemId);
        }

        _availableMediaView.Refresh();
    }

    private bool MatchesMediaFilter(object item)
    {
        if (item is not MediaItem mediaItem)
        {
            return false;
        }

        var search = MediaSearchText.Trim();
        return search.Length == 0 ||
               mediaItem.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
               mediaItem.FilePath.Contains(search, StringComparison.OrdinalIgnoreCase) ||
               mediaItem.Category?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
    }

    private bool CanMoveSelectedItem(int offset)
    {
        if (!IsIdle || SelectedItem is null || PlaylistItems.Count < 2)
        {
            return false;
        }

        var nextPosition = SelectedItem.Position + offset;
        return nextPosition >= 0 && nextPosition < PlaylistItems.Count;
    }

    private async Task RunOperationAsync(Func<Task> operation)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await operation();
        }
        catch (PlaylistValidationException exception)
        {
            ErrorMessage = exception.Message;
        }
        catch (PlaylistImportException exception)
        {
            ErrorMessage = exception.Message;
        }
        catch (DbException exception)
        {
            ErrorMessage = $"Playlist database operation failed: {exception.Message}";
        }
        catch (IOException exception)
        {
            ErrorMessage = $"A playlist or media file could not be accessed: {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            ErrorMessage = $"Access was denied: {exception.Message}";
        }
        catch (SecurityException exception)
        {
            ErrorMessage = $"A Windows security policy blocked the operation: {exception.Message}";
        }
        catch (ArgumentException exception)
        {
            ErrorMessage = $"The selected path or setting is invalid: {exception.Message}";
        }
        catch (NotSupportedException exception)
        {
            ErrorMessage = $"This file operation is not supported: {exception.Message}";
        }
        catch (KeyNotFoundException exception)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void NotifyCommandStates()
    {
        CreatePlaylistCommand.RaiseCanExecuteChanged();
        RenamePlaylistCommand.RaiseCanExecuteChanged();
        DuplicatePlaylistCommand.RaiseCanExecuteChanged();
        DeletePlaylistCommand.RaiseCanExecuteChanged();
        MoveItemUpCommand.RaiseCanExecuteChanged();
        MoveItemDownCommand.RaiseCanExecuteChanged();
        RemoveItemCommand.RaiseCanExecuteChanged();
        SavePlaylistSettingsCommand.RaiseCanExecuteChanged();
        SaveItemSettingsCommand.RaiseCanExecuteChanged();
        RefreshCommand.RaiseCanExecuteChanged();
    }

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
