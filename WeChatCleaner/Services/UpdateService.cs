using System.IO.Compression;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WeChatCleaner.Services;

public sealed record UpdateManifest(
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("downloadUrl")] string DownloadUrl,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("releaseUrl")] string? ReleaseUrl = null);

public sealed record UpdateCheckResult(UpdateManifest? Manifest, bool IsNewVersion)
{
    public static UpdateCheckResult None => new(null, false);
}

/// <summary>Windows 更新服务：只信任 HTTPS 清单并校验发布包 SHA-256。</summary>
public sealed class UpdateService
{
    public static string CurrentVersion =>
        typeof(UpdateService).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    private const long MaxPackageBytes = 250L * 1024 * 1024;
    private static readonly Uri ManifestUri = new(
        "https://github.com/dongfangzhizhu/WeChatCleaner/releases/latest/download/update.json");
    private static readonly HttpClient Client = CreateClient();

    public async Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            await using var stream = await Client.GetStreamAsync(ManifestUri, ct);
            var manifest = await JsonSerializer.DeserializeAsync<UpdateManifest>(stream, cancellationToken: ct);
            if (manifest is null || !Version.TryParse(manifest.Version, out var version) ||
                !Version.TryParse(CurrentVersion, out var current) || version <= current ||
                !IsAllowedDownload(manifest.DownloadUrl) || !IsSha256(manifest.Sha256))
                return UpdateCheckResult.None;
            return new UpdateCheckResult(manifest, true);
        }
        catch (HttpRequestException) { return UpdateCheckResult.None; }
        catch (JsonException) { return UpdateCheckResult.None; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return UpdateCheckResult.None; }
    }

    public async Task<string> DownloadAndPrepareAsync(UpdateManifest manifest, CancellationToken ct = default)
    {
        if (!IsAllowedDownload(manifest.DownloadUrl) || !IsSha256(manifest.Sha256))
            throw new InvalidDataException("更新地址或校验值无效。");

        var root = Path.Combine(Path.GetTempPath(), "WeChatCleaner", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var zipPath = Path.Combine(root, "update.zip");
        var extractPath = Path.Combine(root, "payload");
        try
        {
            using var response = await Client.GetAsync(new Uri(manifest.DownloadUrl), HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > MaxPackageBytes)
                throw new InvalidDataException("更新包过大。");
            await using (var input = await response.Content.ReadAsStreamAsync(ct))
            await using (var output = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await CopyLimitedAsync(input, output, MaxPackageBytes, ct);
            }
            await using (var file = File.OpenRead(zipPath))
            {
                var actual = Convert.ToHexString(await SHA256.HashDataAsync(file, ct));
                if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actual), Convert.FromHexString(manifest.Sha256)))
                    throw new InvalidDataException("更新包校验失败。");
            }
            Directory.CreateDirectory(extractPath);
            ZipFile.ExtractToDirectory(zipPath, extractPath, overwriteFiles: false);
            ValidateExtractedPayload(extractPath);
            return extractPath;
        }
        catch
        {
            TryDelete(root);
            throw;
        }
    }

    public static string CreateUpdater(string payloadPath)
    {
        var script = Path.Combine(Path.GetTempPath(), "WeChatCleaner", Guid.NewGuid().ToString("N") + ".ps1");
        Directory.CreateDirectory(Path.GetDirectoryName(script)!);
        var appPath = Environment.ProcessPath ?? throw new InvalidOperationException("无法定位程序路径。");
        static string Encode(string value) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(value));
        var content = $"$ErrorActionPreference = 'Stop'\n" +
            "$payload = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Encode(payloadPath) + "'))\n" +
            "$target = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Encode(AppContext.BaseDirectory.TrimEnd('\\')) + "'))\n" +
            "$app = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Encode(appPath) + "'))\n" +
            "Start-Sleep -Seconds 2\n" +
            "$backup = Join-Path ([IO.Path]::GetTempPath()) ('WeChatCleaner-backup-' + [Guid]::NewGuid().ToString('N'))\n" +
            "New-Item -ItemType Directory -Path $backup | Out-Null\n" +
            "try {\n" +
            "  & robocopy $target $backup /E /COPY:DAT /R:2 /W:1 | Out-Null\n" +
            "  & robocopy $payload $target /E /COPY:DAT /R:3 /W:1 | Out-Null\n" +
            "  if ($LASTEXITCODE -gt 7) { throw '复制更新文件失败' }\n" +
            "  Start-Process -FilePath $app\n" +
            "} catch {\n" +
            "  & robocopy $backup $target /E /COPY:DAT /R:3 /W:1 | Out-Null\n" +
            "  Start-Process -FilePath $app\n" +
            "} finally {\n" +
            "  Remove-Item -LiteralPath $payload -Recurse -Force -ErrorAction SilentlyContinue\n" +
            "  Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue\n" +
            "  Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue\n" +
            "}\n";
        File.WriteAllText(script, content);
        return script;
    }

    private static HttpClient CreateClient() => new() { Timeout = TimeSpan.FromSeconds(30) };
    private static bool IsAllowedDownload(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
    private static bool IsSha256(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
    private static async Task CopyLimitedAsync(Stream source, Stream target, long max, CancellationToken ct)
    {
        var buffer = new byte[81920]; long total = 0; int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            total += read;
            if (total > max) throw new InvalidDataException("更新包过大。");
            await target.WriteAsync(buffer.AsMemory(0, read), ct);
        }
    }
    private static void ValidateExtractedPayload(string root)
    {
        if (!File.Exists(Path.Combine(root, "WeChatCleaner.exe"))) throw new InvalidDataException("更新包缺少主程序。");
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("更新包包含不安全文件。");
    }
    private static void TryDelete(string path) { try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { } }
}