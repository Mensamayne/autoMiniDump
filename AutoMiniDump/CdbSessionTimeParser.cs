using System.Globalization;
using System.Text.RegularExpressions;

namespace AutoMiniDump;

/// <summary>Best-effort parse of "Debug session time" from a cdb -logo file (often local time).</summary>
internal static class CdbSessionTimeParser
{
    private static readonly Regex DebugSessionTime =
        new(@"^\s*Debug session time:\s*(.+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    /// <returns>UTC if parsed as local; otherwise null.</returns>
    public static DateTime? TryParseAsUtc(string cdbLog)
    {
        if (string.IsNullOrWhiteSpace(cdbLog))
            return null;

        var m = DebugSessionTime.Match(cdbLog);
        if (!m.Success)
            return null;

        var raw = m.Groups[1].Value.Trim();
        if (string.IsNullOrEmpty(raw))
            return null;

        // Typical: "Fri Jun 07 15:23:45.000 2024 (UTC + 2:00)" or without offset
        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dt))
            return DateTime.SpecifyKind(dt, DateTimeKind.Local).ToUniversalTime();

        if (DateTime.TryParse(raw, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out dt))
            return DateTime.SpecifyKind(dt, DateTimeKind.Local).ToUniversalTime();

        return null;
    }
}
