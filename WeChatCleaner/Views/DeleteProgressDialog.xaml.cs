using System.Windows;
using System.Windows.Controls;
using WeChatCleaner.Models;
using WeChatCleaner.Services;

namespace WeChatCleaner.Views;

/// <summary>
/// 删除进度对话框 Code-Behind。
/// 接收文件列表，执行并发回收站删除，实时更新进度条。
/// </summary>
public partial class DeleteProgressDialog : Window
{
    private readonly List<string> _filePaths;
    private readonly List<FileItem> _fileItems;
    private readonly FileOperationService _fileOps = new();
    private CancellationTokenSource _cts = new();
    private bool _stopped = false;

    /// <summary>删除完成后返回实际成功删除的 FileItem 列表</summary>
    public List<FileItem> DeletedItems { get; private set; } = new();

    public DeleteProgressDialog(Window owner, List<string> filePaths, List<FileItem> fileItems)
    {
        InitializeComponent();
        Owner = owner;
        _filePaths = filePaths;
        _fileItems = fileItems;

        // 拖动支持
        MouseLeftButtonDown += (_, e) => DragMove();

        Loaded += async (_, _) => await RunDeleteAsync();
    }

    private async Task RunDeleteAsync()
    {
        var total = _filePaths.Count;
        var pathToItem = _fileItems.ToDictionary(f => f.FilePath, f => f);

        var progress = new Progress<DeleteProgress>(p =>
        {
            // 更新进度条宽度
            double pct = total > 0 ? (double)p.Processed / total : 0;
            double maxWidth = ProgressFill.Parent is Grid g ? g.ActualWidth : 400;
            ProgressFill.Width = Math.Max(0, pct * maxWidth);

            StatusTextBlock.Text = $"已处理：{p.Processed} / {total}";

            if (p.Success && pathToItem.TryGetValue(p.FilePath, out var item))
                DeletedItems.Add(item);
        });

        try
        {
            var result = await _fileOps.MoveToRecycleBinAsync(_filePaths, progress, _cts.Token);

            // 关闭对话框并显示结果
            await Dispatcher.InvokeAsync(() =>
            {
                Close();
                ShowReport(result, _stopped);
            });
        }
        catch (OperationCanceledException)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                Close();
                ShowReport(new DeleteResult(DeletedItems.Count, new List<string>()), stopped: true);
            });
        }
        catch (Exception ex)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                Close();
                MessageBox.Show($"清理过程中出错：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            });
        }
    }

    private void ShowReport(DeleteResult result, bool stopped)
    {
        if (stopped)
        {
            MessageBox.Show(
                $"清理已停止。\n成功移至回收站：{result.SuccessCount} 个文件",
                "已停止", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else if (result.SuccessCount > 0 && !result.HasErrors)
        {
            MessageBox.Show(
                $"已成功将 {result.SuccessCount} 个文件移动至系统回收站。",
                "清理完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        if (result.HasErrors)
        {
            var errDetail = string.Join("\n", result.Errors.Take(5));
            if (result.ErrorCount > 5)
                errDetail += $"\n...以及其他 {result.ErrorCount - 5} 个错误";

            MessageBox.Show(
                $"成功：{result.SuccessCount} 个\n失败：{result.ErrorCount} 个\n\n失败详情：\n{errDetail}",
                "部分失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        _stopped = true;
        StopButton.IsEnabled = false;
        StatusTextBlock.Text = "正在停止...";
        _cts.Cancel();
    }
}
