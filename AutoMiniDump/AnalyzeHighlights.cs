using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AutoMiniDump;

/// <summary>Heuristic extraction of non-Microsoft modules referenced in stack-like cdb output.</summary>
internal static class AnalyzeHighlights
{
    private static readonly Regex ModuleBang =
        new(@"\b([A-Za-z0-9_][A-Za-z0-9_.-]{0,63})!", RegexOptions.Compiled);

    private static readonly HashSet<string> MsPrefixes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "nt", "ntdll", "ntoskrnl", "hal", "win32k", "win32kbase", "win32kfull", "fltmgr", "msrpc",
            "cng", "ci", "wdf", "wdf01000", "storport", "classpnp", "partmgr", "volmgr", "volsnap",
            "tcpip", "netio", "ndis", "afd", "dxgkrnl", "watchdog", "clfs", "tm", "exfat", "fastfat",
            "ntfs", "refs", "bindflt", "wcifs", "luafv", "wof", "filecrypt", "fileinfo", "msfs",
        };

    /// <summary>Top distinct third-party-ish modules from stack-like regions.</summary>
    public static IReadOnlyList<string> CollectTopModules(string cdbLog, int max = 12)
    {
        if (string.IsNullOrWhiteSpace(cdbLog))
            return Array.Empty<string>();

        var inStackish = false;
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in cdbLog.Split('\n'))
        {
            var t = line.TrimEnd('\r');
            var upper = t.ToUpperInvariant();
            if (upper.Contains("STACK_TEXT", StringComparison.Ordinal) ||
                upper.Contains("STACK COMMAND", StringComparison.Ordinal) ||
                upper.Contains("STACK:", StringComparison.Ordinal))
            {
                inStackish = true;
                continue;
            }

            if (inStackish)
            {
                if (t.StartsWith("---", StringComparison.Ordinal) ||
                    (t.Length > 0 && t[0] == '=' && t.Contains("==", StringComparison.Ordinal)))
                {
                    inStackish = false;
                    continue;
                }

                foreach (Match m in ModuleBang.Matches(t))
                {
                    var mod = m.Groups[1].Value;
                    if (!IsInterestingModule(mod))
                        continue;
                    counts.TryGetValue(mod, out var c);
                    counts[mod] = c + 1;
                }
            }
        }

        return counts
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(kv => $"{kv.Key} (hits {kv.Value})")
            .Take(max)
            .ToList();
    }

    public static string? TryBuildSection(string cdbLog, int max = 12)
    {
        var list = CollectTopModules(cdbLog, max);
        if (list.Count == 0)
            return null;

        var sb = new StringBuilder();
        sb.AppendLine("=== Stack highlights (heuristic) ===");
        sb.AppendLine(
            "Note: extracted from stack-like lines in the cdb log (Module!symbol). Third-party drivers often stand out; " +
            "Microsoft modules are filtered with a small prefix list and may still appear if unmatched.");
        sb.AppendLine();
        foreach (var line in list)
            sb.AppendLine(line);

        return sb.ToString().TrimEnd() + Environment.NewLine;
    }

    private static bool IsInterestingModule(string mod)
    {
        if (mod.Length < 2)
            return false;

        foreach (var p in MsPrefixes)
        {
            if (mod.Equals(p, StringComparison.OrdinalIgnoreCase))
                return false;
            if (mod.StartsWith(p + ".", StringComparison.OrdinalIgnoreCase))
                return false;
        }

        // Heuristic: kernel drivers often end with .sys in stacks; user mode .dll — keep both
        return true;
    }
}
