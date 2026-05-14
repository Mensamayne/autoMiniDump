using System.Diagnostics;

namespace AutoMiniDump;

internal static class WindowsShell
{
    public static void CopyPathToClipboard(string path)
    {
        try
        {
            using var clip = Process.Start(new ProcessStartInfo
            {
                FileName = "clip.exe",
                UseShellExecute = false,
                RedirectStandardInput = true,
                CreateNoWindow = true,
            });
            if (clip is null)
                return;
            clip.StandardInput.Write(path);
            clip.StandardInput.Close();
            clip.WaitForExit(10_000);
        }
        catch
        {
            // clipboard is optional
        }
    }

    public static void RevealInExplorer(string filePath)
    {
        try
        {
            var escaped = filePath.Replace("\"", "\\\"");
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "/select,\"" + escaped + "\"",
                UseShellExecute = true,
            });
        }
        catch
        {
            // ignore
        }
    }
}
