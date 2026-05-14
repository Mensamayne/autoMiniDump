using System.Diagnostics;

namespace AutoMiniDump;

internal static class DumpAnalyzer
{
    private const int MiniDumpTimeoutMs = 900_000; // 15 min
    private const int FullDumpTimeoutMs = 7_200_000; // 2 h

    /// <summary>Default symbol path: local cache + Microsoft symbol server.</summary>
    public static string DefaultSymbolPath =>
        @"SRV*" + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoMiniDump", "SymCache") +
        "*https://msdl.microsoft.com/download/symbols";

    public static int Run(
        string cdbPath,
        string dumpPath,
        string symbolPath,
        string logoPath,
        DumpKind kind,
        out string? stderr)
    {
        var timeout = kind == DumpKind.FullMemory ? FullDumpTimeoutMs : MiniDumpTimeoutMs;

        var psi = new ProcessStartInfo
        {
            FileName = cdbPath,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("-z");
        psi.ArgumentList.Add(dumpPath);
        psi.ArgumentList.Add("-logo");
        psi.ArgumentList.Add(logoPath);
        psi.ArgumentList.Add("-lines");
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("!analyze -v;q");
        psi.Environment["_NT_SYMBOL_PATH"] = symbolPath;

        using var proc = new Process { StartInfo = psi };
        try
        {
            proc.Start();
        }
        catch (Exception ex)
        {
            stderr = ex.Message;
            return -1;
        }

        stderr = proc.StandardError.ReadToEnd();
        if (!proc.WaitForExit(timeout))
        {
            try
            {
                proc.Kill(entireProcessTree: true);
            }
            catch
            {
                // ignore
            }

            stderr = (stderr ?? string.Empty) + Environment.NewLine + "cdb analysis timed out.";
            return -2;
        }

        return proc.ExitCode;
    }

    private const int MiniExtraTimeoutMs = 300_000; // 5 min
    private const int FullExtraTimeoutMs = 1_800_000; // 30 min

    /// <summary>Runs additional debugger commands (e.g. lmvm, !vm) with -logo output.</summary>
    public static int RunExtraCommands(
        string cdbPath,
        string dumpPath,
        string symbolPath,
        string logoPath,
        string debuggerCommands,
        DumpKind kind,
        out string? stderr)
    {
        var timeout = kind == DumpKind.FullMemory ? FullExtraTimeoutMs : MiniExtraTimeoutMs;

        var psi = new ProcessStartInfo
        {
            FileName = cdbPath,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("-z");
        psi.ArgumentList.Add(dumpPath);
        psi.ArgumentList.Add("-logo");
        psi.ArgumentList.Add(logoPath);
        psi.ArgumentList.Add("-lines");
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(debuggerCommands);
        psi.Environment["_NT_SYMBOL_PATH"] = symbolPath;

        using var proc = new Process { StartInfo = psi };
        try
        {
            proc.Start();
        }
        catch (Exception ex)
        {
            stderr = ex.Message;
            return -1;
        }

        stderr = proc.StandardError.ReadToEnd();
        if (!proc.WaitForExit(timeout))
        {
            try
            {
                proc.Kill(entireProcessTree: true);
            }
            catch
            {
                // ignore
            }

            stderr = (stderr ?? string.Empty) + Environment.NewLine + "cdb extra commands timed out.";
            return -2;
        }

        return proc.ExitCode;
    }
}
