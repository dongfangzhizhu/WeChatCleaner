using System.Diagnostics;
using System.IO;
using Microsoft.VisualBasic.FileIO;

namespace WeChatCleaner.Services;

/// <summary>
/// 文件操作服务：移至回收站、打开所在文件夹。
/// </summary>
public class FileOperationService
{
    /// <summary>
    /// 批量将文件移至系统回收站（并发执行）。
    /// </summary>
    /// <param name="files">要删除的文件路径列表</param>
    /// <param name="progress">进度回调 (processed, total, filePath, success)</param>
    /// <param name="ct">取消令牌</param>
    /// <returns>操作结果摘要</returns>
    public async Task<DeleteResult> MoveToRecycleBinAsync(
        IReadOnlyList<string> files,
        IProgress<DeleteProgress>? progress = null,
        CancellationToken ct = default)
    {
        int successCount = 0;
        var errors = new List<string>();
        int processed = 0;
        var total = files.Count;
        var lockObj = new object();

        // 并发执行（最多10线程，与原 Python 一致）
        var semaphore = new SemaphoreSlim(10, 10);

        var tasks = files.Select(async filePath =>
        {
            await semaphore.WaitAsync(ct);
            try
            {
                if (ct.IsCancellationRequested) return;

                bool ok = false;
                string? errorMsg = null;

                try
                {
                    var attributes = File.GetAttributes(filePath);
                    if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                        (attributes & FileAttributes.Directory) != 0)
                    {
                        throw new IOException("目标不是普通文件，已拒绝操作。");
                    }
                    FileSystem.DeleteFile(
                        filePath,
                        UIOption.OnlyErrorDialogs,
                        RecycleOption.SendToRecycleBin);
                    ok = true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    errorMsg = $"{Path.GetFileName(filePath)}: {ex.Message}";
                }

                lock (lockObj)
                {
                    processed++;
                    if (ok) successCount++;
                    else if (errorMsg != null) errors.Add(errorMsg);
                }

                progress?.Report(new DeleteProgress(processed, total, filePath, ok));
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks);

        return new DeleteResult(successCount, errors);
    }

    /// <summary>
    /// 在资源管理器中打开文件所在文件夹并选中该文件。
    /// </summary>
    public static void OpenFileLocation(string filePath)
    {
        if (!File.Exists(filePath))
        {
            // 文件不存在，尝试打开目录
            var dir = Path.GetDirectoryName(filePath);
            if (dir != null && Directory.Exists(dir))
                Process.Start(new ProcessStartInfo("explorer.exe")
                {
                    UseShellExecute = true,
                    ArgumentList = { dir }
                });
            return;
        }

        // 使用 ArgumentList 避免手工拼接 explorer 参数。
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            UseShellExecute = true,
            ArgumentList = { $"/select,\"{filePath}\"" }
        });
    }
}

/// <summary>单个文件删除进度报告</summary>
public record DeleteProgress(int Processed, int Total, string FilePath, bool Success);

/// <summary>批量删除结果</summary>
public record DeleteResult(int SuccessCount, List<string> Errors)
{
    public bool HasErrors => Errors.Count > 0;
    public int ErrorCount => Errors.Count;
}
