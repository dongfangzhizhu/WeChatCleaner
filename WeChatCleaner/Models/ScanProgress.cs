namespace WeChatCleaner.Models;

/// <summary>
/// 扫描进度报告，通过 IProgress&lt;ScanProgress&gt; 从后台传到 UI 线程。
/// </summary>
public record ScanProgress(
    double Current,
    double Total,
    string StatusText,
    ScanPhase Phase = ScanPhase.Scanning);

/// <summary>扫描阶段</summary>
public enum ScanPhase
{
    /// <summary>正在统计文件总数（不定进度）</summary>
    Counting,
    /// <summary>扫描中（确定进度）</summary>
    Scanning,
    /// <summary>完成</summary>
    Completed,
    /// <summary>出错</summary>
    Error
}
