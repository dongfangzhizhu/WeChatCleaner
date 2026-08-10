using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WeChatCleaner.Models;

/// <summary>文件状态枚举</summary>
public enum FileStatus
{
    Keep,       // 保留（绿色）
    Duplicate   // 重复（红色）
}

/// <summary>
/// 表示扫描结果中的一个文件条目，支持 MVVM 绑定。
/// </summary>
public partial class FileItem : ObservableObject
{
    /// <summary>所属重复组序号（从1开始）</summary>
    [ObservableProperty]
    private int _groupIndex;

    /// <summary>文件完整路径</summary>
    [ObservableProperty]
    private string _filePath = string.Empty;

    /// <summary>文件大小（字节）</summary>
    [ObservableProperty]
    private long _sizeBytes;

    /// <summary>文件最后修改时间</summary>
    [ObservableProperty]
    private DateTime _lastModified;

    /// <summary>文件状态（保留/重复）</summary>
    [ObservableProperty]
    private FileStatus _status;

    /// <summary>是否被 Checkbox 勾选（用于删除操作）</summary>
    [ObservableProperty]
    private bool _isChecked;

    // ─── 计算属性 ───────────────────────────────────────────

    /// <summary>格式化的文件大小字符串，例如 "2.35 MB"</summary>
    public string SizeDisplay => FormatSize(SizeBytes);

    /// <summary>格式化的修改时间字符串</summary>
    public string LastModifiedDisplay => LastModified.ToString("yyyy-MM-dd HH:mm:ss");

    /// <summary>状态中文显示</summary>
    public string StatusDisplay => Status == FileStatus.Keep ? "保留" : "重复";

    /// <summary>文件名（不含路径）</summary>
    public string FileName => Path.GetFileName(FilePath);

    /// <summary>所在文件夹</summary>
    public string DirectoryPath => Path.GetDirectoryName(FilePath) ?? string.Empty;

    // ─── 静态辅助 ────────────────────────────────────────────

    public static string FormatSize(long bytes)
    {
        const double kb = 1024d;
        const double mb = kb * 1024;
        const double gb = mb * 1024;
        const double tb = gb * 1024;

        return bytes switch
        {
            < 1024 => $"{bytes} B",
            < (long)mb => $"{bytes / kb:F2} KB",
            < (long)gb => $"{bytes / mb:F2} MB",
            < (long)tb => $"{bytes / gb:F2} GB",
            _ => $"{bytes / tb:F2} TB"
        };
    }

    /// <summary>从磁盘文件信息创建 FileItem</summary>
    public static FileItem FromFileInfo(string path, int groupIndex, FileStatus status)
    {
        var fi = new FileInfo(path);
        return new FileItem
        {
            FilePath = path,
            GroupIndex = groupIndex,
            SizeBytes = fi.Exists ? fi.Length : 0,
            LastModified = fi.Exists ? fi.LastWriteTime : DateTime.MinValue,
            Status = status
        };
    }
}
