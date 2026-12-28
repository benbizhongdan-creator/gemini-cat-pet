using System;
using System.Diagnostics;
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

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var val = key?.GetValue(AppValueName) as string;
            return !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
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
                return (true, "已开启开机自启");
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
