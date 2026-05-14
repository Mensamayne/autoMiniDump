using System.Diagnostics;
using System.Text;

namespace AutoMiniDump;

/// <summary>
/// Attempts to install Debugging Tools (cdb) via Microsoft's winget channel (Windows SDK).
/// We do not redistribute cdb.exe; the user accepts Microsoft's installer.
/// </summary>
internal static class CdbBootstrapper
{
    /// <summary>Try general SDK id first, then versioned ids (some may not apply on a given build).</summary>
    private static readonly string[] WingetSdkPackageIds =
    {
        "Microsoft.WindowsSDK",
        "Microsoft.WindowsSDK.10.0.26100",
        "Microsoft.WindowsSDK.10.0.22621",
    };

    private const string SdkDownloadUrl = "https://developer.microsoft.com/windows/downloads/windows-sdk/";

    public static string? TryInstallAndFindCdb(TextWriter log, TimeSpan timeout)
    {
        var winget = FindWingetExecutable();
        if (winget is null)
        {
            log.WriteLine("winget (App Installer) was not found. Install the Windows SDK manually or update Windows 11 / App Installer.");
            OpenSdkPage(log);
            return null;
        }

        log.WriteLine($"Found winget: {winget}");
        log.WriteLine("Installation may take several minutes and may show a UAC prompt (approve as Administrator).");
        log.WriteLine();

        foreach (var id in WingetSdkPackageIds)
        {
            log.WriteLine($"Trying: winget install --id {id} ...");
            var args = new StringBuilder();
            args.Append("install -e --id ").Append(id);
            args.Append(" --accept-package-agreements --accept-source-agreements --disable-interactivity");

            var exit = RunLoggedProcess(winget, args.ToString(), log, timeout);
            log.WriteLine($"winget exit code: {exit}");

            var cdb = CdbResolver.TryFindCdb();
            if (cdb is not null)
            {
                log.WriteLine($"Found cdb after install attempt: {cdb}");
                return cdb;
            }
        }

        log.WriteLine("winget install did not result in cdb.exe being detected. Review the log above or install the SDK manually.");
        OpenSdkPage(log);
        return null;
    }

    public static void OpenSdkPage(TextWriter log)
    {
        log.WriteLine($"Opening the SDK download page in the browser: {SdkDownloadUrl}");
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = SdkDownloadUrl,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            log.WriteLine("Could not open the browser: " + ex.Message);
            log.WriteLine("Open the Windows SDK page manually and select \"Debugging Tools for Windows\".");
        }
    }

    private static int RunLoggedProcess(string fileName, string arguments, TextWriter log, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var proc = new Process { StartInfo = psi };
        try
        {
            proc.Start();
        }
        catch (Exception ex)
        {
            log.WriteLine("Failed to start winget: " + ex.Message);
            return -1;
        }

        var stdout = proc.StandardOutput.ReadToEndAsync();
        var stderr = proc.StandardError.ReadToEndAsync();
        if (!proc.WaitForExit((int)timeout.TotalMilliseconds))
        {
            try
            {
                proc.Kill(entireProcessTree: true);
            }
            catch
            {
                // ignore
            }

            log.WriteLine("Timed out waiting for winget.");
            return -2;
        }

        var so = stdout.GetAwaiter().GetResult();
        var se = stderr.GetAwaiter().GetResult();
        if (!string.IsNullOrWhiteSpace(so))
            log.WriteLine(so.TrimEnd());
        if (!string.IsNullOrWhiteSpace(se))
            log.WriteLine(se.TrimEnd());

        return proc.ExitCode;
    }

    private static string? FindWingetExecutable()
    {
        var local = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WindowsApps", "winget.exe");
        if (File.Exists(local))
            return local;

        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var bundled = Path.Combine(pf, "WindowsApps", "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe", "winget.exe");
        if (File.Exists(bundled))
            return bundled;

        try
        {
            var wherePsi = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "where.exe"),
                Arguments = "winget",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };
            using var w = Process.Start(wherePsi);
            if (w is null)
                return null;
            var firstLine = w.StandardOutput.ReadLine();
            w.WaitForExit(5000);
            if (!string.IsNullOrWhiteSpace(firstLine) && File.Exists(firstLine.Trim()))
                return firstLine.Trim();
        }
        catch
        {
            // ignore
        }

        return null;
    }
}
