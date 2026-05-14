using System.Reflection;
using System.Text;

namespace AutoMiniDump;

internal static class ReportComposer
{
    /// <returns>Short user-facing summary text if any fields were present.</returns>
    public static string? ComposeAndWrite(
        string finalReportPath,
        DumpCandidate dump,
        string analyzedDumpPath,
        string cdbPath,
        int cdbExit,
        string? cdbStderr,
        string analyzeBody,
        string? extraDeepBody,
        int extraDeepExit,
        string? extraDeepStderr,
        string? extraDeepModule,
        bool extraIncludedVm,
        CliOptions options,
        AnalyzeSummaryFields summaryFields,
        DateTime? sessionTimeUtc,
        string? eventSection,
        string? comparisonSection,
        string? highlightsSection)
    {
        var asm = Assembly.GetExecutingAssembly().GetName();
        var sb = new StringBuilder();
        sb.AppendLine("=== AutoMiniDump — report header ===");
        sb.AppendLine($"Tool version: {asm.Name} {asm.Version}");
        sb.AppendLine($"Run time (UTC): {DateTime.UtcNow:O}");
        sb.AppendLine($"Dump source: {dump.Path}");
        if (!string.Equals(analyzedDumpPath, dump.Path, StringComparison.OrdinalIgnoreCase))
            sb.AppendLine($"File used by cdb (copy): {analyzedDumpPath}");
        sb.AppendLine($"Kind: {dump.Kind}, size: {dump.SizeBytes} bytes, last write (UTC): {dump.LastWriteUtc:O}");
        sb.AppendLine($"cdb: {cdbPath}");
        sb.AppendLine($"cdb exit code: {cdbExit}");
        if (options.DeepAnalysis)
        {
            if (string.IsNullOrWhiteSpace(extraDeepModule))
                sb.AppendLine("cdb extra (lmvm/!vm): skipped (no module name parsed from \"Probably caused by\").");
            else
            {
                sb.AppendLine(
                    $"cdb extra (lmvm{(extraIncludedVm ? " + !vm 1" : "")}) exit code: {extraDeepExit}  module: {extraDeepModule}");
                if (!string.IsNullOrWhiteSpace(extraDeepStderr))
                {
                    sb.AppendLine("--- cdb extra stderr ---");
                    sb.AppendLine(extraDeepStderr.TrimEnd());
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(cdbStderr))
        {
            sb.AppendLine("--- cdb stderr ---");
            sb.AppendLine(cdbStderr.TrimEnd());
        }

        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(eventSection))
            sb.Append(eventSection);

        sb.Append(SystemSnapshot.Build(dump.LastWriteUtc, sessionTimeUtc));

        if (!string.IsNullOrWhiteSpace(comparisonSection))
            sb.Append(comparisonSection);

        var layman = LaymanSummary.TryBuildFromFields(summaryFields);
        if (!string.IsNullOrWhiteSpace(layman))
        {
            sb.AppendLine("=== Short summary (what happened) ===");
            sb.AppendLine(layman);
            sb.AppendLine();
        }

        if (!string.IsNullOrWhiteSpace(highlightsSection))
            sb.Append(highlightsSection);

        sb.AppendLine("=== !analyze -v output (cdb -logo) ===");
        sb.AppendLine();
        sb.Append(string.IsNullOrWhiteSpace(analyzeBody)
            ? "(No cdb log body — check dump permissions or debugger installation.)" + Environment.NewLine
            : analyzeBody);

        if (!string.IsNullOrWhiteSpace(extraDeepBody))
        {
            sb.AppendLine();
            sb.AppendLine("=== Extra debugger output (lmvm / optional !vm) ===");
            sb.AppendLine();
            sb.Append(extraDeepBody);
            if (!extraDeepBody.EndsWith(Environment.NewLine, StringComparison.Ordinal))
                sb.AppendLine();
        }

        File.WriteAllText(finalReportPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        if (options.WriteJson)
        {
            var jsonPath = Path.ChangeExtension(finalReportPath, ".json");
            var prevPathForJson = ReportComparison.FindLatestPriorReport(ReportPaths.ReportsDirectory, finalReportPath);
            var doc = new ReportJsonDocument
            {
                ToolName = asm.Name,
                ToolVersion = asm.Version?.ToString(),
                RunTimeUtc = DateTime.UtcNow,
                Dump = new ReportJsonDump
                {
                    SourcePath = dump.Path,
                    AnalyzedPath = analyzedDumpPath,
                    Kind = dump.Kind.ToString(),
                    SizeBytes = dump.SizeBytes,
                    LastWriteUtc = dump.LastWriteUtc,
                },
                Cdb = new ReportJsonCdb { Path = cdbPath, ExitCode = cdbExit, Stderr = cdbStderr },
                Summary = AnalyzeSummaryFieldsDto.From(summaryFields),
                SessionTimeUtc = sessionTimeUtc,
                ModuleHighlights = AnalyzeHighlights.CollectTopModules(analyzeBody),
                EventContextNote = options.NoEvents
                    ? "Event log section skipped (--no-events)."
                    : "See the text report for the Event log slice (localized messages are not duplicated here).",
                PreviousReport = prevPathForJson is null
                    ? null
                    : new ReportJsonPrevious
                    {
                        Path = prevPathForJson,
                        Summary = AnalyzeSummaryFieldsDto.From(AnalyzeSummaryParser.ParseFromSavedReport(prevPathForJson)),
                    },
                DeepAnalysis = !options.DeepAnalysis
                    ? null
                    : new ReportJsonDeep
                    {
                        ExitCode = extraDeepExit,
                        Module = extraDeepModule,
                        Stderr = extraDeepStderr,
                        IncludedVmSnapshot = extraIncludedVm,
                    },
            };

            ReportJsonWriter.Write(jsonPath, doc);
        }

        return layman;
    }
}
