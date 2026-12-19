using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using AICAST.Core.Navigation;
using AICAST.Desktop.Commands;

namespace AICAST.Desktop.ViewModels;

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private ApplicationModule _selectedModule = ModuleCatalog.All[0];

    public MainWindowViewModel(MediaManagerViewModel mediaManager, PlaylistManagerViewModel playlistManager)
    {
        Modules = new ObservableCollection<ApplicationModule>(ModuleCatalog.All);
        SelectModuleCommand = new RelayCommand(SelectModule);
        MediaManager = mediaManager;
        PlaylistManager = playlistManager;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<ApplicationModule> Modules { get; }

    public RelayCommand SelectModuleCommand { get; }

    public MediaManagerViewModel MediaManager { get; }

    public PlaylistManagerViewModel PlaylistManager { get; }

    public ApplicationModule SelectedModule
    {
        get => _selectedModule;
        set
        {
            if (_selectedModule == value)
            {
                return;
            }

            _selectedModule = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDashboardSelected));
            OnPropertyChanged(nameof(IsMediaManagerSelected));
            OnPropertyChanged(nameof(IsPlaylistManagerSelected));
        }
    }

    public bool IsDashboardSelected => SelectedModule.Id == "dashboard";

    public bool IsMediaManagerSelected => SelectedModule.Id == "media";

    public bool IsPlaylistManagerSelected => SelectedModule.Id == "playlists";

    private void SelectModule(object? parameter)
    {
        if (parameter is ApplicationModule module)
        {
            SelectedModule = module;
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
