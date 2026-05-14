using System.Text;

namespace AutoMiniDump;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        if (!TryParseArgs(args, out var options))
            return 1;

        if (options.ShowHelp)
        {
            PrintHelp();
            return 0;
        }

        var locate = DumpLocator.FindLatest(options.MaxFullDumpGb, options.ForceLargeFull, options.ExplicitDumpPath);
        if (locate.Dump is null)
        {
            if (locate.Failure == LocateFailureReason.NoDumpFound)
            {
                Console.Error.WriteLine("No minidumps in %SystemRoot%\\Minidump and no MEMORY.DMP file.");
                Console.Error.WriteLine(
                    "Enable crash dumps: Settings → System → About → Advanced system settings → Startup and Recovery → Settings.");
            }

            return 2;
        }

        var dump = locate.Dump!;

        if (!Elevation.TryProbeReadDumpHead(dump.Path))
        {
            if (Elevation.IsRunningElevated())
            {
                // Still blocked while elevated (e.g. ACL); continue — cdb may still report an error.
            }
            else if (options.AutoElevated)
            {
                Console.Error.WriteLine(
                    "Still cannot read the dump file after elevation. Run the console as Administrator and try again.");
                return 7;
            }
            else
            {
                Console.WriteLine("No permission to read the dump file. Relaunching with UAC elevation (Administrator)...");
                if (!Elevation.TryRelaunchElevated(args))
                {
                    Console.Error.WriteLine(
                        "Could not start elevated (UAC cancelled or error). Run AutoMiniDump from an elevated cmd/PowerShell.");
                    return 6;
                }

                return 0;
            }
        }

        var cdb = ResolveCdb(options);
        if (cdb is null)
        {
            Console.Error.WriteLine("cdb.exe (Debugging Tools for Windows) was not found.");
            Console.Error.WriteLine(
                "Install Windows SDK with Debugging Tools, set " + CdbResolver.EnvOverride + " to the path of cdb.exe, or remove --no-bootstrap (default: winget install attempt).");
            return 3;
        }

        Directory.CreateDirectory(ReportPaths.ReportsDirectory);
        var pathForCdb = DumpExporter.TryMirrorForAnalysis(dump, Console.Out) ?? dump.Path;
        var previousReportPath = ReportComparison.FindLatestPriorReport(ReportPaths.ReportsDirectory);
        var runUtc = DateTime.UtcNow;
        var finalReport = Path.Combine(ReportPaths.ReportsDirectory, ReportPaths.BuildReportFileName(dump, runUtc));
        var tempLogo = Path.Combine(Path.GetTempPath(), "AutoMiniDump_cdb_" + Guid.NewGuid().ToString("N") + ".log");

        if (dump.Kind == DumpKind.FullMemory)
        {
            Console.WriteLine(
                $"Note: full memory dump — analysis may take a long time. Size: {dump.SizeBytes / (1024.0 * 1024.0 * 1024.0):F2} GB");
        }

        Console.WriteLine($"Source: {dump.Path}");
        if (!string.Equals(pathForCdb, dump.Path, StringComparison.OrdinalIgnoreCase))
            Console.WriteLine($"Analyzing from user-accessible copy: {pathForCdb}");
        Console.WriteLine($"cdb: {cdb}");
        Console.WriteLine("Running !analyze -v...");

        var exit = DumpAnalyzer.Run(cdb, pathForCdb, DumpAnalyzer.DefaultSymbolPath, tempLogo, dump.Kind, out var stderr);

        string? layman = null;
        string? tempDeep = null;
        try
        {
            string body;
            if (File.Exists(tempLogo))
                body = File.ReadAllText(tempLogo, Encoding.Default);
            else
                body = string.Empty;

            var summaryFields = AnalyzeSummaryParser.ParseFromAnalyzeLog(body);
            var sessionUtc = CdbSessionTimeParser.TryParseAsUtc(body);
            var anchorUtc = sessionUtc ?? dump.LastWriteUtc;

            var eventSection = options.NoEvents
                ? null
                : CrashEventContext.TryBuildSection(anchorUtc, Math.Max(1, options.EventWindowMinutes));

            var comparisonSection = ReportComparison.TryBuildSection(previousReportPath, summaryFields);
            var highlightsSection = AnalyzeHighlights.TryBuildSection(body);

            string? extraDeepBody = null;
            var extraDeepExit = 0;
            string? extraDeepStderr = null;
            string? extraDeepModule = AnalyzeSummaryParser.TryGetLmvmModuleName(summaryFields.ProbablyCausedBy);
            var extraIncludedVm = false;

            if (options.DeepAnalysis && extraDeepModule is not null)
            {
                extraIncludedVm = options.DeepVmOnFullDump && dump.Kind == DumpKind.FullMemory;
                var cmd = extraIncludedVm ? $"lmvm {extraDeepModule};!vm 1;q" : $"lmvm {extraDeepModule};q";
                tempDeep = Path.Combine(Path.GetTempPath(), "AutoMiniDump_cdb_extra_" + Guid.NewGuid().ToString("N") + ".log");
                Console.WriteLine(extraIncludedVm
                    ? "Running extra debugger commands (lmvm + !vm 1)..."
                    : "Running extra debugger commands (lmvm)...");
                extraDeepExit = DumpAnalyzer.RunExtraCommands(
                    cdb,
                    pathForCdb,
                    DumpAnalyzer.DefaultSymbolPath,
                    tempDeep,
                    cmd,
                    dump.Kind,
                    out extraDeepStderr);
                if (File.Exists(tempDeep))
                    extraDeepBody = File.ReadAllText(tempDeep, Encoding.Default);
            }

            layman = ReportComposer.ComposeAndWrite(
                finalReport,
                dump,
                pathForCdb,
                cdb,
                exit,
                stderr,
                body,
                extraDeepBody,
                extraDeepExit,
                extraDeepStderr,
                extraDeepModule,
                extraIncludedVm,
                options,
                summaryFields,
                sessionUtc,
                eventSection,
                comparisonSection,
                highlightsSection);
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Cannot write the report. Run as Administrator or pick a folder you can write to.");
            return 4;
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine("Report write error: " + ex.Message);
            if (ex.Message.Contains("being used", StringComparison.OrdinalIgnoreCase))
                Console.Error.WriteLine("If dump analysis failed, try again elevated (access under C:\\Windows\\...).");
            return 4;
        }
        finally
        {
            TryDelete(tempLogo);
            TryDelete(tempDeep);
        }

        if (exit != 0)
        {
            Console.Error.WriteLine($"cdb exited with code {exit}. Report saved if a log was produced: {finalReport}");
            if (!string.IsNullOrWhiteSpace(stderr))
                Console.Error.WriteLine(stderr);
        }
        else
        {
            Console.WriteLine("Done.");
            Console.WriteLine(finalReport);
        }

        if (!string.IsNullOrWhiteSpace(layman))
        {
            Console.WriteLine();
            Console.WriteLine("=== Short summary (from dump) ===");
            Console.WriteLine(layman);
        }

        if (options.WriteJson)
            Console.WriteLine("JSON: " + Path.ChangeExtension(finalReport, ".json"));

        if (options.CopyToClipboard)
            WindowsShell.CopyPathToClipboard(finalReport);

        if (options.OpenExplorer)
            WindowsShell.RevealInExplorer(finalReport);

        return exit == 0 ? 0 : 5;
    }

    private static void TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // ignore
        }
    }

    private static string? ResolveCdb(CliOptions options)
    {
        var cdb = CdbResolver.TryFindCdb();
        if (cdb is not null)
            return cdb;

        if (options.NoBootstrap)
            return null;

        var canPrompt = Environment.UserInteractive && !Console.IsInputRedirected;
        if (options.AskBootstrap)
        {
            if (!canPrompt)
            {
                Console.Error.WriteLine(
                    "Ask-before-winget is enabled (--ask-bootstrap or AUTOMINIDUMP_ASK_BOOTSTRAP=1) but stdin is not interactive. Remove the flag or run from a console.");
                return null;
            }

            Console.WriteLine();
            Console.WriteLine("=== Microsoft cdb (Debugging Tools for Windows) is missing ===");
            Console.WriteLine("You can try installing the Windows SDK via winget (official Microsoft installer; UAC may appear).");
            Console.Write("Continue? [Y/n]: ");
            var line = Console.ReadLine();
            if (!string.IsNullOrWhiteSpace(line) && (line.Trim()[0] == 'n' || line.Trim()[0] == 'N'))
            {
                Console.WriteLine("Skipped. Opening the SDK download page in the browser.");
                CdbBootstrapper.OpenSdkPage(Console.Out);
                return null;
            }
        }
        else
        {
            Console.WriteLine();
            Console.WriteLine("cdb.exe not found — attempting Windows SDK installation via winget (Microsoft).");
            Console.WriteLine("UAC and a large download may appear. In locked-down environments use --no-bootstrap.");
        }

        return CdbBootstrapper.TryInstallAndFindCdb(Console.Out, TimeSpan.FromMinutes(45));
    }

    private static bool TryParseArgs(string[] args, out CliOptions options)
    {
        options = new CliOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            switch (a)
            {
                case "--help":
                case "-h":
                case "/?":
                    options.ShowHelp = true;
                    return true;
                case "--dump":
                    if (i + 1 >= args.Length)
                    {
                        Console.Error.WriteLine("Missing value for --dump.");
                        return false;
                    }

                    options.ExplicitDumpPath = args[++i];
                    break;
                case "--max-full-gb":
                    if (i + 1 >= args.Length || !double.TryParse(args[++i], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var gb))
                    {
                        Console.Error.WriteLine("Expected a number after --max-full-gb (e.g. 16).");
                        return false;
                    }

                    options.MaxFullDumpGb = gb;
                    break;
                case "--force":
                    options.ForceLargeFull = true;
                    break;
                case "--no-clip":
                    options.CopyToClipboard = false;
                    break;
                case "--no-explorer":
                    options.OpenExplorer = false;
                    break;
                case "--no-bootstrap":
                    options.NoBootstrap = true;
                    break;
                case "--yes":
                case "-y":
                    options.ForceAutoBootstrap = true;
                    break;
                case "--ask-bootstrap":
                    options.AskBootstrap = true;
                    break;
                case "--auto-elevated":
                    options.AutoElevated = true;
                    break;
                case "--json":
                    options.WriteJson = true;
                    break;
                case "--deep":
                    options.DeepAnalysis = true;
                    break;
                case "--deep-vm":
                    options.DeepVmOnFullDump = true;
                    break;
                case "--no-events":
                    options.NoEvents = true;
                    break;
                case "--event-minutes":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], System.Globalization.NumberStyles.Integer,
                            System.Globalization.CultureInfo.InvariantCulture, out var mins) || mins <= 0)
                    {
                        Console.Error.WriteLine("Expected a positive integer after --event-minutes (e.g. 30).");
                        return false;
                    }

                    options.EventWindowMinutes = mins;
                    break;
                default:
                    Console.Error.WriteLine($"Unknown argument: {a}");
                    PrintHelp();
                    return false;
            }
        }

        if (string.Equals(Environment.GetEnvironmentVariable("AUTOMINIDUMP_ASK_BOOTSTRAP"), "1", StringComparison.OrdinalIgnoreCase))
            options.AskBootstrap = true;

        if (options.ForceAutoBootstrap)
            options.AskBootstrap = false;

        return true;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            AutoMiniDump — report from the latest BSOD dump (minidump, then MEMORY.DMP).

            Requirements: cdb.exe (Debugging Tools — usually from Windows SDK), internet on first run (symbols).
            By default, if cdb is missing, winget installs the Windows SDK. Starting the exe may trigger UAC (manifest: Administrator for reading dumps under C:\Windows).

            Usage:
              AutoMiniDump [options]

            Options:
              --dump "path"      Force a specific .dmp instead of auto-detection.
              --max-full-gb N    Max MEMORY.DMP size in GB (default 16). Larger full dumps are skipped unless --force.
              --force            Skip the size limit for full dumps / the chosen file.
              --no-bootstrap     Do not run winget; you must install cdb yourself (common in enterprise).
              --ask-bootstrap    Before winget: prompt [Y/n] (interactive console only).
              --yes, -y          Force non-interactive mode: ignore AUTOMINIDUMP_ASK_BOOTSTRAP / --ask-bootstrap prompt.
              --no-clip          Do not copy the report path to the clipboard.
              --no-explorer      Do not open File Explorer with the report selected.
              --json             Also write a machine-readable .json next to the .txt (includes paths).
              --deep             After !analyze, run lmvm on the module parsed from 'Probably caused by' (extra time).
              --deep-vm          With --deep on full memory dumps, also run !vm 1 (can be slow / verbose).
              --no-events        Skip the Event Log correlation section.
              --event-minutes N  Event log window ±N minutes around the crash anchor (default 30).
              --auto-elevated    Internal flag after UAC relaunch — do not set manually.
              -h, --help         This message.

            Reports folder: Documents\BSODReports (your profile’s Documents folder).
            Last minidump copy (no admin needed, e.g. for Cursor): Documents\BSODReports\LastCrash\ + source.txt metadata.
            Environment: AUTOMINIDUMP_CDB = full path to cdb.exe; AUTOMINIDUMP_ASK_BOOTSTRAP=1 = prompt before winget (overridden by -y / --yes).
            """);
    }
}
