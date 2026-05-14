using System.Text;

namespace AutoMiniDump;

/// <summary>
/// Extracts a few lines from !analyze output that are readable without WinDbg experience.
/// </summary>
internal static class LaymanSummary
{
    public static string? TryBuild(string analyzeBody) =>
        TryBuildFromFields(AnalyzeSummaryParser.ParseFromAnalyzeLog(analyzeBody));

    public static string? TryBuildFromFields(AnalyzeSummaryFields fields)
    {
        var sb = new StringBuilder();
        AppendIf(sb, "Bugcheck code", fields.BugCheckCode);
        AppendIf(sb, "Bugcheck string (BUGCHECK_STR)", fields.BugCheckStr);
        AppendIf(sb, "Probably caused by (module)", fields.ProbablyCausedBy);
        AppendIf(sb, "Follow-up (debugger hint)", fields.FollowUp);

        if (sb.Length == 0)
            return null;

        sb.AppendLine();
        sb.AppendLine("Note: this is an automatic WinDbg summary. Details and stacks are in the full log below.");
        return sb.ToString().TrimEnd();
    }

    private static void AppendIf(StringBuilder sb, string label, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;
        sb.AppendLine($"{label}: {value.Trim()}");
    }
}
