using AutoMiniDump;
using Xunit;

namespace AutoMiniDump.Tests;

public sealed class AnalyzeHighlightsTests
{
    [Fact]
    public void CollectTopModules_finds_non_ms_module_in_stack_text()
    {
        var text = File.ReadAllText(Path.Combine("Fixtures", "sample_analyze.txt"));
        var mods = AnalyzeHighlights.CollectTopModules(text);
        Assert.Contains(mods, m => m.StartsWith("nvlddmkm", StringComparison.OrdinalIgnoreCase));
    }
}
