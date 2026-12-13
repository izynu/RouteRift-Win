using RouteFit.Core;

namespace RouteFit.Diagnostics;

public static class CheckStatus
{
    public const string Pass = "PASS";
    public const string Warn = "WARN";
    public const string Fail = "FAIL";
    public const string Skip = "SKIP";
}

public sealed record DiagnosticCheck(string Name, string Status, string Message, double LatencyMs = 0)
{
    public bool Ok => Status is CheckStatus.Pass or CheckStatus.Skip;
}

public sealed record DiagnosticReport(IReadOnlyList<DiagnosticCheck> Checks, DateTimeOffset GeneratedUtc)
{
    public bool Healthy => Checks.All(c => c.Status != CheckStatus.Fail);
    public int Passed => Checks.Count(c => c.Status == CheckStatus.Pass);
    public int Failed => Checks.Count(c => c.Status == CheckStatus.Fail);
    public int Skipped => Checks.Count(c => c.Status == CheckStatus.Skip);
}
