using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WeChatCleaner.Models;
using WeChatCleaner.ViewModels;
using WeChatCleaner.Views;

namespace WeChatCleaner;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;

        // 订阅 ViewModel 事件
        _vm.SelectAllDuplicatesRequested += OnSelectAllDuplicatesRequested;
        _vm.DeleteProgressRequested += OnDeleteProgressRequested;
    }

    // ─── Title Bar ────────────────────────────────────────────────────

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) ToggleMaximize();
        else DragMove();
    }

    private void MinBtn_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void MaxBtn_Click(object sender, RoutedEventArgs e)
        => ToggleMaximize();

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
        => Close();

    private void ToggleMaximize()
        => WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

    // ─── ListView SelectionChanged ─────────────────────────────────────

    private void FileListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = FileListView.SelectedItems
            .OfType<FileItem>()
            .ToList();
        _vm.OnSelectionChanged(selected);
    }

    // ─── CheckBox Changed ─────────────────────────────────────────────

    private void FileItem_CheckChanged(object sender, RoutedEventArgs e)
    {
        _vm.OnFileItemCheckChanged();
    }

    // ─── Column Header Sort ───────────────────────────────────────────

    private void ColumnHeader_Click(object sender, RoutedEventArgs e)
    {
        if (sender is GridViewColumnHeader header && header.Tag is string column)
            _vm.SortBy(column);
    }

    // ─── Context Menu ─────────────────────────────────────────────────

    private void ContextMenu_OpenLocation(object sender, RoutedEventArgs e)
    {
        var item = FileListView.SelectedItem as FileItem;
        _vm.OpenFileLocationCommand.Execute(item);
    }

    private void ContextMenu_MarkKeep(object sender, RoutedEventArgs e)
    {
        foreach (var item in FileListView.SelectedItems.OfType<FileItem>().ToList())
            item.Status = FileStatus.Keep;
        _vm.OnSelectionChanged(FileListView.SelectedItems.OfType<FileItem>().ToList());
    }

    private void ContextMenu_MarkDuplicate(object sender, RoutedEventArgs e)
    {
        foreach (var item in FileListView.SelectedItems.OfType<FileItem>().ToList())
            item.Status = FileStatus.Duplicate;
        _vm.OnSelectionChanged(FileListView.SelectedItems.OfType<FileItem>().ToList());
    }

    // ─── Select All Duplicates ────────────────────────────────────────

    private void OnSelectAllDuplicatesRequested(object? sender, EventArgs e)
    {
        FileListView.SelectedItems.Clear();
        foreach (var item in _vm.FileItems.Where(f => f.Status == FileStatus.Duplicate))
            FileListView.SelectedItems.Add(item);
    }

    // ─── Delete ───────────────────────────────────────────────────────

    private void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        _vm.DeleteSelectedCommand.Execute(null);
    }

    private void OnDeleteProgressRequested(object? sender, DeleteRequestEventArgs e)
    {
        var dialog = new DeleteProgressDialog(this, e.FilePaths, e.FileItems);
        dialog.ShowDialog();
        if (dialog.DeletedItems.Count > 0)
            _vm.OnDeleteCompleted(dialog.DeletedItems);
    }
}