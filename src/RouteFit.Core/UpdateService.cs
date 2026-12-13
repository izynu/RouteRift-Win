using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace RouteFit.Core;

/// <summary>A GitHub release as returned by the releases API (subset we use).</summary>
public sealed record ReleaseInfo(
    string TagName,
    string Name,
    string? Body,
    DateTimeOffset PublishedAt,
    string? HtmlUrl,
    IReadOnlyList<ReleaseAsset> Assets);

public sealed record ReleaseAsset(string Name, string BrowserDownloadUrl, long Size);

/// <summary>
/// Checks GitHub for a newer RouteFit release and, when asked, downloads and
/// launches the installer. It never runs an unverified binary: the download is
/// written next to a checksum and only launched if the release publishes a
/// matching <c>SHA256SUMS.txt</c>. If no checksum is published it refuses and
/// reports why, rather than silently trusting the bytes.
/// </summary>
public sealed class UpdateService
{
    public const string Repo = "izynu/RouteRift-Win";
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(20),
        DefaultRequestHeaders = { { "User-Agent", "RouteFit-Updater" } },
    };

    private readonly string _currentVersion;

    public UpdateService(string currentVersion) => _currentVersion = currentVersion;

    public async Task<ReleaseInfo?> GetLatestAsync(CancellationToken ct)
    {
        try
        {
            var json = await Http.GetFromJsonAsync<ApiRelease>($"https://api.github.com/repos/{Repo}/releases/latest", ct);
            if (json?.TagName is null) return null;
            return new ReleaseInfo(json.TagName, json.Name ?? json.TagName, json.Body,
                json.PublishedAt, json.HtmlUrl,
                (json.Assets ?? new()).Select(a => new ReleaseAsset(a.Name, a.BrowserDownloadUrl, a.Size)).ToList());
        }
        catch
        {
            return null; // offline / rate limited / no releases yet
        }
    }

    /// <summary>True when <paramref name="remoteTag"/> is newer than the running version.</summary>
    public bool IsNewer(string remoteTag)
    {
        static int[] Parse(string v) => v.TrimStart('v', 'V')
            .Split('.', '-')
            .Select(p => int.TryParse(new string(p.TakeWhile(char.IsDigit).ToArray()), out var n) ? n : 0)
            .ToArray();
        var local = Parse(_currentVersion);
        var remote = Parse(remoteTag);
        for (var i = 0; i < Math.Max(local.Length, remote.Length); i++)
        {
            var l = i < local.Length ? local[i] : 0;
            var r = i < remote.Length ? remote[i] : 0;
            if (r != l) return r > l;
        }
        return false;
    }

    /// <summary>
    /// Downloads the installer asset, verifies it against the release's
    /// SHA256SUMS.txt, and returns the local path. Throws when verification is
    /// impossible or fails.
    /// </summary>
    public async Task<string> DownloadVerifiedInstallerAsync(ReleaseInfo release, IProgress<double>? progress, CancellationToken ct)
    {
        var installer = release.Assets.FirstOrDefault(a =>
            a.Name.StartsWith("RouteFit-Setup", StringComparison.OrdinalIgnoreCase) && a.Name.EndsWith(".exe"));
        if (installer is null) throw new InvalidOperationException("release has no RouteFit-Setup installer asset");

        var sumsAsset = release.Assets.FirstOrDefault(a => a.Name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase));
        if (sumsAsset is null)
            throw new InvalidOperationException("release publishes no SHA256SUMS.txt; refusing to install unverified binaries");

        var dir = Path.Combine(Path.GetTempPath(), "RouteFitUpdate");
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, installer.Name);

        await using (var src = await Http.GetStreamAsync(installer.BrowserDownloadUrl, ct))
        await using (var dst = File.Create(target))
        {
            var buffer = new byte[81920];
            long read = 0; int n;
            while ((n = await src.ReadAsync(buffer, ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n), ct);
                read += n;
                if (installer.Size > 0) progress?.Report((double)read / installer.Size);
            }
        }

        var sumsText = await Http.GetStringAsync(sumsAsset.BrowserDownloadUrl, ct);
        var expected = ParseChecksum(sumsText, installer.Name);
        if (expected is null)
            throw new InvalidOperationException("SHA256SUMS.txt does not list the installer");

        var actual = await ComputeSha256Async(target);
        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(target);
            throw new InvalidOperationException($"checksum mismatch: expected {expected}, got {actual}");
        }
        return target;
    }

    public static string? ParseChecksum(string sumsText, string fileName)
    {
        foreach (var line in sumsText.Split('\n'))
        {
            var t = line.Trim();
            if (t.Length == 0) continue;
            var parts = t.Split(new[] { ' ', '\t', '*' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[^1].Equals(fileName, StringComparison.OrdinalIgnoreCase) && parts[0].Length == 64)
                return parts[0];
        }
        return null;
    }

    public static async Task<string> ComputeSha256Async(string path)
    {
        await using var fs = File.OpenRead(path);
        using var sha = System.Security.Cryptography.SHA256.Create();
        var hash = await sha.ComputeHashAsync(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>Launches a verified installer and exits the app so it can replace files.</summary>
    public static void LaunchInstaller(string installerPath)
    {
        Process.Start(new ProcessStartInfo(installerPath) { UseShellExecute = true });
    }

    private sealed class ApiRelease
    {
        [JsonPropertyName("tag_name")] public string? TagName { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("body")] public string? Body { get; set; }
        [JsonPropertyName("published_at")] public DateTimeOffset PublishedAt { get; set; }
        [JsonPropertyName("html_url")] public string? HtmlUrl { get; set; }
        [JsonPropertyName("assets")] public List<ApiAsset>? Assets { get; set; }
    }
    private sealed class ApiAsset
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("browser_download_url")] public string BrowserDownloadUrl { get; set; } = "";
        [JsonPropertyName("size")] public long Size { get; set; }
    }
}
