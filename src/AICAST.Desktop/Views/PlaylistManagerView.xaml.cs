using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AICAST.Desktop.ViewModels;
using AICAST.Media.Models;
using AICAST.Playlist.Models;
using Microsoft.Win32;

namespace AICAST.Desktop.Views;

public partial class PlaylistManagerView : UserControl
{
    private Point _dragStartPoint;

    public PlaylistManagerView()
    {
        InitializeComponent();
    }

    private async void AddSelectedMedia_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not PlaylistManagerViewModel viewModel)
        {
            return;
        }

        var selectedMediaIds = AvailableMediaList.SelectedItems
            .OfType<MediaItem>()
            .Select(item => item.Id)
            .ToArray();
        await viewModel.AddMediaAsync(selectedMediaIds);
        AvailableMediaList.SelectedItems.Clear();
    }

    private async void DeletePlaylist_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not PlaylistManagerViewModel viewModel ||
            viewModel.SelectedPlaylist is not { } playlist)
        {
            return;
        }

        var result = MessageBox.Show(
            Window.GetWindow(this),
            $"Delete playlist “{playlist.Name}” and its ordered item list?\n\nMedia files in the library will not be deleted.",
            "Delete playlist",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result == MessageBoxResult.Yes)
        {
            await viewModel.DeleteSelectedPlaylistAsync();
        }
    }

    private async void ImportPlaylist_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import AICAST playlist",
            Filter = "AICAST playlist (*.aicast-playlist.json)|*.aicast-playlist.json|JSON file (*.json)|*.json",
            CheckFileExists = true,
            ValidateNames = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true &&
            DataContext is PlaylistManagerViewModel viewModel)
        {
            await viewModel.ImportPlaylistAsync(dialog.FileName);
        }
    }

    private async void ExportPlaylist_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not PlaylistManagerViewModel viewModel ||
            viewModel.SelectedPlaylist is not { } playlist)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Export AICAST playlist",
            Filter = "AICAST playlist (*.aicast-playlist.json)|*.aicast-playlist.json",
            DefaultExt = ".aicast-playlist.json",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = $"{playlist.Name}.aicast-playlist.json"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            await viewModel.ExportSelectedAsync(dialog.FileName);
        }
    }

    private void PlaylistItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(PlaylistItemsGrid);
    }

    private void PlaylistItem_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed ||
            DataContext is not PlaylistManagerViewModel viewModel ||
            viewModel.SelectedItem is not { } selectedItem)
        {
            return;
        }

        var currentPosition = e.GetPosition(PlaylistItemsGrid);
        if (Math.Abs(currentPosition.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(currentPosition.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var data = new DataObject(typeof(Guid), selectedItem.Id);
        DragDrop.DoDragDrop(PlaylistItemsGrid, data, DragDropEffects.Move);
    }

    private void PlaylistItems_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(Guid)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private async void PlaylistItems_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(Guid)) ||
            e.Data.GetData(typeof(Guid)) is not Guid itemId ||
            DataContext is not PlaylistManagerViewModel viewModel ||
            viewModel.SelectedPlaylist is not { } playlist)
        {
            return;
        }

        var targetRow = FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject);
        var targetPosition = targetRow is null
            ? playlist.Items.Count - 1
            : targetRow.GetIndex();
        var sourceItem = playlist.Items.FirstOrDefault(item => item.Id == itemId);
        if (sourceItem is null)
        {
            return;
        }

        if (targetRow is not null && sourceItem.Position < targetPosition)
        {
            targetPosition--;
        }

        targetPosition = Math.Clamp(targetPosition, 0, Math.Max(0, playlist.Items.Count - 1));
        if (sourceItem.Position != targetPosition)
        {
            await viewModel.ReorderItemAsync(itemId, targetPosition);
        }

        e.Handled = true;
    }

    private static T? FindAncestor<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not null)
        {
            if (element is T ancestor)
            {
                return ancestor;
            }

            element = VisualTreeHelper.GetParent(element);
        }

        return null;
    }
}
