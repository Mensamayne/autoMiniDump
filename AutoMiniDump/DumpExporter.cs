using System.Text;

namespace AutoMiniDump;

/// <summary>
/// Copies the dump under Documents so other tools can read it without elevated access to C:\Windows.
/// </summary>
internal static class DumpExporter
{
    private const long MaxCopyFullDumpBytes = 256L * 1024 * 1024;

    /// <summary>Documents\BSODReports\LastCrash — overwritten on each successful export.</summary>
    public static string LastCrashDirectory =>
        Path.Combine(ReportPaths.ReportsDirectory, "LastCrash");

    /// <summary>Returns path of the copied file, or null if skipped / error.</summary>
    public static string? TryMirrorForAnalysis(DumpCandidate dump, TextWriter log)
    {
        if (dump.Kind == DumpKind.FullMemory && dump.SizeBytes > MaxCopyFullDumpBytes)
        {
            log.WriteLine(
                $"Skipped copying dump to {LastCrashDirectory}: full MEMORY.DMP exceeds {MaxCopyFullDumpBytes / (1024 * 1024)} MB.");
            return null;
        }

        try
        {
            Directory.CreateDirectory(LastCrashDirectory);
            var fileName = Path.GetFileName(dump.Path);
            if (string.IsNullOrEmpty(fileName))
                return null;

            var destDump = Path.Combine(LastCrashDirectory, fileName);
            if (string.Equals(Path.GetFullPath(dump.Path), Path.GetFullPath(destDump), StringComparison.OrdinalIgnoreCase))
            {
                log.WriteLine($"Dump is already under {LastCrashDirectory} — skipping copy.");
                return destDump;
            }

            File.Copy(dump.Path, destDump, overwrite: true);

            var metaPath = Path.Combine(LastCrashDirectory, "source.txt");
            var meta = new StringBuilder();
            meta.AppendLine("Original dump path (compare with the report header):");
            meta.AppendLine(dump.Path);
            meta.AppendLine("Size bytes: " + dump.SizeBytes);
            meta.AppendLine("Last write UTC: " + dump.LastWriteUtc.ToString("O"));
            meta.AppendLine("Copied UTC: " + DateTime.UtcNow.ToString("O"));
            meta.AppendLine();
            meta.AppendLine("This copy is for analysis from a standard user session (e.g. IDE, cdb without admin).");
            File.WriteAllText(metaPath, meta.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            log.WriteLine($"Dump copy (no admin path required): {destDump}");
            return destDump;
        }
        catch (Exception ex)
        {
            log.WriteLine("Could not copy dump to Documents\\BSODReports\\LastCrash: " + ex.Message);
            return null;
        }
    }
}
