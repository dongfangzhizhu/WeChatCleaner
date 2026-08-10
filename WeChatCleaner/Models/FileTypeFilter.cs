namespace WeChatCleaner.Models;

/// <summary>文件类型过滤器，用于按扩展名快速勾选文件</summary>
public class FileTypeFilter
{
    /// <summary>扩展名（含点，如 ".jpg"，或 "无扩展名"）</summary>
    public string Extension { get; init; } = string.Empty;

    /// <summary>该类型文件数量</summary>
    public int Count { get; init; }

    public override string ToString() => Extension;
}
