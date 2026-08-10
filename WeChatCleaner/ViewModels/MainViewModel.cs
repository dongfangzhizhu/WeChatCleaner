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

    [ObservableProperty]
    private int _totalGroups;

    [ObservableProperty]
    private int _totalDuplicateFiles;

    [ObservableProperty]
    private string _totalSavable = string.Empty;

    [ObservableProperty]
    private ScanPhase _currentPhase = ScanPhase.Completed;

    // ─── Checkbox 相关属性 ─────────────────────────────────────────────

    /// <summary>已勾选文件数量</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCheckedItems))]
    [NotifyPropertyChangedFor(nameof(HasCheckedInfo))]
    private int _checkedCount;

    /// <summary>已勾选文件总大小（格式化字符串）</summary>
    [ObservableProperty]
    private string _checkedSizeDisplay = string.Empty;

    /// <summary>列表头全选 CheckBox 状态（三态）</summary>
    [ObservableProperty]
    private bool? _isAllChecked = false;

    private bool _suppressAllCheckedChange = false;

    /// <summary>文件类型过滤器列表</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResults))]
    private ObservableCollection<FileTypeFilter> _fileTypeFilters = new();

    // ─── Computed ──────────────────────────────────────────────────────

    public bool IsNotScanning => !IsScanning;
    public bool HasResults => FileItems.Count > 0;
    public bool HasSelectionInfo => !string.IsNullOrEmpty(SelectionInfo);
    public bool HasCheckedItems => CheckedCount > 0;
    public bool HasCheckedInfo => CheckedCount > 0;

    // ─── Sort ──────────────────────────────────────────────────────────
    private string _sortColumn = string.Empty;
    private ListSortDirection _sortDirection = ListSortDirection.Ascending;

    // ─── Cancel ────────────────────────────────────────────────────────
    private CancellationTokenSource? _scanCts;

    // ─── Selection (ListView highlight) ───────────────────────────────
    private readonly List<FileItem> _selectedItems = new();

    // ─── Constructor ──────────────────────────────────────────────────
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

        IsScanning = true;
        ProgressValue = 0;
        ProgressMax = 100;
        IsIndeterminate = false;
        FileItems.Clear();
        FileTypeFilters.Clear();
        SelectionInfo = string.Empty;
        TotalGroups = 0;
        TotalDuplicateFiles = 0;
        TotalSavable = string.Empty;
        StatusText = "正在初始化...";
        ResetCheckedStats();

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
    private void CancelScan() => _scanCts?.Cancel();

    [RelayCommand]
    private void SelectAllDuplicates()
        => SelectAllDuplicatesRequested?.Invoke(this, EventArgs.Empty);

    public event EventHandler? SelectAllDuplicatesRequested;

    [RelayCommand]
    private void OpenFileLocation(FileItem? item)
    {
        if (item == null) return;
        try { FileOperationService.OpenFileLocation(item.FilePath); }
        catch (Exception ex)
        {
            MessageBox.Show($"无法打开文件位置：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ─── Checkbox Commands ─────────────────────────────────────────────

    /// <summary>全勾选</summary>
    [RelayCommand]
    private void CheckAll()
    {
        foreach (var item in FileItems) item.IsChecked = true;
        RefreshCheckedStats();
        _suppressAllCheckedChange = true;
        IsAllChecked = true;
        _suppressAllCheckedChange = false;
    }

    /// <summary>全取消勾选</summary>
    [RelayCommand]
    private void UncheckAll()
    {
        foreach (var item in FileItems) item.IsChecked = false;
        RefreshCheckedStats();
        _suppressAllCheckedChange = true;
        IsAllChecked = false;
        _suppressAllCheckedChange = false;
    }

    /// <summary>仅勾选状态为"重复"的项</summary>
    [RelayCommand]
    private void CheckDuplicatesOnly()
    {
        foreach (var item in FileItems)
            item.IsChecked = item.Status == FileStatus.Duplicate;
        RefreshCheckedStats();
        SyncAllCheckedState();
    }

    /// <summary>按文件类型勾选</summary>
    [RelayCommand]
    private void SelectByFileType(FileTypeFilter? filter)
    {
        if (filter == null) return;
        foreach (var item in FileItems)
        {
            var ext = string.IsNullOrEmpty(Path.GetExtension(item.FilePath))
                ? "无扩展名"
                : Path.GetExtension(item.FilePath).ToLowerInvariant();
            if (ext == filter.Extension)
                item.IsChecked = true;
        }
        RefreshCheckedStats();
        SyncAllCheckedState();
    }

    /// <summary>列表头 CheckBox 变化时全选/全消</summary>
    partial void OnIsAllCheckedChanged(bool? value)
    {
        if (_suppressAllCheckedChange) return;
        if (value == true) CheckAll();
        else if (value == false) UncheckAll();
    }

    /// <summary>单个 FileItem CheckBox 勾选状态变化时调用（从 View 触发）</summary>
    public void OnFileItemCheckChanged()
    {
        RefreshCheckedStats();
        SyncAllCheckedState();
    }

    // ─── Mark Status ──────────────────────────────────────────────────

    [RelayCommand]
    private void MarkSelectedAsKeep()
    {
        foreach (var item in _selectedItems) item.Status = FileStatus.Keep;
        UpdateSelectionInfo(_selectedItems);
    }

    [RelayCommand]
    private void MarkSelectedAsDuplicate()
    {
        foreach (var item in _selectedItems) item.Status = FileStatus.Duplicate;
        UpdateSelectionInfo(_selectedItems);
    }

    // ─── Selection (ListView highlight) ───────────────────────────────

    public void OnSelectionChanged(IList<FileItem> selected)
    {
        _selectedItems.Clear();
        _selectedItems.AddRange(selected);
        UpdateSelectionInfo(selected);
    }

    // ─── Delete ───────────────────────────────────────────────────────

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        var checkedItems = FileItems.Where(f => f.IsChecked).ToList();
        if (checkedItems.Count == 0)
        {
            MessageBox.Show("请先勾选要清理的文件。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var paths = checkedItems.Select(f => f.FilePath).ToList();
        var result = MessageBox.Show(
            $"确定要将勾选的 {paths.Count} 个文件移至回收站吗？\n\n这不会永久删除文件，您可以在回收站中找回。",
            "清理确认",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        DeleteProgressRequested?.Invoke(this, new DeleteRequestEventArgs(paths, checkedItems));
    }

    public event EventHandler<DeleteRequestEventArgs>? DeleteProgressRequested;

    public void OnDeleteCompleted(IEnumerable<FileItem> deletedItems)
    {
        foreach (var item in deletedItems)
            FileItems.Remove(item);

        SelectionInfo = string.Empty;
        _selectedItems.Clear();
        ResetCheckedStats();
        RebuildFileTypeFilters();
        RecalcStats();
    }

    // ─── Sort ─────────────────────────────────────────────────────────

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

    // ─── Internal ─────────────────────────────────────────────────────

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
            var sorted = paths.OrderBy(p => p.Length).ToList();
            for (int i = 0; i < sorted.Count; i++)
            {
                var status = i == 0 ? FileStatus.Keep : FileStatus.Duplicate;
                var item = FileItem.FromFileInfo(sorted[i], groupIdx, status);
                // 默认勾选重复项
                item.IsChecked = status == FileStatus.Duplicate;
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

        RebuildFileTypeFilters();
        RefreshCheckedStats();
        SyncAllCheckedState();
        OnPropertyChanged(nameof(HasResults));
    }

    private void RebuildFileTypeFilters()
    {
        FileTypeFilters.Clear();
        var groups = FileItems
            .GroupBy(f =>
            {
                var ext = Path.GetExtension(f.FilePath);
                return string.IsNullOrEmpty(ext) ? "无扩展名" : ext.ToLowerInvariant();
            })
            .OrderByDescending(g => g.Count())
            .Select(g => new FileTypeFilter { Extension = g.Key, Count = g.Count() });

        foreach (var f in groups)
            FileTypeFilters.Add(f);
    }

    private void RefreshCheckedStats()
    {
        var checkedItems = FileItems.Where(f => f.IsChecked).ToList();
        CheckedCount = checkedItems.Count;
        long totalBytes = checkedItems.Sum(f => f.SizeBytes);
        CheckedSizeDisplay = FileItem.FormatSize(totalBytes);
    }

    private void ResetCheckedStats()
    {
        CheckedCount = 0;
        CheckedSizeDisplay = string.Empty;
        _suppressAllCheckedChange = true;
        IsAllChecked = false;
        _suppressAllCheckedChange = false;
    }

    private void SyncAllCheckedState()
    {
        _suppressAllCheckedChange = true;
        if (FileItems.Count == 0)
            IsAllChecked = false;
        else if (FileItems.All(f => f.IsChecked))
            IsAllChecked = true;
        else if (FileItems.All(f => !f.IsChecked))
            IsAllChecked = false;
        else
            IsAllChecked = null; // 三态：部分选中
        _suppressAllCheckedChange = false;
    }

    private void UpdateSelectionInfo(IList<FileItem> selected)
    {
        if (selected.Count == 0)
        {
            SelectionInfo = string.Empty;
            return;
        }
        long total = selected.Sum(f => f.SizeBytes);
        SelectionInfo = $"已高亮 {selected.Count} 个文件（{FileItem.FormatSize(total)}）";
    }

    private void RecalcStats()
    {
        var groups = FileItems.Select(f => f.GroupIndex).Distinct().Count();
        TotalGroups = groups;
        TotalDuplicateFiles = FileItems.Count;
        long savable = FileItems.Where(f => f.Status == FileStatus.Duplicate).Sum(f => f.SizeBytes);
        TotalSavable = FileItem.FormatSize(savable);
        StatusText = FileItems.Count == 0
            ? "所有重复文件已清理完毕 ✓"
            : $"找到 {groups} 组重复，共 {FileItems.Count} 个文件，可释放 {TotalSavable}";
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
