namespace AutoMiniDump;

internal static class DumpLocator
{
    private static string SystemRoot => Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";

    /// <summary>
    /// Prefer newest minidump in %SystemRoot%\Minidump, else MEMORY.DMP (with size limit).
    /// </summary>
    public static LocateResult FindLatest(double maxFullDumpGb, bool forceLargeFull, string? explicitDumpPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitDumpPath))
            return ResolveExplicit(explicitDumpPath.Trim(), maxFullDumpGb, forceLargeFull);

        var mini = FindNewestMinidump();
        if (mini is not null)
            return new LocateResult(mini, LocateFailureReason.None);

        return TryMemoryDump(maxFullDumpGb, forceLargeFull);
    }

    private static LocateResult ResolveExplicit(string path, double maxFullDumpGb, bool forceLargeFull)
    {
        try
        {
            path = Path.GetFullPath(path);
        }
        catch
        {
            Console.Error.WriteLine($"Invalid dump path: {path}");
            return new LocateResult(null, LocateFailureReason.InvalidExplicitPath);
        }

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"File does not exist: {path}");
            return new LocateResult(null, LocateFailureReason.InvalidExplicitPath);
        }

        var info = new FileInfo(path);
        var kind = ClassifyDumpPath(path);
        if (kind == DumpKind.FullMemory && !forceLargeFull && IsOverSizeLimit(info.Length, maxFullDumpGb))
        {
            Console.Error.WriteLine(
                $"This looks like a full memory dump and exceeds the {maxFullDumpGb} GB limit. Use --force or increase --max-full-gb.");
            return new LocateResult(null, LocateFailureReason.FullDumpTooLarge);
        }

        return new LocateResult(new DumpCandidate(path, kind, info.Length, info.LastWriteTimeUtc), LocateFailureReason.None);
    }

    private static DumpCandidate? FindNewestMinidump()
    {
        var dir = Path.Combine(SystemRoot, "Minidump");
        if (!Directory.Exists(dir))
            return null;

        FileInfo? newest = null;
        foreach (var file in Directory.EnumerateFiles(dir, "*.dmp", SearchOption.TopDirectoryOnly))
        {
            FileInfo fi;
            try
            {
                fi = new FileInfo(file);
            }
            catch
            {
                continue;
            }

            if (newest is null || fi.LastWriteTimeUtc > newest.LastWriteTimeUtc)
                newest = fi;
        }

        return newest is null
            ? null
            : new DumpCandidate(newest.FullName, DumpKind.Mini, newest.Length, newest.LastWriteTimeUtc);
    }

    private static LocateResult TryMemoryDump(double maxFullDumpGb, bool forceLargeFull)
    {
        var path = Path.Combine(SystemRoot, "MEMORY.DMP");
        if (!File.Exists(path))
            return new LocateResult(null, LocateFailureReason.NoDumpFound);

        FileInfo info;
        try
        {
            info = new FileInfo(path);
        }
        catch
        {
            return new LocateResult(null, LocateFailureReason.NoDumpFound);
        }

        if (!forceLargeFull && IsOverSizeLimit(info.Length, maxFullDumpGb))
        {
            Console.Error.WriteLine(
                $"Found {path}, but size ({FormatGb(info.Length)}) exceeds the {maxFullDumpGb} GB limit. " +
                "Full dump analysis was skipped. Use --force or --max-full-gb, or configure the system for minidumps.");
            return new LocateResult(null, LocateFailureReason.FullDumpTooLarge);
        }

        return new LocateResult(
            new DumpCandidate(path, DumpKind.FullMemory, info.Length, info.LastWriteTimeUtc),
            LocateFailureReason.None);
    }

    private static DumpKind ClassifyDumpPath(string fullPath)
    {
        var name = Path.GetFileName(fullPath);
        if (name.Equals("MEMORY.DMP", StringComparison.OrdinalIgnoreCase))
            return DumpKind.FullMemory;

        return DumpKind.Mini;
    }

    private static bool IsOverSizeLimit(long bytes, double maxGb)
    {
        if (maxGb <= 0)
            return false;
        var limitBytes = (long)(maxGb * 1024L * 1024L * 1024L);
        return bytes > limitBytes;
    }

    private static string FormatGb(long bytes)
    {
        var gb = bytes / (1024.0 * 1024.0 * 1024.0);
        return $"{gb:F2} GB";
    }
}
