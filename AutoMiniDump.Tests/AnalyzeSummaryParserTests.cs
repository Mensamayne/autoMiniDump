using AutoMiniDump;
using Xunit;

namespace AutoMiniDump.Tests;

public sealed class AnalyzeSummaryParserTests
{
    [Fact]
    public void ParseFromAnalyzeLog_extracts_bugcheck_and_probably_caused()
    {
        var text = File.ReadAllText(Path.Combine("Fixtures", "sample_analyze.txt"));
        var f = AnalyzeSummaryParser.ParseFromAnalyzeLog(text);
        Assert.Equal("0x116", f.BugCheckCode);
        Assert.Equal("0x116", f.BugCheckStr);
        Assert.Contains("nvlddmkm", f.ProbablyCausedBy ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Equal("MachineOwner", f.FollowUp);
    }

    [Fact]
    public void TryGetLmvmModuleName_strips_extension()
    {
        var m = AnalyzeSummaryParser.TryGetLmvmModuleName("nvlddmkm.sys ( nvlddmkm+0x1 )");
        Assert.Equal("nvlddmkm", m);
    }

    [Fact]
    public void ParseFromSavedReportText_reads_short_summary_section()
    {
        var report = """
            === AutoMiniDump — report header ===
            Tool version: AutoMiniDump 1.0.0

            === Short summary (what happened) ===
            Bugcheck code: 0x7E
            Probably caused by (module): mydriver.sys

            === !analyze -v output (cdb -logo) ===
            BUGCHECK_CODE: 0x999
            """;

        var f = AnalyzeSummaryParser.ParseFromSavedReportText(report);
        Assert.Equal("0x7E", f.BugCheckCode);
        Assert.Contains("mydriver", f.ProbablyCausedBy ?? "", StringComparison.OrdinalIgnoreCase);
    }
}
