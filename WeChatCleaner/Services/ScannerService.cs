using System.IO;
using System.Security.Cryptography;
using WeChatCleaner.Models;

namespace WeChatCleaner.Services;

/// <summary>
/// 三级哈希重复文件扫描服务。
/// 算法：文件大小分组 → 头部哈希(1KB) → 全量 SHA256 哈希。
/// 与原 Python 实现逻辑完全对应。
/// </summary>
public class ScannerService
{
    private const int HeadReadBytes = 1024;
    private const int BlockSize = 65536;

    /// <summary>
    /// 异步扫描指定目录，返回重复文件分组字典。
    /// </summary>
    /// <param name="scanPath">扫描根目录</param>
    /// <param name="progress">进度回调</param>
    /// <param name="ct">取消令牌</param>
    /// <returns>{SHA256哈希: [文件路径列表]}</returns>
    public async Task<Dictionary<string, List<string>>> FindDuplicatesAsync(
        string scanPath,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() => FindDuplicatesCore(scanPath, progress, ct), ct);
    }

    private Dictionary<string, List<string>> FindDuplicatesCore(
        string scanPath,
        IProgress<ScanProgress>? progress,
        CancellationToken ct)
    {
        // ─── 阶段 0：统计文件总数（不定进度） ─────────────────────────
        progress?.Report(new ScanProgress(0, 0, "正在统计文件总数...", ScanPhase.Counting));

        int totalFiles = 0;
        foreach (var _ in EnumerateAllFiles(scanPath))
        {
            ct.ThrowIfCancellationRequested();
            totalFiles++;
        }

        progress?.Report(new ScanProgress(0, totalFiles,
            $"共找到 {totalFiles} 个文件，开始分析...", ScanPhase.Scanning));

        // ─── 阶段 1：按文件大小分组 ────────────────────────────────────
        var sizeGroups = new Dictionary<long, List<string>>();
        int processed = 0;

        foreach (var filePath in EnumerateAllFiles(scanPath))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var fi = new FileInfo(filePath);
                if (fi.Length > 0)
                {
                    if (!sizeGroups.TryGetValue(fi.Length, out var list))
                    {
                        list = new List<string>();
                        sizeGroups[fi.Length] = list;
                    }
                    list.Add(filePath);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            processed++;
            if (processed % 100 == 0)
            {
                progress?.Report(new ScanProgress(processed, totalFiles,
                    "正在按大小筛选...", ScanPhase.Scanning));
            }
        }

        // ─── 阶段 2：对大小相同的文件，计算头部哈希 ────────────────────
        int potentialCount = sizeGroups.Values.Where(v => v.Count >= 2).Sum(v => v.Count);
        int hashProcessed = 0;

        var partialHashGroups = new Dictionary<(long size, string hash), List<string>>();

        foreach (var (size, paths) in sizeGroups)
        {
            if (paths.Count < 2) continue;

            foreach (var path in paths)
            {
                ct.ThrowIfCancellationRequested();
                var h = ComputeHash(path, partial: true);
                if (h != null)
                {
                    var key = (size, h);
                    if (!partialHashGroups.TryGetValue(key, out var list))
                    {
                        list = new List<string>();
                        partialHashGroups[key] = list;
                    }
                    list.Add(path);
                }

                hashProcessed++;
                if (hashProcessed % 10 == 0 && potentialCount > 0)
                {
                    double p = 0.5 * totalFiles + 0.25 * totalFiles * (hashProcessed / (double)potentialCount);
                    progress?.Report(new ScanProgress(p, totalFiles,
                        "正在计算头部哈希...", ScanPhase.Scanning));
                }
            }
        }

        // ─── 阶段 3：全量哈希确认 ──────────────────────────────────────
        int fullHashTotal = partialHashGroups.Values.Where(v => v.Count >= 2).Sum(v => v.Count);
        int fullHashProcessed = 0;

        var duplicates = new Dictionary<string, List<string>>();

        foreach (var ((_, _), paths) in partialHashGroups)
        {
            if (paths.Count < 2) continue;

            foreach (var path in paths)
            {
                ct.ThrowIfCancellationRequested();
                var h = ComputeHash(path, partial: false);
                if (h != null)
                {
                    if (!duplicates.TryGetValue(h, out var list))
                    {
                        list = new List<string>();
                        duplicates[h] = list;
                    }
                    list.Add(path);
                }

                fullHashProcessed++;
                if (fullHashTotal > 0)
                {
                    double p = 0.75 * totalFiles + 0.25 * totalFiles * (fullHashProcessed / (double)fullHashTotal);
                    progress?.Report(new ScanProgress(p, totalFiles,
                        "正在进行全量校验...", ScanPhase.Scanning));
                }
            }
        }

        // ─── 阶段 4：过滤仅含1个文件的组 ──────────────────────────────
        progress?.Report(new ScanProgress(totalFiles, totalFiles,
            "扫描完成", ScanPhase.Completed));

        return duplicates
            .Where(kv => kv.Value.Count >= 2)
            .ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    // ─── 辅助方法 ─────────────────────────────────────────────────────

    private static IEnumerable<string> EnumerateAllFiles(string root)
    {
        return Directory.EnumerateFiles(root, "*", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.System
        });
    }

    private static string? ComputeHash(string filePath, bool partial)
    {
        try
        {
            using var sha256 = SHA256.Create();
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read,
                FileShare.Read, bufferSize: BlockSize, useAsync: false);

            if (partial)
            {
                var buf = new byte[HeadReadBytes];
                int read = fs.Read(buf, 0, HeadReadBytes);
                sha256.TransformFinalBlock(buf, 0, read);
            }
            else
            {
                sha256.ComputeHash(fs);
            }

            var hashBytes = partial ? sha256.Hash! : sha256.Hash!;
            return Convert.ToHexString(hashBytes).ToLowerInvariant();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
