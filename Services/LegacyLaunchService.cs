using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Sigil.Models;

namespace Sigil.Services;

public sealed class LegacyLaunchService
{
    private readonly ProxInjectService _proxInject = new();

    public async Task LaunchAsync(
        AppSettings settings,
        AccountProfile account,
        ProxyConfig? proxy,
        Action<string>? log)
    {
        var exePath = settings.Rs3ClientPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            throw new FileNotFoundException("RS3 client not found.", exePath);

        var password = CredentialManager.ReadSecret($"sigil:legacy:{account.AccountId}");
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("No password stored for this account. Remove and re-add it.");

        var startInfo = new ProcessStartInfo
        {
            FileName = exePath,
            WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty,
            UseShellExecute = false
        };

        var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start game process.");

        if (proxy is { Enabled: true } && !string.IsNullOrWhiteSpace(proxy.Host) && ProxInjectService.IsInstalled)
        {
            try
            {
                await Task.Delay(2000).ConfigureAwait(false);
                await _proxInject.InjectAsync(process.Id, proxy, log).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                log?.Invoke($"Proxy injection warning: {ex.Message}");
            }
        }
        else if (proxy is { Enabled: true } && !ProxInjectService.IsInstalled)
        {
            log?.Invoke("Proxy configured but ProxInject not installed. Game traffic will NOT be proxied.");
        }

        var delaySec = Math.Max(1, settings.LegacyLoginDelaySeconds);
        log?.Invoke($"Waiting {delaySec}s for login screen to appear...");
        await Task.Delay(delaySec * 1000).ConfigureAwait(false);

        await FocusAndTypeCredentialsAsync(process, account.LegacyUsername ?? string.Empty, password, log)
            .ConfigureAwait(false);
    }

    private static async Task FocusAndTypeCredentialsAsync(
        Process process,
        string username,
        string password,
        Action<string>? log)
    {
        // rs2client.exe spawns the real game as a child — find it by window title
        var hwnd = FindRuneScapeWindow();

        // Fallback: check the launched process's own handle
        if (hwnd == IntPtr.Zero)
        {
            process.Refresh();
            hwnd = process.MainWindowHandle;
        }

        if (hwnd == IntPtr.Zero)
        {
            log?.Invoke("Warning: game window not found — credentials not typed.");
            return;
        }

        ShowWindow(hwnd, 9); // SW_RESTORE
        SetForegroundWindow(hwnd);
        await Task.Delay(400).ConfigureAwait(false);

        TypeString(username);
        await Task.Delay(120).ConfigureAwait(false);
        TypeVirtualKey(0x09); // VK_TAB
        await Task.Delay(120).ConfigureAwait(false);
        TypeString(password);
        await Task.Delay(120).ConfigureAwait(false);
        TypeVirtualKey(0x0D); // VK_RETURN

        log?.Invoke("Credentials submitted.");
    }

    private static IntPtr FindRuneScapeWindow()
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd))
                return true;
            var sb = new System.Text.StringBuilder(256);
            GetWindowText(hwnd, sb, sb.Capacity);
            var title = sb.ToString();
            if (title.Contains("RuneScape", StringComparison.OrdinalIgnoreCase))
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static void TypeString(string text)
    {
        var inputs = new List<INPUT>(text.Length * 2);
        foreach (char c in text)
        {
            inputs.Add(MakeUnicodeInput(c, 0));
            inputs.Add(MakeUnicodeInput(c, KEYEVENTF_KEYUP | KEYEVENTF_UNICODE));
        }
        if (inputs.Count > 0)
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    private static void TypeVirtualKey(ushort vk)
    {
        var inputs = new[]
        {
            MakeVkInput(vk, 0),
            MakeVkInput(vk, KEYEVENTF_KEYUP)
        };
        SendInput(2, inputs, Marshal.SizeOf<INPUT>());
    }

    private static INPUT MakeUnicodeInput(char c, uint flags)
    {
        var input = new INPUT { type = INPUT_KEYBOARD };
        input.u.ki.wVk = 0;
        input.u.ki.wScan = c;
        input.u.ki.dwFlags = flags | KEYEVENTF_UNICODE;
        return input;
    }

    private static INPUT MakeVkInput(ushort vk, uint flags)
    {
        var input = new INPUT { type = INPUT_KEYBOARD };
        input.u.ki.wVk = vk;
        input.u.ki.wScan = 0;
        input.u.ki.dwFlags = flags;
        return input;
    }

    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_UNICODE = 0x0004;

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx, dy, mouseData, dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }
}
