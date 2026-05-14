namespace AutoMiniDump;

internal sealed class CliOptions
{
    public bool ShowHelp { get; set; }
    public string? ExplicitDumpPath { get; set; }
    public double MaxFullDumpGb { get; set; } = 16;
    public bool ForceLargeFull { get; set; }
    public bool CopyToClipboard { get; set; } = true;
    public bool OpenExplorer { get; set; } = true;
    public bool NoBootstrap { get; set; }

    /// <summary>Skips env / --ask-bootstrap prompt (automatic winget).</summary>
    public bool ForceAutoBootstrap { get; set; }

    public bool AskBootstrap { get; set; }
    public bool AutoElevated { get; set; }

    /// <summary>Second cdb pass (lmvm on suspected module).</summary>
    public bool DeepAnalysis { get; set; }

    /// <summary>Also run !vm 1 on full memory dumps when --deep is set (can be slow).</summary>
    public bool DeepVmOnFullDump { get; set; }

    public bool WriteJson { get; set; }

    /// <summary>Skip Event Log correlation section.</summary>
    public bool NoEvents { get; set; }

    /// <summary>Minutes before/after crash anchor for Event Log window (default 30).</summary>
    public int EventWindowMinutes { get; set; } = 30;
}
