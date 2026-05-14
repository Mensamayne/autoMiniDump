using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AutoMiniDump;

internal sealed record AnalyzeSummaryFields(
    string? BugCheckCode,
    string? BugCheckStr,
    string? ProbablyCausedBy,
    string? FollowUp);

/// <summary>Parses key !analyze fields from a cdb logo log or from a saved report .txt.</summary>
internal static class AnalyzeSummaryParser
{
    private static readonly Regex ProbablyCaused =
        new(@"^\s*Probably caused by\s*:\s*(.+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex BugCheckStr =
        new(@"^\s*BUGCHECK_STR\s*:\s*(.+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex BugCheckCode =
        new(@"^\s*BUGCHECK_CODE\s*:\s*(.+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex FollowUp =
        new(@"^\s*Followup\s*:\s*(.+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex LaymanBugCheckCode =
        new(@"^\s*Bugcheck code:\s*(.+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex LaymanBugCheckStr =
        new(@"^\s*Bugcheck string \(BUGCHECK_STR\):\s*(.+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex LaymanProbablyCaused =
        new(@"^\s*Probably caused by \(module\):\s*(.+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex LaymanFollowUp =
        new(@"^\s*Follow-up \(debugger hint\):\s*(.+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    /// <summary>Bugcheck code / string / probably caused / follow-up from raw !analyze log text.</summary>
    public static AnalyzeSummaryFields ParseFromAnalyzeLog(string analyzeBody)
    {
        if (string.IsNullOrWhiteSpace(analyzeBody))
            return new AnalyzeSummaryFields(null, null, null, null);

        return new AnalyzeSummaryFields(
            FirstGroup(BugCheckCode.Match(analyzeBody)) ?? FirstGroup(LaymanBugCheckCode.Match(analyzeBody)),
            FirstGroup(BugCheckStr.Match(analyzeBody)) ?? FirstGroup(LaymanBugCheckStr.Match(analyzeBody)),
            FirstGroup(ProbablyCaused.Match(analyzeBody)) ?? FirstGroup(LaymanProbablyCaused.Match(analyzeBody)),
            FirstGroup(FollowUp.Match(analyzeBody)) ?? FirstGroup(LaymanFollowUp.Match(analyzeBody)));
    }

    /// <summary>Reads a prior report and extracts the short-summary fields when present.</summary>
    public static AnalyzeSummaryFields ParseFromSavedReport(string reportPath)
    {
        try
        {
            if (!File.Exists(reportPath))
                return new AnalyzeSummaryFields(null, null, null, null);

            var text = File.ReadAllText(reportPath, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            return ParseFromSavedReportText(text);
        }
        catch
        {
            return new AnalyzeSummaryFields(null, null, null, null);
        }
    }

    internal static AnalyzeSummaryFields ParseFromSavedReportText(string fullReportText)
    {
        const string marker = "=== Short summary (what happened) ===";
        var idx = fullReportText.IndexOf(marker, StringComparison.Ordinal);
        if (idx < 0)
        {
            // Fall back: fields may still exist inside embedded !analyze block
            return ParseFromAnalyzeLog(fullReportText);
        }

        var start = idx + marker.Length;
        var rest = fullReportText.AsSpan(start);
        var endRel = rest.IndexOf("\n===");
        var block = endRel >= 0 ? rest[..endRel].ToString() : rest.ToString();
        return ParseFromAnalyzeLog(block);
    }

    private static string? FirstGroup(Match m)
    {
        if (!m.Success)
            return null;
        var v = m.Groups[1].Value.Trim();
        return string.IsNullOrEmpty(v) ? null : v;
    }

    /// <summary>Module base name for lmvm (strip path and extension).</summary>
    public static string? TryGetLmvmModuleName(string? probablyCausedBy)
    {
        if (string.IsNullOrWhiteSpace(probablyCausedBy))
            return null;

        var s = probablyCausedBy.Trim();
        if (s.Equals("(ntdll.dll)", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("(unknown)", StringComparison.OrdinalIgnoreCase))
            return null;

        // Often: "driver.sys ( DRIVER+0x123 )" or "ntfs.sys"
        var paren = s.IndexOf('(');
        if (paren > 0)
            s = s[..paren].Trim();

        s = Path.GetFileName(s.Trim());
        if (string.IsNullOrWhiteSpace(s))
            return null;

        // lmvm expects module name without extension sometimes; try both by passing base name
        var ext = Path.GetExtension(s);
        if (ext.Length > 0)
            s = Path.GetFileNameWithoutExtension(s);

        if (string.IsNullOrWhiteSpace(s) || s.Contains(' ', StringComparison.Ordinal))
            return null;

        return s;
    }
}
