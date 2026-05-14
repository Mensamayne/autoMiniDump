namespace AutoMiniDump;

internal static class ReportPaths
{
    /// <summary>Reports folder: Documents\BSODReports (easy to find and copy).</summary>
    public static string ReportsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "BSODReports");

    public static string BuildReportFileName(DumpCandidate dump, DateTime runUtc)
    {
        var stamp = runUtc.ToString("yyyy-MM-dd_HHmmss");
        var tag = dump.Kind == DumpKind.FullMemory ? "Full" : "Mini";
        var baseName = Path.GetFileNameWithoutExtension(dump.Path);
        var safeBase = SanitizeFileName(baseName);
        return $"BSOD_{stamp}_{tag}_{safeBase}.txt";
    }

    private static string SanitizeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "dump" : name;
    }
}
