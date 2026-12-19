using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data.Common;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using AICAST.Desktop.Commands;
using AICAST.Media.Contracts;
using AICAST.Media.Exceptions;
using AICAST.Media.Models;

namespace AICAST.Desktop.ViewModels;

public sealed class MediaManagerViewModel : INotifyPropertyChanged
{
    private readonly IMediaLibraryService _mediaLibrary;
    private readonly ICollectionView _itemsView;
    private string _searchText = string.Empty;
    private string _selectedKindFilter = "All media";
    private string _selectedCategoryFilter = "All categories";
    private string _editTitle = string.Empty;
    private string _editCategory = string.Empty;
    private string _statusMessage = "Connecting to the local media library…";
    private string? _errorMessage;
    private MediaItem? _selectedItem;
    private bool _isBusy;

    public MediaManagerViewModel(IMediaLibraryService mediaLibrary)
    {
        _mediaLibrary = mediaLibrary;
        _itemsView = CollectionViewSource.GetDefaultView(Items);
        _itemsView.Filter = MatchesFilter;
        MediaKindFilters = ["All media", "Images", "Videos"];
        CategoryFilters = ["All categories"];
        RefreshLibraryCommand = new AsyncRelayCommand(RefreshLibraryAsync, () => !IsBusy);
        SaveTitleCommand = new AsyncRelayCommand(SaveTitleAsync, () => !IsBusy && SelectedItem is not null);
        AssignCategoryCommand = new AsyncRelayCommand(AssignCategoryAsync, () => !IsBusy && SelectedItem is not null);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<MediaItem> Items { get; } = [];

    public ICollectionView ItemsView => _itemsView;

    public ObservableCollection<string> MediaKindFilters { get; }

    public ObservableCollection<string> CategoryFilters { get; }

    public AsyncRelayCommand RefreshLibraryCommand { get; }

    public AsyncRelayCommand SaveTitleCommand { get; }

    public AsyncRelayCommand AssignCategoryCommand { get; }

    public MediaItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (_selectedItem == value)
            {
                return;
            }

            _selectedItem = value;
            EditTitle = value?.DisplayName ?? string.Empty;
            EditCategory = value?.Category ?? string.Empty;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedItem));
            OnPropertyChanged(nameof(CanRemoveSelectedItem));
            SaveTitleCommand.RaiseCanExecuteChanged();
            AssignCategoryCommand.RaiseCanExecuteChanged();
        }
    }

    public bool HasSelectedItem => SelectedItem is not null;

    public bool CanRemoveSelectedItem => HasSelectedItem && !IsBusy;

    public bool IsIdle => !IsBusy;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                RefreshItemsView();
            }
        }
    }

    public string SelectedKindFilter
    {
        get => _selectedKindFilter;
        set
        {
            if (SetProperty(ref _selectedKindFilter, value))
            {
                RefreshItemsView();
            }
        }
    }

    public string SelectedCategoryFilter
    {
        get => _selectedCategoryFilter;
        set
        {
            if (SetProperty(ref _selectedCategoryFilter, value))
            {
                RefreshItemsView();
            }
        }
    }

    public string EditTitle
    {
        get => _editTitle;
        set => SetProperty(ref _editTitle, value);
    }

    public string EditCategory
    {
        get => _editCategory;
        set => SetProperty(ref _editCategory, value);
    }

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

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RefreshLibraryCommand.RaiseCanExecuteChanged();
                SaveTitleCommand.RaiseCanExecuteChanged();
                AssignCategoryCommand.RaiseCanExecuteChanged();
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(CanRemoveSelectedItem));
                OnPropertyChanged(nameof(BusyVisibility));
            }
        }
    }

    public System.Windows.Visibility BusyVisibility =>
        IsBusy ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

    public async Task InitializeAsync()
    {
        await RunOperationAsync(async () =>
        {
            await _mediaLibrary.InitializeAsync();
            await _mediaLibrary.RefreshMissingStatusAsync();
            await RefreshContentsAsync();
            var missingCount = Items.Count(item => item.IsMissing);
            StatusMessage = missingCount == 0
                ? $"{Items.Count} media item(s) in the local library."
                : $"{Items.Count} media item(s) in the local library; {missingCount} source path(s) are missing.";
        });
    }

    public async Task ImportFilesAsync(IEnumerable<string> filePaths)
    {
        await RunOperationAsync(async () =>
        {
            var result = await _mediaLibrary.ImportFilesAsync(filePaths);
            await RefreshContentsAsync();
            SetImportSummary(result);
        });
    }

    public async Task ImportFolderAsync(string folderPath)
    {
        await RunOperationAsync(async () =>
        {
            var result = await _mediaLibrary.ImportFolderAsync(folderPath);
            await RefreshContentsAsync();
            SetImportSummary(result);
        });
    }

    public async Task RemoveSelectedAsync()
    {
        if (SelectedItem is not { } item)
        {
            return;
        }

        await RunOperationAsync(async () =>
        {
            await _mediaLibrary.RemoveEntryAsync(item.Id);
            await RefreshContentsAsync();
            StatusMessage = $"Removed “{item.DisplayName}” from the library. The source file was not deleted.";
        });
    }

    private async Task RefreshLibraryAsync()
    {
        await RunOperationAsync(async () =>
        {
            var changedCount = await _mediaLibrary.RefreshMissingStatusAsync();
            await RefreshContentsAsync();
            StatusMessage = changedCount == 0
                ? "Library scan complete. All media paths are unchanged."
                : $"Library scan complete. {changedCount} media path(s) changed availability.";
        });
    }

    private async Task SaveTitleAsync()
    {
        if (SelectedItem is not { } item)
        {
            return;
        }

        await RunOperationAsync(async () =>
        {
            await _mediaLibrary.RenameAsync(item.Id, EditTitle);
            await RefreshContentsAsync(item.Id);
            StatusMessage = "Library title updated. The file on disk was not renamed.";
        });
    }

    private async Task AssignCategoryAsync()
    {
        if (SelectedItem is not { } item)
        {
            return;
        }

        await RunOperationAsync(async () =>
        {
            await _mediaLibrary.SetCategoryAsync(item.Id, EditCategory);
            await RefreshContentsAsync(item.Id);
            StatusMessage = string.IsNullOrWhiteSpace(EditCategory)
                ? "Category removed from the selected media."
                : $"Category “{EditCategory.Trim()}” assigned.";
        });
    }

    private async Task RefreshContentsAsync(Guid? selectedItemId = null)
    {
        var items = await _mediaLibrary.GetAsync(new MediaFilter(IncludeMissing: true));
        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(item);
        }

        var categories = await _mediaLibrary.GetCategoriesAsync();
        CategoryFilters.Clear();
        CategoryFilters.Add("All categories");
        foreach (var category in categories)
        {
            CategoryFilters.Add(category);
        }

        if (!CategoryFilters.Contains(SelectedCategoryFilter, StringComparer.OrdinalIgnoreCase))
        {
            SelectedCategoryFilter = "All categories";
        }

        SelectedItem = selectedItemId is { } id
            ? Items.FirstOrDefault(item => item.Id == id)
            : null;
        _itemsView.Refresh();
    }

    private void SetImportSummary(MediaImportResult result)
    {
        StatusMessage = $"Imported {result.ImportedCount}; skipped {result.SkippedCount}.";
        if (result.Errors.Count > 0)
        {
            var visibleErrors = result.Errors.Take(4)
                .Select(error => $"{Path.GetFileName(error.FilePath)}: {error.Message}");
            ErrorMessage = string.Join(Environment.NewLine, visibleErrors);
            if (result.Errors.Count > 4)
            {
                ErrorMessage += $"{Environment.NewLine}…and {result.Errors.Count - 4} more issue(s).";
            }
        }
    }

    private async Task RunOperationAsync(Func<Task> operation)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await operation();
        }
        catch (MediaValidationException exception)
        {
            ErrorMessage = exception.Message;
        }
        catch (DbException exception)
        {
            ErrorMessage = $"The media database operation failed: {exception.Message}";
        }
        catch (IOException exception)
        {
            ErrorMessage = $"A file or folder could not be accessed: {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            ErrorMessage = $"Access was denied: {exception.Message}";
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

    private bool MatchesFilter(object item)
    {
        if (item is not MediaItem mediaItem)
        {
            return false;
        }

        var search = SearchText.Trim();
        var matchesSearch = search.Length == 0 ||
                            mediaItem.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                            mediaItem.FilePath.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                            mediaItem.Category?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
        var matchesKind = SelectedKindFilter switch
        {
            "Images" => mediaItem.Kind == MediaKind.Image,
            "Videos" => mediaItem.Kind == MediaKind.Video,
            _ => true
        };
        var matchesCategory = SelectedCategoryFilter == "All categories" ||
                              string.Equals(mediaItem.Category, SelectedCategoryFilter, StringComparison.OrdinalIgnoreCase);

        return matchesSearch && matchesKind && matchesCategory;
    }

    private void RefreshItemsView()
    {
        _itemsView.Refresh();
        if (SelectedItem is not null && !_itemsView.Contains(SelectedItem))
        {
            SelectedItem = null;
        }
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
