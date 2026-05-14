# AutoMiniDump — dokumentacja techniczna

Console tool (**.NET 8**, `windows` TFM) for a quick report from the **latest BSOD dump**: it picks the newest file under `%SystemRoot%\Minidump`, and if none exist it tries `%SystemRoot%\MEMORY.DMP` (with a size limit). Analysis runs via **cdb.exe** with `!analyze -v` and Microsoft’s public symbol server.

Each saved report includes a **system snapshot** (WMI/registry): OS build, CPU/RAM/GPU/disk/BIOS/board details, key signed drivers, recent hotfixes (partial WMI list), crash-time correlation (dump timestamp vs last boot), and clock fields where Windows exposes them — with an explicit note that **BIOS OC/XMP is often not visible** through these APIs.

Optional sections (see flags below): **Event Log** slice (System + Application, Error/Critical) around the crash anchor, **comparison vs the previous** `BSOD_*.txt` report, **stack highlights** (heuristic `Module!` counts from stack-like lines), a second **cdb** pass (`lmvm`, and optionally `!vm 1` on full dumps), and a companion **`.json`** file when `--json` is used.

## Requirements

- Windows 10 or 11 (x64 or ARM64 — matching `cdb` is used when installed).
- **Debugging Tools for Windows** (`cdb.exe`), usually from the [Windows SDK](https://developer.microsoft.com/windows/downloads/windows-sdk/). The app **does not bundle** `cdb` (Microsoft license). **By default**, if `cdb` is missing, **winget** installs the Windows SDK (large package, **UAC** may appear). Disable with **`--no-bootstrap`** (common in enterprise).
- Optionally **`--ask-bootstrap`** or **`AUTOMINIDUMP_ASK_BOOTSTRAP=1`** — prompt **[Y/n]** before winget (interactive console only). **`--yes` / `-y`** forces non-interactive mode and **clears** that prompt (e.g. when env enables ask but a script must continue).
- **winget** (App Installer) for automatic SDK install; without winget the SDK download page is opened.
- Internet on first analysis (symbols download into `%LocalAppData%\AutoMiniDump\SymCache`).
- **UAC on startup:** the embedded **manifest** (`requireAdministrator`) makes Windows **prompt for elevation** when starting the exe so dumps under `C:\Windows\...` can be read without manually choosing “Run as administrator”. If the process still starts unelevated, **UAC relaunch** is attempted when the dump cannot be read.

### What a non-expert sees

- At the end (and in the report file) a **short summary** extracted from `!analyze`: bugcheck code, **Probably caused by**, etc., when present in the log.
- Optional **Event Log** context (localized messages may match your Windows display language).
- Optional **comparison** with fields from the last saved `BSOD_*.txt` in the same reports folder.
- The full WinDbg technical log remains in the same `.txt` file; optional **extra cdb output** (`lmvm` / `!vm`) is appended when enabled.

## Build (single-file exe)

From the `AutoMiniDump` directory:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Output: `AutoMiniDump\bin\Release\net8.0-windows10.0.17763.0\win-x64\publish\AutoMiniDump.exe` (exact path may vary slightly with SDK).

Publish profile: [AutoMiniDump/Properties/PublishProfiles/FolderWinX64.pubxml](AutoMiniDump/Properties/PublishProfiles/FolderWinX64.pubxml):

```powershell
dotnet publish AutoMiniDump\AutoMiniDump.csproj -p:PublishProfile=FolderWinX64
```

## Usage

```powershell
AutoMiniDump.exe
```

Reports go under **Documents\BSODReports** in your user profile (a `.txt` with header, optional **Event Log** section, **system snapshot**, optional **vs previous report**, short summary, optional **stack highlights**, full `!analyze` log, and optional **extra debugger** block). By default the report path is copied to the **clipboard** and **File Explorer** opens with that file selected.

With **`--json`**, a **`.json`** file is written next to the `.txt` containing structured fields (including **full dump paths**). Treat that JSON like any other diagnostic artifact before sharing it externally.

On each run, the latest **minidump** is also copied to **`Documents\BSODReports\LastCrash\`** (same file name + **`source.txt`** with the original path and metadata) so **Cursor and a normal console** can read the `.dmp` **without** Administrator rights to `C:\Windows\Minidump`. A full **MEMORY.DMP** larger than **256 MB** is not copied (too large).

### Options

| Option | Description |
|--------|-------------|
| `--dump "path"` | Force a specific `.dmp` |
| `--max-full-gb N` | Max `MEMORY.DMP` size in GB (default **16**); larger files are skipped unless `--force` |
| `--force` | Skip the size limit for full dumps |
| `--no-clip` | Do not copy the report path to the clipboard |
| `--no-explorer` | Do not open Explorer |
| `--no-bootstrap` | Do not run winget; you must have `cdb` |
| `--ask-bootstrap` | Before winget: prompt [Y/n] (interactive console) |
| `--yes`, `-y` | Force automatic winget; ignore env / `--ask-bootstrap` prompt |
| `--json` | Also write a machine-readable `.json` next to the `.txt` (**includes paths**) |
| `--deep` | After `!analyze`, run **`lmvm`** on the module parsed from *Probably caused by* (extra time) |
| `--deep-vm` | With `--deep` on **full memory** dumps, also run **`!vm 1`** (can be slow / verbose) |
| `--no-events` | Skip the Event Log correlation section |
| `--event-minutes N` | Event log time window **±N minutes** around the crash anchor (default **30**) |
| `-h`, `--help` | Help |

### If `cdb.exe` is not detected

Set **`AUTOMINIDUMP_CDB`** to the full path of `cdb.exe` (e.g. after installing the SDK under `Windows Kits\10\Debuggers\x64\`).

## Unit tests

```powershell
dotnet test .\AutoMiniDump.Tests\AutoMiniDump.Tests.csproj -c Release
```

The test project targets **.NET 10** by default so `dotnet test` can run on machines that only have the latest runtime installed; the **app** itself remains **.NET 8**.

## Notes

- A full **MEMORY.DMP** can be very large; analysis may take a long time (in-tool timeout: about **2 hours** for `!analyze`; the optional **`!vm 1`** path uses a separate long timeout).
- The tool **does not ship** `cdb.exe` — it locates it and **by default** tries to install the SDK via **winget**, unless `--no-bootstrap` / manual **`AUTOMINIDUMP_CDB`** is used.
- When a user-accessible **minidump copy** exists under `Documents\BSODReports\LastCrash\`, `cdb` analyzes that path so analysis stays consistent with the on-screen “copy” message.
