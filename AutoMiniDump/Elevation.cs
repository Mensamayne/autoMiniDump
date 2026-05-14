using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace AutoMiniDump;

[SupportedOSPlatform("windows")]
internal static class Elevation
{
    internal const string AutoElevatedArg = "--auto-elevated";

    /// <summary>True if the process token has the Administrator role (elevated UAC).</summary>
    public static bool IsRunningElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Try to read the start of the dump file (may require rights under C:\Windows\Minidump).</summary>
    public static bool TryProbeReadDumpHead(string dumpPath)
    {
        try
        {
            using var fs = new FileStream(
                dumpPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            Span<byte> buf = stackalloc byte[1];
            _ = fs.Read(buf);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (IOException)
        {
            // Locked or other I/O issue — do not force elevation; cdb may still surface an error.
            return true;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>Starts the same exe elevated (UAC). Returns true if a new process was started.</summary>
    public static bool TryRelaunchElevated(IReadOnlyList<string> argvWithoutExe)
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
            return false;

        var args = new List<string>();
        foreach (var a in argvWithoutExe)
        {
            if (string.Equals(a, AutoElevatedArg, StringComparison.Ordinal))
                continue;
            args.Add(a);
        }

        if (!args.Any(a => string.Equals(a, AutoElevatedArg, StringComparison.Ordinal)))
            args.Add(AutoElevatedArg);

        var argLine = JoinArgumentsForVerbRunas(args);

        var psi = new ProcessStartInfo
        {
            FileName = exe,
            Arguments = argLine,
            UseShellExecute = true,
            Verb = "runas",
        };

        try
        {
            using var p = Process.Start(psi);
            return p is not null;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // User cancelled UAC
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Join arguments for ShellExecute + runas (spaces and quotes).</summary>
    private static string JoinArgumentsForVerbRunas(IEnumerable<string> args)
    {
        return string.Join(" ", args.Select(QuoteArgument));
    }

    private static string QuoteArgument(string arg)
    {
        if (string.IsNullOrEmpty(arg))
            return "\"\"";

        var needsQuotes = arg.Contains(' ') || arg.Contains('\t') || arg.Contains('"');
        if (!needsQuotes)
            return arg;

        return "\"" + arg.Replace("\"", "\\\"") + "\"";
    }
}
