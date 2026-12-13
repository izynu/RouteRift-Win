using System.Text.Json;
using System.Text.Json.Serialization;

namespace RouteFit.Core;

/// <summary>Well-known filesystem locations RouteFit owns.</summary>
public static class RouteFitPaths
{
    public const string ProductName = "RouteFit";
    public const string ServiceName = "RouteFitService";

    public static string ProgramDataRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), ProductName);
    public static string SettingsFile => Path.Combine(ProgramDataRoot, "settings.json");
    public static string ProfilesFile => Path.Combine(ProgramDataRoot, "profiles.json");
    public static string LogDir => Path.Combine(ProgramDataRoot, "logs");
    public static string StateDir => Path.Combine(ProgramDataRoot, "state");
    public static string InstallRoot => AppContext.BaseDirectory;
}

/// <summary>Raised when a settings/profile file exists but is not valid.</summary>
public sealed class SettingsException : Exception
{
    public SettingsException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// Loads and saves JSON documents with strict, explicit options. Unknown fields
/// are ignored (forward compatible), but malformed JSON is surfaced, never
/// silently replaced, so a corrupt file cannot quietly wipe a user's config.
/// </summary>
public static class JsonStore
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static T? Load<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        try
        {
            var text = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(text, Options);
        }
        catch (JsonException ex)
        {
            throw new SettingsException($"invalid JSON in {path}: {ex.Message}", ex);
        }
    }

    /// <summary>Writes atomically via a temp file + replace, so a crash cannot truncate settings.</summary>
    public static void Save<T>(string path, T value)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        if (File.Exists(path)) File.Replace(tmp, path, null);
        else File.Move(tmp, path);
    }
}

/// <summary>Settings accessor with safe defaults and validation.</summary>
public sealed class SettingsStore
{
    private readonly string _path;

    public SettingsStore(string? path = null) => _path = path ?? RouteFitPaths.SettingsFile;

    public AppSettings Load()
    {
        var s = JsonStore.Load<AppSettings>(_path) ?? AppSettings.Default;
        return Validate(s);
    }

    public void Save(AppSettings settings) => JsonStore.Save(_path, Validate(settings));

    /// <summary>Normalises and rejects values the rest of the app cannot honour.</summary>
    public static AppSettings Validate(AppSettings s)
    {
        var theme = s.Theme is "light" or "dark" ? s.Theme : "dark";
        var security = s.SecurityOrDefault with
        {
            TrustedNetworks = Sanitize(s.SecurityOrDefault.TrustedNetworks),
        };
        return s with
        {
            Theme = theme,
            Security = security,
            SplitTunnelInclude = Sanitize(s.SplitTunnelInclude),
            SplitTunnelExclude = Sanitize(s.SplitTunnelExclude),
        };
    }

    private static string[]? Sanitize(string[]? values)
    {
        if (values is null) return null;
        var cleaned = values
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return cleaned.Length == 0 ? null : cleaned;
    }
}
