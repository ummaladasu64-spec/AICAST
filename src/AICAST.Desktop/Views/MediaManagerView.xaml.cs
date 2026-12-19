using System.Windows;
using System.Windows.Controls;
using AICAST.Desktop.ViewModels;
using Microsoft.Win32;

namespace AICAST.Desktop.Views;

public partial class MediaManagerView : UserControl
{
    public MediaManagerView()
    {
        InitializeComponent();
    }

    private async void ImportFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import media files",
            Filter = "Supported media|*.jpg;*.jpeg;*.png;*.mp4;*.mov;*.avi;*.mkv|Images|*.jpg;*.jpeg;*.png|Videos|*.mp4;*.mov;*.avi;*.mkv|All files|*.*",
            Multiselect = true,
            CheckFileExists = true,
            ValidateNames = true
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true &&
            DataContext is MediaManagerViewModel viewModel)
        {
            await viewModel.ImportFilesAsync(dialog.FileNames);
        }
    }

    private async void ImportFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Import media from folder",
            Multiselect = false,
            ValidateNames = true
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true &&
            DataContext is MediaManagerViewModel viewModel)
        {
            await viewModel.ImportFolderAsync(dialog.FolderName);
        }
    }

    private async void RemoveEntry_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MediaManagerViewModel viewModel ||
            viewModel.SelectedItem is not { } item)
        {
            return;
        }

        var result = MessageBox.Show(
            Window.GetWindow(this),
            $"Remove “{item.DisplayName}” from the AICAST library?\n\nThe original file will not be deleted.",
            "Remove media entry",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result == MessageBoxResult.Yes)
        {
            await viewModel.RemoveSelectedAsync();
        }
    }
}
