using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoMiniDump;

internal static class ReportJsonWriter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static void Write(string jsonPath, ReportJsonDocument doc)
    {
        var json = JsonSerializer.Serialize(doc, Options);
        File.WriteAllText(jsonPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }
}

internal sealed class ReportJsonDocument
{
    public string? ToolName { get; set; }
    public string? ToolVersion { get; set; }
    public DateTime RunTimeUtc { get; set; }
    public ReportJsonDump? Dump { get; set; }
    public ReportJsonCdb? Cdb { get; set; }
    public AnalyzeSummaryFieldsDto? Summary { get; set; }
    public DateTime? SessionTimeUtc { get; set; }
    public IReadOnlyList<string>? ModuleHighlights { get; set; }
    public string? EventContextNote { get; set; }
    public ReportJsonPrevious? PreviousReport { get; set; }
    public ReportJsonDeep? DeepAnalysis { get; set; }
}

internal sealed class ReportJsonDump
{
    public string? SourcePath { get; set; }
    public string? AnalyzedPath { get; set; }
    public string? Kind { get; set; }
    public long SizeBytes { get; set; }
    public DateTime LastWriteUtc { get; set; }
}

internal sealed class ReportJsonCdb
{
    public string? Path { get; set; }
    public int ExitCode { get; set; }
    public string? Stderr { get; set; }
}

internal sealed class AnalyzeSummaryFieldsDto
{
    public string? BugCheckCode { get; set; }
    public string? BugCheckStr { get; set; }
    public string? ProbablyCausedBy { get; set; }
    public string? FollowUp { get; set; }

    public static AnalyzeSummaryFieldsDto From(AnalyzeSummaryFields f) =>
        new()
        {
            BugCheckCode = f.BugCheckCode,
            BugCheckStr = f.BugCheckStr,
            ProbablyCausedBy = f.ProbablyCausedBy,
            FollowUp = f.FollowUp,
        };
}

internal sealed class ReportJsonPrevious
{
    public string? Path { get; set; }
    public AnalyzeSummaryFieldsDto? Summary { get; set; }
}

internal sealed class ReportJsonDeep
{
    public int ExitCode { get; set; }
    public string? Module { get; set; }
    public string? Stderr { get; set; }
    public bool IncludedVmSnapshot { get; set; }
}
