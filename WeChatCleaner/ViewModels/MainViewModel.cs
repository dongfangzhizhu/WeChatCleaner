using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WeChatCleaner.Models;
using WeChatCleaner.Services;

namespace WeChatCleaner.ViewModels;

public partial class MainViewModel : ObservableObject
{
    // ─── Services ─────────────────────────────────────────────────────
    private readonly ScannerService _scanner = new();
    private readonly FileOperationService _fileOps = new();

    // ─── Observable Properties ────────────────────────────────────────

    [ObservableProperty]
    private string _scanPath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResults))]
    private ObservableCollection<FileItem> _fileItems = new();

    /// <summary>CollectionView 用于排序，由 View 绑定</summary>
    public ICollectionView FileItemsView { get; }

    [ObservableProperty]
    private string _statusText = "准备就绪";

    [ObservableProperty]
    private double _progressValue = 0;

    [ObservableProperty]
    private double _progressMax = 100;

    [ObservableProperty]
    private bool _isIndeterminate = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotScanning))]
    private bool _isScanning = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectionInfo))]
    private string _selectionInfo = string.Empty;

    public bool HasSelectionInfo => !string.IsNullOrEmpty(SelectionInfo);

    [ObservableProperty]
    private int _totalGroups;

    [ObservableProperty]
    private int _totalDuplicateFiles;

    [ObservableProperty]
    private string _totalSavable = string.Empty;

    [ObservableProperty]
    private ScanPhase _currentPhase = ScanPhase.Completed;

    public bool IsNotScanning => !IsScanning;
    public bool HasResults => FileItems.Count > 0;

    // ─── 排序状态 ─────────────────────────────────────────────────────
    private string _sortColumn = string.Empty;
    private ListSortDirection _sortDirection = ListSortDirection.Ascending;

    // ─── 取消令牌 ─────────────────────────────────────────────────────
    private CancellationTokenSource? _scanCts;

    // ─── 选中项（由 View 同步过来）────────────────────────────────────
    private readonly List<FileItem> _selectedItems = new();

    // ─── Constructor ─────────────────────────────────────────────────
    public MainViewModel()
    {
        FileItemsView = CollectionViewSource.GetDefaultView(FileItems);
    }

    // ─── Commands ─────────────────────────────────────────────────────

    [RelayCommand]
    private void BrowseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "选择微信文件存储目录",
            Multiselect = false
        };
        if (dialog.ShowDialog() == true)
            ScanPath = dialog.FolderName;
    }

    [RelayCommand(CanExecute = nameof(CanStartScan))]
    private async Task StartScanAsync()
    {
        if (!Directory.Exists(ScanPath))
        {
            MessageBox.Show("请选择有效的文件夹路径。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 重置状态
        IsScanning = true;
        ProgressValue = 0;
        ProgressMax = 100;
        IsIndeterminate = false;
        FileItems.Clear();
        SelectionInfo = string.Empty;
        TotalGroups = 0;
        TotalDuplicateFiles = 0;
        TotalSavable = string.Empty;
        StatusText = "正在初始化...";

        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;

        var progress = new Progress<ScanProgress>(OnScanProgress);

        try
        {
            var duplicates = await _scanner.FindDuplicatesAsync(ScanPath, progress, ct);
            await Application.Current.Dispatcher.InvokeAsync(() => PopulateResults(duplicates));
        }
        catch (OperationCanceledException)
        {
            StatusText = "扫描已取消";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"扫描出错：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText = "扫描失败";
        }
        finally
        {
            IsScanning = false;
            IsIndeterminate = false;
        }
    }

    private bool CanStartScan() => !IsScanning;

    [RelayCommand]
    private void CancelScan()
    {
        _scanCts?.Cancel();
    }

    [RelayCommand]
    private void SelectAllDuplicates()
    {
        // 通知 View 选中所有 Duplicate 项
        // View 通过事件订阅此 Command 执行后刷新选中状态
        SelectAllDuplicatesRequested?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? SelectAllDuplicatesRequested;

    [RelayCommand]
    private void OpenFileLocation(FileItem? item)
    {
        if (item == null) return;
        try
        {
            FileOperationService.OpenFileLocation(item.FilePath);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"无法打开文件位置：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    private void MarkAsKeep(FileItem? item)
    {
        if (item == null) return;
        item.Status = FileStatus.Keep;
        OnPropertyChanged(nameof(FileItems));
    }

    [RelayCommand]
    private void MarkAsDuplicate(FileItem? item)
    {
        if (item == null) return;
        item.Status = FileStatus.Duplicate;
        OnPropertyChanged(nameof(FileItems));
    }

    [RelayCommand]
    private void MarkSelectedAsKeep()
    {
        foreach (var item in _selectedItems)
            item.Status = FileStatus.Keep;
        UpdateSelectionInfo(_selectedItems);
    }

    [RelayCommand]
    private void MarkSelectedAsDuplicate()
    {
        foreach (var item in _selectedItems)
            item.Status = FileStatus.Duplicate;
        UpdateSelectionInfo(_selectedItems);
    }

    /// <summary>由 View 在 SelectionChanged 时调用，同步选中项</summary>
    public void OnSelectionChanged(IList<FileItem> selected)
    {
        _selectedItems.Clear();
        _selectedItems.AddRange(selected);
        UpdateSelectionInfo(selected);
    }

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        if (_selectedItems.Count == 0)
        {
            MessageBox.Show("请先选择要清理的文件。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var paths = _selectedItems.Select(f => f.FilePath).ToList();
        var result = MessageBox.Show(
            $"确定要将选中的 {paths.Count} 个文件移至回收站吗？\n\n这不会永久删除文件，您可以在回收站中找回。",
            "清理确认",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        // 打开删除进度对话框
        DeleteProgressRequested?.Invoke(this, new DeleteRequestEventArgs(paths, _selectedItems.ToList()));
    }

    public event EventHandler<DeleteRequestEventArgs>? DeleteProgressRequested;

    /// <summary>删除完成后，从列表移除成功删除的项</summary>
    public void OnDeleteCompleted(IEnumerable<FileItem> deletedItems)
    {
        foreach (var item in deletedItems)
            FileItems.Remove(item);

        SelectionInfo = string.Empty;
        _selectedItems.Clear();

        // 重新计算统计
        RecalcStats();
    }

    // ─── 排序 ─────────────────────────────────────────────────────────

    public void SortBy(string column)
    {
        if (_sortColumn == column)
        {
            _sortDirection = _sortDirection == ListSortDirection.Ascending
                ? ListSortDirection.Descending
                : ListSortDirection.Ascending;
        }
        else
        {
            _sortColumn = column;
            _sortDirection = ListSortDirection.Ascending;
        }

        FileItemsView.SortDescriptions.Clear();
        FileItemsView.SortDescriptions.Add(new SortDescription(column, _sortDirection));
    }

    // ─── 内部方法 ─────────────────────────────────────────────────────

    private void OnScanProgress(ScanProgress p)
    {
        CurrentPhase = p.Phase;
        StatusText = p.StatusText;

        switch (p.Phase)
        {
            case ScanPhase.Counting:
                IsIndeterminate = true;
                ProgressValue = 0;
                break;
            case ScanPhase.Scanning:
                IsIndeterminate = false;
                if (p.Total > 0)
                    ProgressValue = p.Current / p.Total * 100.0;
                break;
            case ScanPhase.Completed:
                IsIndeterminate = false;
                ProgressValue = 100;
                break;
        }
    }

    private void PopulateResults(Dictionary<string, List<string>> duplicates)
    {
        int groupIdx = 1;
        long totalSavableBytes = 0;
        int totalFileCount = 0;

        foreach (var (_, paths) in duplicates)
        {
            // 保留路径最短的文件（与 Python 策略一致）
            var sorted = paths.OrderBy(p => p.Length).ToList();

            for (int i = 0; i < sorted.Count; i++)
            {
                var status = i == 0 ? FileStatus.Keep : FileStatus.Duplicate;
                var item = FileItem.FromFileInfo(sorted[i], groupIdx, status);
                FileItems.Add(item);

                if (i > 0) totalSavableBytes += item.SizeBytes;
                totalFileCount++;
            }
            groupIdx++;
        }

        TotalGroups = duplicates.Count;
        TotalDuplicateFiles = totalFileCount;
        TotalSavable = FileItem.FormatSize(totalSavableBytes);

        ProgressValue = 100;
        StatusText = duplicates.Count > 0
            ? $"完成！找到 {duplicates.Count} 组重复，共 {totalFileCount} 个文件，可释放 {TotalSavable}"
            : "扫描完成，未找到重复文件";

        OnPropertyChanged(nameof(HasResults));
    }

    private void UpdateSelectionInfo(IList<FileItem> selected)
    {
        if (selected.Count == 0)
        {
            SelectionInfo = string.Empty;
            return;
        }
        long total = selected.Sum(f => f.SizeBytes);
        SelectionInfo = $"已选中 {selected.Count} 个文件（{FileItem.FormatSize(total)}）";
    }

    private void RecalcStats()
    {
        // 重新按 GroupIndex 分组统计
        var groups = FileItems.Select(f => f.GroupIndex).Distinct().Count();
        TotalGroups = groups;
        TotalDuplicateFiles = FileItems.Count;
        long savable = FileItems.Where(f => f.Status == FileStatus.Duplicate).Sum(f => f.SizeBytes);
        TotalSavable = FileItem.FormatSize(savable);

        if (FileItems.Count == 0)
            StatusText = "所有重复文件已清理完毕 ✓";
        else
            StatusText = $"找到 {groups} 组重复，共 {FileItems.Count} 个文件，可释放 {TotalSavable}";

        OnPropertyChanged(nameof(HasResults));
    }
}

/// <summary>删除请求事件参数</summary>
public class DeleteRequestEventArgs : EventArgs
{
    public List<string> FilePaths { get; }
    public List<FileItem> FileItems { get; }

    public DeleteRequestEventArgs(List<string> filePaths, List<FileItem> fileItems)
    {
        FilePaths = filePaths;
        FileItems = fileItems;
    }
}
