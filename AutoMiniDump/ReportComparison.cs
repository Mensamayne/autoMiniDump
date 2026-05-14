namespace AutoMiniDump;

internal static class ReportComparison
{
    /// <summary>Compares current parsed fields with a specific prior report path (newest file before this run).</summary>
    public static string? TryBuildSection(string? previousReportPath, AnalyzeSummaryFields current)
    {
        if (previousReportPath is null)
            return null;

        var prev = AnalyzeSummaryParser.ParseFromSavedReport(previousReportPath);
        if (IsEmpty(prev) && IsEmpty(current))
            return null;

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("=== Comparison vs previous report ===");
        sb.AppendLine($"Previous file: {previousReportPath}");
        sb.AppendLine();
        sb.AppendLine(CompareLine("Bugcheck code", current.BugCheckCode, prev.BugCheckCode));
        sb.AppendLine(CompareLine("Bugcheck string", current.BugCheckStr, prev.BugCheckStr));
        sb.AppendLine(CompareLine("Probably caused by", current.ProbablyCausedBy, prev.ProbablyCausedBy));
        sb.AppendLine(CompareLine("Follow-up", current.FollowUp, prev.FollowUp));
        sb.AppendLine();
        return sb.ToString().TrimEnd() + Environment.NewLine;
    }

    /// <summary>Newest BSOD_*.txt under folder, optionally excluding a path (e.g. the report just written).</summary>
    public static string? FindLatestPriorReport(string reportsDirectory, string? excludePath = null)
    {
        try
        {
            if (!Directory.Exists(reportsDirectory))
                return null;

            return Directory.EnumerateFiles(reportsDirectory, "BSOD_*.txt", SearchOption.TopDirectoryOnly)
                .Select(f => new FileInfo(f))
                .Where(f => excludePath is null || !f.FullName.Equals(excludePath, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault()
                ?.FullName;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsEmpty(AnalyzeSummaryFields f) =>
        f.BugCheckCode is null && f.BugCheckStr is null && f.ProbablyCausedBy is null && f.FollowUp is null;

    private static string CompareLine(string label, string? cur, string? prev)
    {
        var c = string.IsNullOrWhiteSpace(cur) ? "(missing)" : cur.Trim();
        var p = string.IsNullOrWhiteSpace(prev) ? "(missing)" : prev.Trim();
        var same = string.Equals(c, p, StringComparison.OrdinalIgnoreCase);
        return $"{label}: {(same ? "unchanged — " : "changed — ")}now={c} | prev={p}";
    }
}
