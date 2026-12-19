using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using AICAST.Core.Navigation;
using AICAST.Desktop.Commands;

namespace AICAST.Desktop.ViewModels;

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private ApplicationModule _selectedModule = ModuleCatalog.All[0];

    public MainWindowViewModel(MediaManagerViewModel mediaManager)
    {
        Modules = new ObservableCollection<ApplicationModule>(ModuleCatalog.All);
        SelectModuleCommand = new RelayCommand(SelectModule);
        MediaManager = mediaManager;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<ApplicationModule> Modules { get; }

    public RelayCommand SelectModuleCommand { get; }

    public MediaManagerViewModel MediaManager { get; }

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
        }
    }

    public bool IsDashboardSelected => SelectedModule.Id == "dashboard";

    public bool IsMediaManagerSelected => SelectedModule.Id == "media";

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
