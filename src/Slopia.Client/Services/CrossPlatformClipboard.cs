using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Slopia.Client.Services;

/// <summary>
/// Área de transferência cross-platform (Windows, Linux Wayland/X11 e macOS) sem P/Invoke Win32.
/// Mantém também um buffer interno para garantir Ctrl+C / Ctrl+V / Ctrl+X mesmo sem utilitário do SO.
/// </summary>
public static class CrossPlatformClipboard
{
    private static string _fallbackBuffer = string.Empty;

    public static void SetText(string text)
    {
        var safe = text ?? string.Empty;
        _fallbackBuffer = safe;

        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                if (TryWriteProcess("clip.exe", "", safe))
                    return;
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                if (TryWriteProcess("wl-copy", "", safe)) return;
                if (TryWriteProcess("xclip", "-selection clipboard", safe)) return;
                if (TryWriteProcess("xsel", "--clipboard --input", safe)) return;
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                TryWriteProcess("pbcopy", "", safe);
            }
        }
        catch
        {
            // Mantém o buffer interno como fallback silencioso
        }
    }

    public static string GetText()
    {
        try
        {
            string? osText = null;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                osText = TryReadProcess("powershell.exe", "-NoProfile -NonInteractive -Command Get-Clipboard");
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                osText = TryReadProcess("wl-paste", "--no-newline")
                    ?? TryReadProcess("xclip", "-selection clipboard -o")
                    ?? TryReadProcess("xsel", "--clipboard --output");
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                osText = TryReadProcess("pbpaste", "");
            }

            if (!string.IsNullOrEmpty(osText))
            {
                var cleaned = osText.Replace("\r", string.Empty).Replace("\n", " ").Trim();
                if (!string.IsNullOrEmpty(cleaned))
                {
                    _fallbackBuffer = cleaned;
                    return cleaned;
                }
            }
        }
        catch
        {
            // Usa fallback interno
        }

        return _fallbackBuffer;
    }

    private static bool TryWriteProcess(string fileName, string args, string stdinText)
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = args,
                    RedirectStandardInput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            if (!proc.Start())
                return false;

            proc.StandardInput.Write(stdinText);
            proc.StandardInput.Close();
            return proc.WaitForExit(1200) && proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static string? TryReadProcess(string fileName, string args)
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = args,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            if (!proc.Start())
                return null;

            var output = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(1200) || proc.ExitCode != 0)
                return null;
            return output;
        }
        catch
        {
            return null;
        }
    }
}
