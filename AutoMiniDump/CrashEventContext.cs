using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Text;

namespace AutoMiniDump;

/// <summary>Recent System/Application events around an anchor time (UTC).</summary>
internal static class CrashEventContext
{
    private const int MaxEventsTotal = 50;

    /// <summary>Levels: Critical=1, Error=2 (optionally Warning=3).</summary>
    public static string TryBuildSection(DateTime anchorUtc, int windowMinutes, int maxEvents = MaxEventsTotal)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== Event log context (System + Application) ===");
        sb.AppendLine(
            "Note: messages may be localized to the host Windows language. Times are shown in UTC. " +
            "This is a best-effort slice around the crash anchor; some related events may be missing.");
        sb.AppendLine();
        sb.AppendLine($"Anchor (UTC): {anchorUtc:O}");
        sb.AppendLine($"Window: ±{windowMinutes} minutes");
        sb.AppendLine();

        var start = anchorUtc.AddMinutes(-windowMinutes);
        var end = anchorUtc.AddMinutes(windowMinutes);
        var collected = new List<EventRow>();

        TryCollectPath("System", start, end, collected);
        TryCollectPath("Application", start, end, collected);

        var rows = collected
            .Where(r => r.Level is 1 or 2)
            .OrderByDescending(r => r.TimeUtc)
            .Take(maxEvents)
            .ToList();

        if (rows.Count == 0)
        {
            sb.AppendLine("(No Error/Critical events in this window, or the log could not be read.)");
            return sb.ToString().TrimEnd() + Environment.NewLine;
        }

        foreach (var r in rows)
        {
            var msg = Truncate(r.Message, 400);
            sb.AppendLine($"[{r.TimeUtc:O}] {r.LogName} L{r.Level} Id={r.Id} {r.Provider}");
            if (!string.IsNullOrWhiteSpace(msg))
                sb.AppendLine("  " + msg.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' '));
            sb.AppendLine();
        }

        return sb.ToString().TrimEnd() + Environment.NewLine;
    }

    private const int MaxReadPerLog = 400;

    private static void TryCollectPath(string logName, DateTime startUtc, DateTime endUtc, List<EventRow> sink)
    {
        try
        {
            var startIso = startUtc.ToString("o", CultureInfo.InvariantCulture);
            var endIso = endUtc.ToString("o", CultureInfo.InvariantCulture);
            var xpath =
                $"*[System[(Level=1 or Level=2) and TimeCreated[@SystemTime>='{startIso}' and @SystemTime<='{endIso}']]]";
            var q = new EventLogQuery(logName, PathType.LogName, xpath) { ReverseDirection = true };

            using var reader = new EventLogReader(q);
            for (var n = 0; n < MaxReadPerLog; n++)
            {
                var rec = reader.ReadEvent();
                if (rec is null)
                    break;

                using (rec)
                {
                    var level = rec.Level ?? 0;
                    if (level is not (1 or 2))
                        continue;

                    string message;
                    try
                    {
                        message = rec.FormatDescription() ?? string.Empty;
                    }
                    catch
                    {
                        message = string.Empty;
                    }

                    sink.Add(new EventRow(
                        logName,
                        rec.TimeCreated?.ToUniversalTime() ?? DateTime.MinValue,
                        level,
                        (int)(rec.Id & 0xffff),
                        rec.ProviderName ?? string.Empty,
                        message));
                }
            }
        }
        catch
        {
            // ignore — section header already explains best-effort
        }
    }

    private static string Truncate(string s, int max)
    {
        if (string.IsNullOrEmpty(s))
            return s;
        s = s.Trim();
        return s.Length <= max ? s : s[..max] + "…";
    }

    private sealed record EventRow(string LogName, DateTime TimeUtc, byte? Level, int Id, string Provider, string Message);
}
