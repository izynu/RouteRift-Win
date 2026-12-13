using System.Text;
using System.Text.Json;
using RouteFit.Core;

namespace RouteFit.Cli;

/// <summary>
/// RouteFit command-line client. Talks to the privileged service over its
/// named pipe; never touches the tunnel or configuration directly.
/// </summary>
internal static class Program
{
    private const int ExitSuccess = 0;
    private const int ExitError = 1;
    private const int ExitUsage = 2;
    private const int ExitUnreachable = 3;

    private static readonly JsonSerializerOptions JsonOut = new(IpcResponse.Wire)
    {
        WriteIndented = false,
    };

    /// <summary>Keys given priority when laying out a table, in this order.</summary>
    private static readonly string[] PreferredColumns =
    {
        "displayName", "name", "title", "country", "city", "host", "port",
        "protocol", "status", "ok", "detail", "message", "id", "isFavorite",
    };

    public static async Task<int> Main(string[] args)
    {
        string? command = null;
        var json = false;

        foreach (var arg in args)
        {
            switch (arg)
            {
                case "--json" or "-j":
                    json = true;
                    continue;
                case "--help" or "-h":
                    ShowHelp(Console.Out);
                    return ExitSuccess;
                case "--version":
                    Console.Out.WriteLine($"RouteFit {VersionText()}");
                    return ExitSuccess;
                default:
                    if (arg.StartsWith('-'))
                    {
                        Console.Error.WriteLine($"routefit: unknown option '{arg}'.");
                        ShowUsage(Console.Error);
                        return ExitUsage;
                    }
                    if (command is not null)
                    {
                        Console.Error.WriteLine($"routefit: unexpected argument '{arg}'.");
                        ShowUsage(Console.Error);
                        return ExitUsage;
                    }
                    command = arg;
                    continue;
            }
        }

        if (command is null)
        {
            Console.Error.WriteLine("routefit: no command specified.");
            ShowUsage(Console.Error);
            return ExitUsage;
        }

        command = command.ToLowerInvariant();

        if (command is "help")
        {
            ShowHelp(Console.Out);
            return ExitSuccess;
        }

        if (command is "version")
        {
            Console.Out.WriteLine($"RouteFit {VersionText()}");
            return ExitSuccess;
        }

        var ipcCommand = command switch
        {
            "status" => IpcCommands.Status,
            "connect" => IpcCommands.Connect,
            "disconnect" => IpcCommands.Disconnect,
            "locations" => IpcCommands.Locations,
            "diagnostics" or "health" => IpcCommands.Diagnostics,
            _ => null,
        };

        if (ipcCommand is null)
        {
            Console.Error.WriteLine($"routefit: unknown command '{command}'.");
            ShowUsage(Console.Error);
            return ExitUsage;
        }

        var client = new IpcClient();
        var result = await client.SendAsync(new IpcRequest(ipcCommand)).ConfigureAwait(false);

        switch (result.Outcome)
        {
            case IpcOutcome.ServiceUnreachable:
                return Fail(ExitUnreachable, result.Error ?? "the RouteFit service is unreachable.", json);

            case IpcOutcome.ProtocolError:
                return Fail(ExitError, result.Error ?? "the RouteFit service returned an invalid response.", json);

            case IpcOutcome.Completed when result.Response is { } response:
                if (json)
                {
                    Console.Out.WriteLine(JsonSerializer.Serialize(response, JsonOut));
                }
                else if (!response.Ok)
                {
                    Console.Error.WriteLine($"routefit: {response.Message}");
                }
                else
                {
                    RenderHuman(response);
                }
                return response.Ok ? ExitSuccess : ExitError;

            default:
                return Fail(ExitError, "the RouteFit service returned no response.", json);
        }
    }

    private static int Fail(int code, string message, bool json)
    {
        if (json)
        {
            Console.Out.WriteLine(JsonSerializer.Serialize(
                new { ok = false, error = message, exitCode = code }, JsonOut));
        }
        else
        {
            Console.Error.WriteLine($"routefit: {message}");
        }
        return code;
    }

    private static string VersionText()
    {
        var version = typeof(Program).Assembly.GetName().Version;
        return version is null
            ? "1.0.0"
            : $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";
    }

    private static void ShowUsage(TextWriter writer) =>
        writer.WriteLine("usage: routefit <command> [--json]   (try 'routefit --help')");

    private static void ShowHelp(TextWriter writer)
    {
        writer.WriteLine("RouteFit command-line client");
        writer.WriteLine();
        writer.WriteLine("Usage:");
        writer.WriteLine("  routefit <command> [--json]");
        writer.WriteLine();
        writer.WriteLine("Commands:");
        writer.WriteLine("  status        Show connection state and exit IP");
        writer.WriteLine("  connect       Bring up the VPN tunnel");
        writer.WriteLine("  disconnect    Tear down the VPN tunnel");
        writer.WriteLine("  locations     List available server locations");
        writer.WriteLine("  diagnostics   Run service diagnostics");
        writer.WriteLine("  health        Alias for diagnostics");
        writer.WriteLine("  version       Print the CLI version");
        writer.WriteLine("  help          Show this help");
        writer.WriteLine();
        writer.WriteLine("Options:");
        writer.WriteLine("  --json        Emit a single-line JSON response");
        writer.WriteLine("  -h, --help    Show this help");
        writer.WriteLine();
        writer.WriteLine("Exit codes:");
        writer.WriteLine("  0  success");
        writer.WriteLine("  1  error (service reported failure, or a protocol error)");
        writer.WriteLine("  2  usage error");
        writer.WriteLine("  3  service unreachable");
    }

    // ---- human-readable rendering -------------------------------------------

    private static void RenderHuman(IpcResponse response)
    {
        var writer = Console.Out;
        const int labelWidth = 8;

        if (!string.IsNullOrEmpty(response.State))
            writer.WriteLine($"{"State".PadRight(labelWidth)} : {response.State}");
        if (!string.IsNullOrEmpty(response.ExitIp))
            writer.WriteLine($"{"Exit IP".PadRight(labelWidth)} : {response.ExitIp}");
        if (!string.IsNullOrEmpty(response.Message))
            writer.WriteLine($"{"Message".PadRight(labelWidth)} : {response.Message}");

        if (response.Data is { } data &&
            data.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
        {
            RenderData(data, writer, 0);
        }
    }

    private static void RenderData(JsonElement data, TextWriter writer, int indent)
    {
        switch (data.ValueKind)
        {
            case JsonValueKind.Object:
                RenderEntries(data, writer, indent);
                break;
            case JsonValueKind.Array when IsArrayOfObjects(data):
                RenderTable(data, writer, indent);
                break;
            case JsonValueKind.Array:
                foreach (var item in data.EnumerateArray())
                    writer.WriteLine(new string(' ', indent) + ScalarText(item));
                break;
            default:
                writer.WriteLine(new string(' ', indent) + ScalarText(data));
                break;
        }
    }

    private static void RenderEntries(JsonElement obj, TextWriter writer, int indent)
    {
        var pad = new string(' ', indent);
        var properties = obj.EnumerateObject().ToList();
        var simple = properties
            .Where(p => p.Value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
            .ToList();
        var width = simple.Count == 0 ? 0 : simple.Max(p => LabelFor(p.Name).Length);

        foreach (var property in properties)
        {
            var label = LabelFor(property.Name);
            switch (property.Value.ValueKind)
            {
                case JsonValueKind.Object:
                    writer.WriteLine($"{pad}{label}");
                    RenderEntries(property.Value, writer, indent + 2);
                    break;
                case JsonValueKind.Array when property.Value.GetArrayLength() == 0:
                    writer.WriteLine($"{pad}{label.PadRight(width)}  : (none)");
                    break;
                case JsonValueKind.Array when IsArrayOfObjects(property.Value):
                    writer.WriteLine($"{pad}{label}");
                    RenderTable(property.Value, writer, indent + 2);
                    break;
                case JsonValueKind.Array:
                    writer.WriteLine($"{pad}{label.PadRight(width)}  : " +
                        string.Join(", ", property.Value.EnumerateArray().Select(ScalarText)));
                    break;
                default:
                    writer.WriteLine($"{pad}{label.PadRight(width)}  : {ScalarText(property.Value)}");
                    break;
            }
        }
    }

    private static void RenderTable(JsonElement array, TextWriter writer, int indent)
    {
        var pad = new string(' ', indent);
        var rows = array.EnumerateArray().ToList();
        if (rows.Count == 0)
        {
            writer.WriteLine(pad + "(none)");
            return;
        }

        var columns = new List<string>();
        foreach (var row in rows)
        {
            if (row.ValueKind != JsonValueKind.Object) continue;
            foreach (var property in row.EnumerateObject())
                if (!columns.Contains(property.Name))
                    columns.Add(property.Name);
        }

        if (columns.Count == 0)
        {
            foreach (var row in rows)
                writer.WriteLine(pad + ScalarText(row));
            return;
        }

        columns = OrderColumns(columns);

        var cells = rows
            .Select(row => columns
                .Select(column => row.ValueKind == JsonValueKind.Object &&
                                  row.TryGetProperty(column, out var value)
                    ? ScalarText(value)
                    : string.Empty)
                .ToArray())
            .ToList();

        var widths = new int[columns.Count];
        for (var i = 0; i < columns.Count; i++)
        {
            var headerWidth = LabelFor(columns[i]).Length;
            widths[i] = Math.Max(headerWidth, cells.Max(c => c[i].Length));
        }

        writer.WriteLine(pad + string.Join("  ",
            columns.Select((column, i) => LabelFor(column).PadRight(widths[i]))));
        writer.WriteLine(pad + string.Join("  ",
            widths.Select(w => new string('-', w))));
        foreach (var row in cells)
            writer.WriteLine(pad + string.Join("  ",
                row.Select((cell, i) => cell.PadRight(widths[i]))).TrimEnd());
    }

    private static List<string> OrderColumns(List<string> columns)
    {
        var ordered = new List<string>(columns.Count);
        foreach (var preferred in PreferredColumns)
        {
            var match = columns.FirstOrDefault(c =>
                string.Equals(c, preferred, StringComparison.OrdinalIgnoreCase));
            if (match is not null && !ordered.Contains(match))
                ordered.Add(match);
        }
        foreach (var column in columns)
            if (!ordered.Contains(column))
                ordered.Add(column);
        return ordered;
    }

    private static bool IsArrayOfObjects(JsonElement array)
    {
        if (array.ValueKind != JsonValueKind.Array) return false;
        var any = false;
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) return false;
            any = true;
        }
        return any;
    }

    private static string ScalarText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null or JsonValueKind.Undefined => "-",
        _ => value.GetRawText(),
    };

    /// <summary>Turns a camelCase property name into a display label ("displayName" → "Display Name").</summary>
    private static string LabelFor(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;

        var spaced = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var current = name[i];
            if (i > 0 && char.IsUpper(current) && !char.IsUpper(name[i - 1]))
                spaced.Append(' ');
            spaced.Append(current);
        }

        var words = spaced.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++)
            words[i] = TitleWord(words[i]);
        return string.Join(' ', words);
    }

    private static string TitleWord(string word)
    {
        if (word.Length == 0) return word;
        var upper = word.ToUpperInvariant();
        return upper switch
        {
            "IP" or "ID" or "DNS" or "MTU" or "URL" or "URI" or "UTC" or "VPN"
                or "OK" or "API" or "TCP" or "UDP" or "TLS" or "CPU" or "RAM" or "OS"
                => upper,
            _ => char.ToUpperInvariant(word[0]) + word[1..],
        };
    }
}
