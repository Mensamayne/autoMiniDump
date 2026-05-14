using System.Runtime.InteropServices;

namespace AutoMiniDump;

internal static class CdbResolver
{
    /// <summary>Optional environment variable: full path to cdb.exe.</summary>
    public const string EnvOverride = "AUTOMINIDUMP_CDB";

    public static string? TryFindCdb()
    {
        var fromEnv = Environment.GetEnvironmentVariable(EnvOverride);
        if (!string.IsNullOrWhiteSpace(fromEnv))
        {
            var p = fromEnv.Trim().Trim('"');
            if (File.Exists(p))
                return Path.GetFullPath(p);
        }

        var fromPath = TryFindCdbOnPath();
        if (fromPath is not null)
            return fromPath;

        foreach (var candidate in EnumerateStandardPaths())
        {
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static string? TryFindCdbOnPath()
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
            return null;

        foreach (var segment in path.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var dir = segment.Trim().Trim('"');
            if (dir.Length == 0)
                continue;

            try
            {
                var candidate = Path.Combine(dir, "cdb.exe");
                if (File.Exists(candidate))
                    return Path.GetFullPath(candidate);
            }
            catch
            {
                // ignore invalid path segments
            }
        }

        return null;
    }

    private static IEnumerable<string> EnumerateStandardPaths()
    {
        var archFolders = GetDebuggerArchFolders();

        foreach (var programRoot in GetProgramFileRoots())
        {
            foreach (var arch in archFolders)
            {
                yield return Path.Combine(programRoot, "Windows Kits", "10", "Debuggers", arch, "cdb.exe");
            }
        }

        foreach (var programRoot in GetProgramFileRoots())
        {
            foreach (var arch in archFolders)
            {
                yield return Path.Combine(programRoot, "Windows Kits", "11", "Debuggers", arch, "cdb.exe");
            }
        }
    }

    private static IEnumerable<string> GetProgramFileRoots()
    {
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrEmpty(pf86))
            yield return pf86;
        if (!string.IsNullOrEmpty(pf) && !string.Equals(pf, pf86, StringComparison.OrdinalIgnoreCase))
            yield return pf;
    }

    private static string[] GetDebuggerArchFolders()
    {
        return RuntimeInformation.OSArchitecture switch
        {
            Architecture.Arm64 => new[] { "arm64", "x64" },
            Architecture.X64 => new[] { "x64" },
            Architecture.X86 => new[] { "x86" },
            _ => new[] { "x64", "x86" },
        };
    }
}
