using System.Globalization;
using System.Management;
using System.Text;
using Microsoft.Win32;

namespace AutoMiniDump;

/// <summary>
/// Collects OS, hardware, and key driver info via WMI for BSOD triage.
/// BIOS-level OC/XMP is often not visible here; section text states that explicitly.
/// </summary>
internal static class SystemSnapshot
{
    private const int MaxSignedDriversPerClass = 25;

    /// <summary>Builds the full snapshot block for the report (English only).</summary>
    public static string Build(DateTime dumpLastWriteUtc, DateTime? debugSessionTimeUtc = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== System snapshot (WMI / registry) ===");
        sb.AppendLine(
            "Note: values are best-effort from Windows management interfaces. BIOS overclock, XMP/EXPO, " +
            "and manual voltage tuning are often NOT reported here; use firmware screenshots for definitive OC state.");
        sb.AppendLine();

        AppendOperatingSystem(sb);
        AppendComputerSystem(sb);
        AppendProcessors(sb);
        AppendRegistryCpu(sb);
        AppendBaseBoardAndBios(sb);
        AppendPhysicalMemory(sb);
        AppendVideoControllers(sb);
        AppendDiskDrives(sb);
        AppendSignedDriversByClass(sb, "DISPLAY", "Display adapters (signed drivers)");
        AppendSignedDriversByClass(sb, "NET", "Network adapters (signed drivers)");
        AppendSignedDriversByClass(sb, "MEDIA", "Audio and media (signed drivers)");
        AppendSystemRelatedSignedDrivers(sb);
        AppendRecentHotfixes(sb);
        AppendCrashCorrelation(sb, dumpLastWriteUtc, debugSessionTimeUtc);

        return sb.ToString().TrimEnd() + Environment.NewLine;
    }

    private static void AppendOperatingSystem(StringBuilder sb)
    {
        sb.AppendLine("--- Operating system ---");
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Caption, Version, BuildNumber, OSArchitecture, LastBootUpTime, InstallDate, LocalDateTime FROM Win32_OperatingSystem");
            using var results = searcher.Get();
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    sb.AppendLine($"Caption: {Str(mo["Caption"])}");
                    sb.AppendLine($"Version: {Str(mo["Version"])}  Build: {Str(mo["BuildNumber"])}  Arch: {Str(mo["OSArchitecture"])}");
                    sb.AppendLine($"LastBootUpTime (local): {MgmtDate(mo["LastBootUpTime"])}");
                    sb.AppendLine($"InstallDate (local): {MgmtDate(mo["InstallDate"])}");
                    sb.AppendLine($"LocalDateTime (host): {MgmtDate(mo["LocalDateTime"])}");
                }

                break;
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_OperatingSystem query failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private static void AppendComputerSystem(StringBuilder sb)
    {
        sb.AppendLine("--- Computer system ---");
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Manufacturer, Model, TotalPhysicalMemory, Domain, PartOfDomain, HypervisorPresent FROM Win32_ComputerSystem");
            using var results = searcher.Get();
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    sb.AppendLine($"Manufacturer: {Str(mo["Manufacturer"])}");
                    sb.AppendLine($"Model: {Str(mo["Model"])}");
                    var tpm = mo["TotalPhysicalMemory"];
                    if (tpm is ulong u)
                        sb.AppendLine($"TotalPhysicalMemory: {u} bytes ({BytesToGiB(u):F2} GiB)");
                    else
                        sb.AppendLine($"TotalPhysicalMemory: {Str(tpm)}");
                    sb.AppendLine($"Domain: {Str(mo["Domain"])}  PartOfDomain: {Str(mo["PartOfDomain"])}");
                    sb.AppendLine($"HypervisorPresent: {Str(mo["HypervisorPresent"])}");
                }

                break;
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_ComputerSystem query failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private static void AppendProcessors(StringBuilder sb)
    {
        sb.AppendLine("--- Processors (Win32_Processor) ---");
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DeviceID, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, CurrentClockSpeed, AddressWidth, Architecture FROM Win32_Processor");
            using var results = searcher.Get();
            var idx = 0;
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    idx++;
                    sb.AppendLine($"[Socket/package {idx}] {Str(mo["Name"])}");
                    sb.AppendLine($"  DeviceID: {Str(mo["DeviceID"])}");
                    sb.AppendLine(
                        $"  Cores: {Str(mo["NumberOfCores"])}  Logical processors: {Str(mo["NumberOfLogicalProcessors"])}  AddressWidth: {Str(mo["AddressWidth"])}");
                    sb.AppendLine(
                        $"  MaxClockSpeed (MHz, reported): {Str(mo["MaxClockSpeed"])}  CurrentClockSpeed (MHz, reported): {Str(mo["CurrentClockSpeed"])}");
                    sb.AppendLine($"  Architecture code: {Str(mo["Architecture"])} (see WMI Win32_Processor.Architecture)");
                }
            }

            if (idx == 0)
                sb.AppendLine("(no rows returned)");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_Processor query failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private static void AppendRegistryCpu(StringBuilder sb)
    {
        sb.AppendLine("--- CPU hardware description (registry) ---");
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            if (key is null)
            {
                sb.AppendLine("(registry key not available)");
            }
            else
            {
                sb.AppendLine($"ProcessorNameString: {Str(key.GetValue("ProcessorNameString"))}");
                sb.AppendLine($"Identifier: {Str(key.GetValue("Identifier"))}");
                sb.AppendLine($"~MHz: {Str(key.GetValue("~MHz"))} (legacy field; may not match effective turbo/OC)");
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(registry read failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private static void AppendBaseBoardAndBios(StringBuilder sb)
    {
        sb.AppendLine("--- Motherboard / baseboard ---");
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Manufacturer, Product, Version, SerialNumber FROM Win32_BaseBoard");
            using var results = searcher.Get();
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    sb.AppendLine($"Manufacturer: {Str(mo["Manufacturer"])}");
                    sb.AppendLine($"Product: {Str(mo["Product"])}");
                    sb.AppendLine($"Version: {Str(mo["Version"])}");
                    sb.AppendLine($"SerialNumber: {Str(mo["SerialNumber"])}");
                }

                break;
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_BaseBoard query failed: {ex.Message})");
        }

        sb.AppendLine();
        sb.AppendLine("--- BIOS ---");
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate, Version FROM Win32_BIOS");
            using var results = searcher.Get();
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    sb.AppendLine($"Manufacturer: {Str(mo["Manufacturer"])}");
                    sb.AppendLine($"SMBIOSBIOSVersion: {Str(mo["SMBIOSBIOSVersion"])}");
                    sb.AppendLine($"ReleaseDate: {MgmtDate(mo["ReleaseDate"])}");
                    sb.AppendLine($"Version: {Str(mo["Version"])}");
                }

                break;
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_BIOS query failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private static void AppendPhysicalMemory(StringBuilder sb)
    {
        sb.AppendLine("--- Physical memory modules ---");
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Manufacturer, PartNumber, SerialNumber, Capacity, Speed, SMBIOSMemoryType, FormFactor, BankLabel, DeviceLocator FROM Win32_PhysicalMemory");
            using var results = searcher.Get();
            var n = 0;
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    n++;
                    var cap = mo["Capacity"];
                    var capStr = cap is ulong cu ? $"{cu} bytes ({BytesToGiB(cu):F2} GiB)" : Str(cap);
                    sb.AppendLine($"[DIMM {n}] Bank: {Str(mo["BankLabel"])}  Locator: {Str(mo["DeviceLocator"])}");
                    sb.AppendLine($"  Manufacturer: {Str(mo["Manufacturer"])}  PartNumber: {Str(mo["PartNumber"])}");
                    sb.AppendLine($"  SerialNumber: {Str(mo["SerialNumber"])}");
                    sb.AppendLine($"  Capacity: {capStr}");
                    sb.AppendLine($"  Speed (MT/s reported): {Str(mo["Speed"])}  SMBIOSMemoryType: {MemoryTypeName(mo["SMBIOSMemoryType"])}");
                    sb.AppendLine($"  FormFactor code: {Str(mo["FormFactor"])}");
                }
            }

            if (n == 0)
                sb.AppendLine("(no rows returned)");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_PhysicalMemory query failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private static void AppendVideoControllers(StringBuilder sb)
    {
        sb.AppendLine("--- Video controllers ---");
        try
        {
            var rows = new List<VideoAdapterRow>();
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DriverVersion, DriverDate, AdapterRAM, VideoModeDescription, PNPDeviceID, Status FROM Win32_VideoController");
            using (var results = searcher.Get())
            {
                foreach (ManagementObject mo in results)
                {
                    using (mo)
                    {
                        rows.Add(new VideoAdapterRow(
                            Str(mo["Name"]),
                            Str(mo["DriverVersion"]),
                            mo["DriverDate"],
                            mo["AdapterRAM"],
                            Str(mo["VideoModeDescription"]),
                            Str(mo["Status"]),
                            Str(mo["PNPDeviceID"])));
                    }
                }
            }

            var skipBasic = rows.Count > 1;
            var n = 0;
            foreach (var r in rows)
            {
                if (skipBasic && r.Name.Contains("Microsoft Basic", StringComparison.OrdinalIgnoreCase))
                    continue;

                n++;
                var ramStr = FormatAdapterRam(r.AdapterRam);
                sb.AppendLine($"[Adapter {n}] {r.Name}");
                sb.AppendLine($"  DriverVersion: {r.DriverVersion}  DriverDate: {MgmtDate(r.DriverDate)}");
                sb.AppendLine($"  AdapterRAM: {ramStr}");
                sb.AppendLine($"  VideoModeDescription: {r.VideoModeDescription}");
                sb.AppendLine($"  Status: {r.Status}");
                sb.AppendLine($"  PNPDeviceID: {r.PnpDeviceId}");
            }

            if (n == 0)
                sb.AppendLine("(no rows returned)");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_VideoController query failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private sealed record VideoAdapterRow(
        string Name,
        string DriverVersion,
        object? DriverDate,
        object? AdapterRam,
        string VideoModeDescription,
        string Status,
        string PnpDeviceId);

    private static string FormatAdapterRam(object? ram)
    {
        if (ram is uint ui && ui != uint.MaxValue)
            return $"{ui} bytes";
        if (ram is int ii && ii > 0)
            return $"{ii} bytes";
        return Str(ram);
    }

    private static void AppendSystemRelatedSignedDrivers(StringBuilder sb)
    {
        sb.AppendLine(
            $"--- System / chipset related (Win32_PnPSignedDriver, DeviceClass=SYSTEM, filtered, max {MaxSignedDriversPerClass} rows) ---");
        const string wql =
            "SELECT DeviceName, DriverVersion, DriverDate, Manufacturer, InfName FROM Win32_PnPSignedDriver " +
            "WHERE DeviceClass = 'SYSTEM' AND DeviceName IS NOT NULL AND (" +
            "DeviceName LIKE '%Chipset%' OR DeviceName LIKE '%SMBus%' OR DeviceName LIKE '%GPIO%' OR " +
            "DeviceName LIKE '%PCI Express%' OR DeviceName LIKE '%Management Engine%' OR DeviceName LIKE '%MEI %' OR " +
            "DeviceName LIKE '%Platform%' OR DeviceName LIKE '%ACPI%')";
        try
        {
            using var searcher = new ManagementObjectSearcher(wql);
            using var results = searcher.Get();
            var rows = new List<(string line, string? sortKey)>();
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    var dn = Str(mo["DeviceName"]);
                    if (string.IsNullOrWhiteSpace(dn))
                        continue;
                    var line =
                        $"{dn} | {Str(mo["Manufacturer"])} | v{Str(mo["DriverVersion"])} | {MgmtDate(mo["DriverDate"])} | {Str(mo["InfName"])}";
                    rows.Add((line, mo["DriverDate"]?.ToString()));
                }
            }

            foreach (var line in rows.OrderByDescending(r => r.sortKey ?? "").Take(MaxSignedDriversPerClass).Select(r => r.line))
                sb.AppendLine(line);

            if (rows.Count == 0)
                sb.AppendLine("(no rows returned for this filter)");
            else if (rows.Count > MaxSignedDriversPerClass)
                sb.AppendLine($"... ({rows.Count - MaxSignedDriversPerClass} additional rows omitted)");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_PnPSignedDriver SYSTEM query failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private static void AppendDiskDrives(StringBuilder sb)
    {
        sb.AppendLine("--- Disk drives ---");
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Model, Size, InterfaceType, MediaType, SerialNumber FROM Win32_DiskDrive");
            using var results = searcher.Get();
            var n = 0;
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    n++;
                    var size = mo["Size"];
                    var sizeStr = size is ulong su ? $"{su} bytes ({BytesToGiB(su):F2} GiB)" : Str(size);
                    sb.AppendLine($"[Disk {n}] Model: {Str(mo["Model"])}");
                    sb.AppendLine($"  Size: {sizeStr}");
                    sb.AppendLine($"  InterfaceType: {Str(mo["InterfaceType"])}  MediaType: {Str(mo["MediaType"])}");
                    sb.AppendLine($"  SerialNumber: {Str(mo["SerialNumber"])}");
                }
            }

            if (n == 0)
                sb.AppendLine("(no rows returned)");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_DiskDrive query failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private static void AppendSignedDriversByClass(StringBuilder sb, string deviceClass, string title)
    {
        sb.AppendLine($"--- {title} (Win32_PnPSignedDriver, DeviceClass={deviceClass}, max {MaxSignedDriversPerClass} rows) ---");
        try
        {
            var escaped = deviceClass.Replace("\\", "\\\\").Replace("'", "\\'");
            var wql =
                $"SELECT DeviceName, DriverVersion, DriverDate, Manufacturer, InfName FROM Win32_PnPSignedDriver WHERE DeviceClass = '{escaped}'";
            using var searcher = new ManagementObjectSearcher(wql);
            using var results = searcher.Get();
            var rows = new List<(string line, string? sortKey)>();
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    var dn = Str(mo["DeviceName"]);
                    if (string.IsNullOrWhiteSpace(dn))
                        continue;
                    var line =
                        $"{dn} | {Str(mo["Manufacturer"])} | v{Str(mo["DriverVersion"])} | {MgmtDate(mo["DriverDate"])} | {Str(mo["InfName"])}";
                    rows.Add((line, mo["DriverDate"]?.ToString()));
                }
            }

            foreach (var line in rows.OrderByDescending(r => r.sortKey ?? "").Take(MaxSignedDriversPerClass).Select(r => r.line))
                sb.AppendLine(line);

            if (rows.Count == 0)
                sb.AppendLine("(no rows returned)");
            else if (rows.Count > MaxSignedDriversPerClass)
                sb.AppendLine($"... ({rows.Count - MaxSignedDriversPerClass} additional rows omitted)");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_PnPSignedDriver query failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private static string Str(object? v)
    {
        if (v is null)
            return "(null)";
        var s = Convert.ToString(v, CultureInfo.InvariantCulture);
        return string.IsNullOrWhiteSpace(s) ? "(empty)" : s.Trim();
    }

    private static string MgmtDate(object? v)
    {
        if (v is null)
            return "(null)";
        try
        {
            if (v is string s && !string.IsNullOrWhiteSpace(s))
                return ManagementDateTimeConverter.ToDateTime(s).ToString("O", CultureInfo.InvariantCulture);
        }
        catch
        {
            return Str(v);
        }

        return Str(v);
    }

    private static double BytesToGiB(ulong bytes) => bytes / (1024.0 * 1024.0 * 1024.0);

    private static void AppendRecentHotfixes(StringBuilder sb)
    {
        sb.AppendLine("--- Recent hotfixes (Win32_QuickFixEngineering, partial WMI list) ---");
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT HotFixID, Description, InstalledOn FROM Win32_QuickFixEngineering");
            using var results = searcher.Get();
            var rows = new List<(string line, string? sortKey)>();
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    var id = Str(mo["HotFixID"]);
                    if (string.IsNullOrWhiteSpace(id))
                        continue;
                    var line = $"{id} | {Str(mo["Description"])} | InstalledOn: {Str(mo["InstalledOn"])}";
                    rows.Add((line, mo["InstalledOn"]?.ToString()));
                }
            }

            foreach (var line in rows.OrderByDescending(r => r.sortKey ?? "").Take(12).Select(r => r.line))
                sb.AppendLine(line);

            if (rows.Count == 0)
                sb.AppendLine("(no rows returned)");
            else if (rows.Count > 12)
                sb.AppendLine($"... ({rows.Count - 12} additional rows omitted)");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_QuickFixEngineering query failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private static void AppendCrashCorrelation(StringBuilder sb, DateTime dumpLastWriteUtc, DateTime? debugSessionTimeUtc)
    {
        sb.AppendLine("--- Crash time correlation ---");
        sb.AppendLine($"Dump file last write (UTC): {dumpLastWriteUtc:O}");
        if (debugSessionTimeUtc is not null)
            sb.AppendLine($"cdb \"Debug session time\" parsed (UTC): {debugSessionTimeUtc:O}");
        else
            sb.AppendLine("cdb \"Debug session time\" parsed (UTC): (not found in log — using dump timestamp for event window)");

        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT LastBootUpTime FROM Win32_OperatingSystem");
            using var results = searcher.Get();
            foreach (ManagementObject mo in results)
            {
                using (mo)
                {
                    var boot = MgmtDateUtc(mo["LastBootUpTime"]);
                    if (boot is not null)
                    {
                        sb.AppendLine($"Last boot (UTC): {boot:O}");
                        var anchor = debugSessionTimeUtc ?? dumpLastWriteUtc;
                        sb.AppendLine($"Approx. uptime at anchor: {(anchor - boot.Value):g}");
                    }
                    else
                    {
                        sb.AppendLine("Last boot (UTC): (could not parse)");
                    }
                }

                break;
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(Win32_OperatingSystem LastBootUpTime query failed: {ex.Message})");
        }

        sb.AppendLine();
    }

    private static DateTime? MgmtDateUtc(object? v)
    {
        if (v is null)
            return null;
        try
        {
            if (v is string s && !string.IsNullOrWhiteSpace(s))
                return ManagementDateTimeConverter.ToDateTime(s).ToUniversalTime();
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static string MemoryTypeName(object? code)
    {
        if (code is null)
            return "(null)";
        var n = Convert.ToInt32(code, CultureInfo.InvariantCulture);
        return n switch
        {
            0 => "Unknown",
            1 => "Other",
            2 => "DRAM",
            3 => "Synchronous DRAM",
            4 => "Cache DRAM",
            5 => "EDO",
            6 => "EDRAM",
            7 => "VRAM",
            8 => "SRAM",
            9 => "RAM",
            10 => "ROM",
            11 => "Flash",
            12 => "EEPROM",
            13 => "FEPROM",
            14 => "EPROM",
            15 => "CDRAM",
            16 => "3DRAM",
            17 => "SDRAM",
            18 => "SGRAM",
            19 => "RDRAM",
            20 => "DDR",
            21 => "DDR2",
            22 => "DDR2 FB-DIMM",
            24 => "DDR3",
            25 => "FBD2",
            26 => "DDR4",
            34 => "DDR5",
            _ => $"Type code {n}",
        };
    }
}
