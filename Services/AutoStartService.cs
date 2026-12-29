using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace GeminiCatPet.Services;

public static class AutoStartService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppValueName = "GeminiCatPet";

    public static string GetExecutablePath()
    {
        string? exe = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(exe) && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return exe;
        }
        return Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
    }

    public static string GetRegisteredPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var val = key?.GetValue(AppValueName) as string;
            if (string.IsNullOrWhiteSpace(val)) return string.Empty;
            return val.Trim().Trim('"');
        }
        catch
        {
            return string.Empty;
        }
    }

    public static bool IsEnabled()
    {
        return !string.IsNullOrWhiteSpace(GetRegisteredPath());
    }

    private static bool IsTemporaryPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        string lower = path.ToLowerInvariant();
        if (lower.Contains("\\smoke-") || lower.Contains("/smoke-")) return true;
        string tempDir = Path.GetTempPath().ToLowerInvariant();
        return !string.IsNullOrWhiteSpace(tempDir) && lower.StartsWith(tempDir, StringComparison.Ordinal);
    }

    /// <summary>
    /// If Windows auto-start is enabled in the registry but still points to an older version's exe path,
    /// automatically updates it to the currently running latest exe path.
    /// </summary>
    public static bool SyncCurrentPathIfEnabled()
    {
        string registered = GetRegisteredPath();
        if (string.IsNullOrWhiteSpace(registered))
        {
            return false;
        }

        string currentExe = GetExecutablePath();
        if (IsTemporaryPath(currentExe))
        {
            return true;
        }

        if (!string.Equals(registered, currentExe, StringComparison.OrdinalIgnoreCase))
        {
            SetEnabled(true);
        }
        return true;
    }

    public static (bool ok, string message) SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (key == null)
            {
                return (false, "无法打开 Windows 启动项注册表键");
            }

            if (enabled)
            {
                string exePath = GetExecutablePath();
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    return (false, "无法定位程序可执行文件路径");
                }
                key.SetValue(AppValueName, $"\"{exePath}\"");
                return (true, "已开启开机自启（指向当前最新版本）");
            }
            else
            {
                if (key.GetValue(AppValueName) != null)
                {
                    key.DeleteValue(AppValueName, throwOnMissingValue: false);
                }
                return (true, "已关闭开机自启");
            }
        }
        catch (Exception ex)
        {
            return (false, $"修改开机自启失败：{ex.Message}");
        }
    }
}
