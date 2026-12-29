using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using Microsoft.Win32;

namespace GeminiCatPet.Services;

public enum EverythingSortMode
{
    DateModifiedDesc = 14, // EVERYTHING_IPC_SORT_DATE_MODIFIED_DESCENDING
    NameAsc = 1,           // EVERYTHING_IPC_SORT_NAME_ASCENDING
    SizeDesc = 6           // EVERYTHING_IPC_SORT_SIZE_DESCENDING
}

public sealed class EverythingSearchItem
{
    public string Name { get; init; } = string.Empty;
    public string DirectoryPath { get; init; } = string.Empty;
    public string FullPath => string.IsNullOrEmpty(DirectoryPath)
        ? Name
        : Path.Combine(DirectoryPath, Name);
    public bool IsFolder { get; init; }
    public long SizeBytes { get; init; } = -1;
    public DateTime? ModifiedTime { get; init; }

    public string IconGlyph => IsFolder ? "📁" : GetFileIconGlyph(Name);

    public string DisplaySize => IsFolder
        ? "文件夹"
        : (SizeBytes < 0 ? "" : FormatBytes(SizeBytes));

    public string DisplayModified => ModifiedTime.HasValue
        ? ModifiedTime.Value.ToString("yyyy-MM-dd HH:mm")
        : string.Empty;

    public string MetaSummary
    {
        get
        {
            if (!string.IsNullOrEmpty(DisplaySize) && !string.IsNullOrEmpty(DisplayModified))
                return $"{DisplaySize}  ·  {DisplayModified}";
            return !string.IsNullOrEmpty(DisplaySize) ? DisplaySize : DisplayModified;
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:F1} KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:F1} MB";
        return $"{mb / 1024.0:F2} GB";
    }

    private static string GetFileIconGlyph(string fileName)
    {
        string ext = Path.GetExtension(fileName).ToLowerInvariant();
        return ext switch
        {
            ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" or ".svg" or ".ico" or ".psd" => "🖼",
            ".mp4" or ".mkv" or ".avi" or ".mov" or ".flv" or ".wmv" or ".webm" => "🎬",
            ".mp3" or ".wav" or ".flac" or ".aac" or ".ogg" or ".m4a" => "🎵",
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" => "📦",
            ".pdf" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".txt" or ".md" => "📄",
            ".cs" or ".py" or ".js" or ".ts" or ".json" or ".xml" or ".xaml" or ".html" or ".css" or ".cpp" or ".h" or ".java" or ".go" or ".rs" => "💻",
            ".exe" or ".msi" or ".bat" or ".cmd" or ".ps1" or ".lnk" => "⚙",
            _ => "📃"
        };
    }
}

public sealed class EverythingQueryResult
{
    public bool Success { get; init; }
    public bool EverythingNotRunning { get; init; }
    public uint TotalCount { get; init; }
    public long ElapsedMs { get; init; }
    public string StatusMessage { get; init; } = string.Empty;
    public List<EverythingSearchItem> Items { get; init; } = new();
}

/// <summary>
/// Pure-C# official Voidtools Everything WM_COPYDATA IPC client (supports Everything 1.4 & 1.5a,
/// v2 QUERY2W + v1 QUERYW fallback) paired with a 100% non-blocking anti-freeze file/folder launcher.
/// </summary>
public sealed class EverythingService : IDisposable
{
    private const int WM_COPYDATA = 0x004A;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private const uint MSGFLT_ALLOW = 1;

    // Official Voidtools everything_ipc.h constants
    private const uint EVERYTHING_IPC_COPYDATAQUERYW = 2;
    private const uint EVERYTHING_IPC_COPYDATA_QUERY2W = 18;
    private const uint EVERYTHING_IPC_FOLDER = 0x00000002;
    private const uint EVERYTHING_IPC_DRIVE = 0x00000004;

    private const uint EVERYTHING_IPC_QUERY2_REQUEST_NAME = 0x00000001;
    private const uint EVERYTHING_IPC_QUERY2_REQUEST_PATH = 0x00000002;
    private const uint EVERYTHING_IPC_QUERY2_REQUEST_FULL_PATH_AND_NAME = 0x00000004;
    private const uint EVERYTHING_IPC_QUERY2_REQUEST_EXTENSION = 0x00000008;
    private const uint EVERYTHING_IPC_QUERY2_REQUEST_SIZE = 0x00000010;
    private const uint EVERYTHING_IPC_QUERY2_REQUEST_DATE_CREATED = 0x00000020;
    private const uint EVERYTHING_IPC_QUERY2_REQUEST_DATE_MODIFIED = 0x00000040;

    private const uint REPLY_ID_V2 = 0x45565402;
    private const uint REPLY_ID_V1 = 0x45565401;

    private static readonly string[] EverythingWindowClasses =
    {
        "EVERYTHING_TASKBAR_NOTIFICATION",
        "EVERYTHING_TASKBAR_NOTIFICATION_(1.5a)"
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT
    {
        public IntPtr dwData;
        public int cbData;
        public IntPtr lpData;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint Msg,
        IntPtr wParam,
        ref COPYDATASTRUCT lParam,
        uint fuFlags,
        uint uTimeout,
        out IntPtr lpdwResult);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ChangeWindowMessageFilterEx(
        IntPtr hWnd,
        uint message,
        uint action,
        IntPtr pChangeFilterStruct);

    // Dedicated hidden message receiver on WPF UI thread (fast & thread-safe with WM_COPYDATA)
    private HwndSource? _receiverSource;
    private List<EverythingSearchItem>? _pendingItems;
    private uint _pendingTotalCount;
    private bool _pendingReceived;

    private void EnsureReceiver()
    {
        if (_receiverSource != null && !_receiverSource.IsDisposed) return;

        var parameters = new HwndSourceParameters("GeminiCatPet_EverythingReceiver")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _receiverSource = new HwndSource(parameters);
        _receiverSource.AddHook(WndProc);
        try
        {
            // Allow WM_COPYDATA reply even if Everything is running elevated as Administrator!
            ChangeWindowMessageFilterEx(_receiverSource.Handle, WM_COPYDATA, MSGFLT_ALLOW, IntPtr.Zero);
        }
        catch
        {
            // Best-effort on older Windows
        }
    }

    public static IntPtr FindEverythingWindow()
    {
        foreach (string cls in EverythingWindowClasses)
        {
            IntPtr h = FindWindow(cls, null);
            if (h != IntPtr.Zero) return h;
        }
        return IntPtr.Zero;
    }

    public static bool IsEverythingRunning() => FindEverythingWindow() != IntPtr.Zero;

    /// <summary>
    /// Executes an instant IPC query against the running Everything instance.
    /// Must be called on the WPF UI thread so the hidden HwndSource receives the synchronous WM_COPYDATA reply immediately.
    /// Protected by a 1500ms SendMessageTimeout so even a busy Everything instance can never freeze the pet!
    /// </summary>
    public EverythingQueryResult Query(
        string searchText,
        int maxResults = 80,
        EverythingSortMode sortMode = EverythingSortMode.DateModifiedDesc)
    {
        var sw = Stopwatch.StartNew();
        IntPtr everythingHwnd = FindEverythingWindow();
        if (everythingHwnd == IntPtr.Zero)
        {
            return new EverythingQueryResult
            {
                Success = false,
                EverythingNotRunning = true,
                ElapsedMs = sw.ElapsedMilliseconds,
                StatusMessage = "未检测到正在运行的 Everything（请先启动 Everything，或点击右上角按钮一键启动）"
            };
        }

        EnsureReceiver();
        if (_receiverSource == null || _receiverSource.Handle == IntPtr.Zero)
        {
            return new EverythingQueryResult
            {
                Success = false,
                StatusMessage = "无法创建本地 IPC 接收句柄"
            };
        }

        string query = searchText ?? string.Empty;
        uint clampedMax = (uint)Math.Clamp(maxResults, 10, 200);

        // 1. Try modern IPC v2 (QUERY2W = 18): supports sort order + size + date modified!
        if (TrySendQueryV2(everythingHwnd, _receiverSource.Handle, query, clampedMax, sortMode, out var items, out uint total))
        {
            sw.Stop();
            return new EverythingQueryResult
            {
                Success = true,
                TotalCount = total,
                ElapsedMs = sw.ElapsedMilliseconds,
                Items = items,
                StatusMessage = total > items.Count
                    ? $"共找到 {total:N0} 项（已显示前 {items.Count} 项 · {sw.ElapsedMilliseconds} ms）"
                    : $"共找到 {total:N0} 项（{sw.ElapsedMilliseconds} ms）"
            };
        }

        // 2. Fallback to IPC v1 (QUERYW = 2) for legacy Everything 1.3/early 1.4 builds
        if (TrySendQueryV1(everythingHwnd, _receiverSource.Handle, query, clampedMax, out items, out total))
        {
            sw.Stop();
            return new EverythingQueryResult
            {
                Success = true,
                TotalCount = total,
                ElapsedMs = sw.ElapsedMilliseconds,
                Items = items,
                StatusMessage = total > items.Count
                    ? $"共找到 {total:N0} 项（已显示前 {items.Count} 项 · {sw.ElapsedMilliseconds} ms）"
                    : $"共找到 {total:N0} 项（{sw.ElapsedMilliseconds} ms）"
            };
        }

        sw.Stop();
        return new EverythingQueryResult
        {
            Success = false,
            ElapsedMs = sw.ElapsedMilliseconds,
            StatusMessage = "Everything 响应超时或暂未就绪（可能正在重建索引，或正以管理员权限运行）"
        };
    }

    private bool TrySendQueryV2(
        IntPtr everythingHwnd,
        IntPtr replyHwnd,
        string query,
        uint maxResults,
        EverythingSortMode sortMode,
        out List<EverythingSearchItem> items,
        out uint totalCount)
    {
        items = new List<EverythingSearchItem>();
        totalCount = 0;

        byte[] strBytes = Encoding.Unicode.GetBytes(query + "\0");
        const int headerSize = 7 * sizeof(uint); // 28 bytes
        int totalSize = headerSize + strBytes.Length;

        uint requestFlags =
            EVERYTHING_IPC_QUERY2_REQUEST_NAME |
            EVERYTHING_IPC_QUERY2_REQUEST_PATH |
            EVERYTHING_IPC_QUERY2_REQUEST_SIZE |
            EVERYTHING_IPC_QUERY2_REQUEST_DATE_MODIFIED;

        byte[] payload = new byte[totalSize];
        using (var ms = new MemoryStream(payload))
        using (var bw = new BinaryWriter(ms))
        {
            bw.Write((uint)replyHwnd.ToInt64());
            bw.Write(REPLY_ID_V2);
            bw.Write(0u); // search_flags
            bw.Write(0u); // offset
            bw.Write(maxResults);
            bw.Write(requestFlags);
            bw.Write((uint)sortMode);
            bw.Write(strBytes);
        }

        return SendIpcAndReceive(everythingHwnd, replyHwnd, EVERYTHING_IPC_COPYDATA_QUERY2W, payload, out items, out totalCount);
    }

    private bool TrySendQueryV1(
        IntPtr everythingHwnd,
        IntPtr replyHwnd,
        string query,
        uint maxResults,
        out List<EverythingSearchItem> items,
        out uint totalCount)
    {
        items = new List<EverythingSearchItem>();
        totalCount = 0;

        byte[] strBytes = Encoding.Unicode.GetBytes(query + "\0");
        const int headerSize = 5 * sizeof(uint); // 20 bytes
        int totalSize = headerSize + strBytes.Length;

        byte[] payload = new byte[totalSize];
        using (var ms = new MemoryStream(payload))
        using (var bw = new BinaryWriter(ms))
        {
            bw.Write((uint)replyHwnd.ToInt64());
            bw.Write(REPLY_ID_V1);
            bw.Write(0u); // search_flags
            bw.Write(0u); // offset
            bw.Write(maxResults);
            bw.Write(strBytes);
        }

        return SendIpcAndReceive(everythingHwnd, replyHwnd, EVERYTHING_IPC_COPYDATAQUERYW, payload, out items, out totalCount);
    }

    private bool SendIpcAndReceive(
        IntPtr everythingHwnd,
        IntPtr replyHwnd,
        uint copyDataId,
        byte[] payload,
        out List<EverythingSearchItem> items,
        out uint totalCount)
    {
        items = new List<EverythingSearchItem>();
        totalCount = 0;

        _pendingItems = null;
        _pendingTotalCount = 0;
        _pendingReceived = false;

        IntPtr buf = Marshal.AllocHGlobal(payload.Length);
        try
        {
            Marshal.Copy(payload, 0, buf, payload.Length);
            var cds = new COPYDATASTRUCT
            {
                dwData = (IntPtr)copyDataId,
                cbData = payload.Length,
                lpData = buf
            };

            IntPtr sent = SendMessageTimeout(
                everythingHwnd,
                WM_COPYDATA,
                replyHwnd,
                ref cds,
                SMTO_ABORTIFHUNG,
                1500,
                out IntPtr result);

            if (sent != IntPtr.Zero && result != IntPtr.Zero && _pendingReceived && _pendingItems != null)
            {
                items = _pendingItems;
                totalCount = _pendingTotalCount;
                return true;
            }
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
            _pendingItems = null;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_COPYDATA && lParam != IntPtr.Zero)
        {
            var cds = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);
            uint replyId = (uint)cds.dwData.ToInt64();

            if (replyId == REPLY_ID_V2 && cds.lpData != IntPtr.Zero && cds.cbData >= 20)
            {
                byte[] raw = new byte[cds.cbData];
                Marshal.Copy(cds.lpData, raw, 0, cds.cbData);
                (_pendingItems, _pendingTotalCount) = ParseListV2(raw);
                _pendingReceived = true;
                handled = true;
                return (IntPtr)1;
            }
            if (replyId == REPLY_ID_V1 && cds.lpData != IntPtr.Zero && cds.cbData >= 28)
            {
                byte[] raw = new byte[cds.cbData];
                Marshal.Copy(cds.lpData, raw, 0, cds.cbData);
                (_pendingItems, _pendingTotalCount) = ParseListV1(raw);
                _pendingReceived = true;
                handled = true;
                return (IntPtr)1;
            }
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Safe, bounds-checked managed parser for EVERYTHING_IPC_LIST2 binary replies.
    /// </summary>
    public static (List<EverythingSearchItem> items, uint totalCount) ParseListV2(byte[] raw)
    {
        var list = new List<EverythingSearchItem>();
        if (raw.Length < 20) return (list, 0);

        uint totItems = BitConverter.ToUInt32(raw, 0);
        uint numItems = BitConverter.ToUInt32(raw, 4);
        // offset at 8..11
        uint reqFlags = BitConverter.ToUInt32(raw, 12);
        // sort_type at 16..19

        int itemTableStart = 20;
        for (uint i = 0; i < numItems; i++)
        {
            int entryPos = itemTableStart + (int)(i * 8);
            if (entryPos + 8 > raw.Length) break;

            uint itemFlags = BitConverter.ToUInt32(raw, entryPos);
            uint dataOffset = BitConverter.ToUInt32(raw, entryPos + 4);
            int cur = (int)dataOffset;
            if (cur < 20 || cur >= raw.Length) continue;

            string name = string.Empty;
            string path = string.Empty;
            long size = -1;
            DateTime? modified = null;

            bool ReadLenPrefixedUnicode(out string value)
            {
                value = string.Empty;
                if (cur + 4 > raw.Length) return false;
                uint charLen = BitConverter.ToUInt32(raw, cur);
                cur += 4;
                long byteLen = (long)(charLen + 1) * 2;
                if (charLen > 32768 || cur + byteLen > raw.Length) return false;
                value = charLen > 0 ? Encoding.Unicode.GetString(raw, cur, (int)(charLen * 2)) : string.Empty;
                cur += (int)byteLen;
                return true;
            }

            if ((reqFlags & EVERYTHING_IPC_QUERY2_REQUEST_NAME) != 0 && !ReadLenPrefixedUnicode(out name)) continue;
            if ((reqFlags & EVERYTHING_IPC_QUERY2_REQUEST_PATH) != 0 && !ReadLenPrefixedUnicode(out path)) continue;
            if ((reqFlags & EVERYTHING_IPC_QUERY2_REQUEST_FULL_PATH_AND_NAME) != 0 && !ReadLenPrefixedUnicode(out _)) continue;
            if ((reqFlags & EVERYTHING_IPC_QUERY2_REQUEST_EXTENSION) != 0 && !ReadLenPrefixedUnicode(out _)) continue;

            if ((reqFlags & EVERYTHING_IPC_QUERY2_REQUEST_SIZE) != 0)
            {
                if (cur + 8 > raw.Length) continue;
                size = BitConverter.ToInt64(raw, cur);
                cur += 8;
            }
            if ((reqFlags & EVERYTHING_IPC_QUERY2_REQUEST_DATE_CREATED) != 0)
            {
                if (cur + 8 > raw.Length) continue;
                cur += 8;
            }
            if ((reqFlags & EVERYTHING_IPC_QUERY2_REQUEST_DATE_MODIFIED) != 0)
            {
                if (cur + 8 > raw.Length) continue;
                long ft = BitConverter.ToInt64(raw, cur);
                cur += 8;
                if (ft > 0 && ft != -1 && ft < DateTime.MaxValue.ToFileTimeUtc())
                {
                    try { modified = DateTime.FromFileTime(ft); } catch { /* ignore invalid ft */ }
                }
            }

            bool isFolder = (itemFlags & (EVERYTHING_IPC_FOLDER | EVERYTHING_IPC_DRIVE)) != 0;
            list.Add(new EverythingSearchItem
            {
                Name = name,
                DirectoryPath = path,
                IsFolder = isFolder,
                SizeBytes = isFolder ? -1 : size,
                ModifiedTime = modified
            });
        }

        return (list, totItems);
    }

    /// <summary>
    /// Safe, bounds-checked managed parser for legacy EVERYTHING_IPC_LISTW (v1) replies.
    /// </summary>
    public static (List<EverythingSearchItem> items, uint totalCount) ParseListV1(byte[] raw)
    {
        var list = new List<EverythingSearchItem>();
        if (raw.Length < 28) return (list, 0);

        uint totItems = BitConverter.ToUInt32(raw, 8);
        uint numItems = BitConverter.ToUInt32(raw, 20);
        int itemTableStart = 28;

        string ReadNullTerminatedUnicode(int offset)
        {
            if (offset < 28 || offset >= raw.Length - 1) return string.Empty;
            int end = offset;
            while (end + 1 < raw.Length)
            {
                if (raw[end] == 0 && raw[end + 1] == 0) break;
                end += 2;
            }
            return end > offset ? Encoding.Unicode.GetString(raw, offset, end - offset) : string.Empty;
        }

        for (uint i = 0; i < numItems; i++)
        {
            int pos = itemTableStart + (int)(i * 12);
            if (pos + 12 > raw.Length) break;

            uint flags = BitConverter.ToUInt32(raw, pos);
            int nameOff = (int)BitConverter.ToUInt32(raw, pos + 4);
            int pathOff = (int)BitConverter.ToUInt32(raw, pos + 8);
            bool isFolder = (flags & (EVERYTHING_IPC_FOLDER | EVERYTHING_IPC_DRIVE)) != 0;

            list.Add(new EverythingSearchItem
            {
                Name = ReadNullTerminatedUnicode(nameOff),
                DirectoryPath = ReadNullTerminatedUnicode(pathOff),
                IsFolder = isFolder
            });
        }

        return (list, totItems);
    }

    // ==================== Everything Executable Discovery & Auto-Launch ====================

    public static string? FindInstalledEverythingExe()
    {
        // 1. Common install directories (including portable/custom drives)
        var candidates = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Everything", "Everything.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Everything 1.5a", "Everything64.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Everything 1.5a", "Everything.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Everything", "Everything.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Everything", "Everything.exe"),
        };

        foreach (string c in candidates)
        {
            if (File.Exists(c)) return c;
        }

        // 2. Standard Windows Uninstall / App Paths registry keys
        string[] regKeys =
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Everything",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Everything",
            @"SOFTWARE\voidtools\Everything"
        };
        foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (string sub in regKeys)
            {
                try
                {
                    using var k = root.OpenSubKey(sub, writable: false);
                    if (k == null) continue;
                    string? loc = k.GetValue("InstallLocation") as string
                        ?? k.GetValue("DisplayIcon") as string
                        ?? k.GetValue("UninstallString") as string;
                    if (string.IsNullOrWhiteSpace(loc)) continue;
                    string clean = loc.Trim().Trim('"');
                    int comma = clean.IndexOf(',');
                    if (comma > 0) clean = clean[..comma];
                    if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(clean))
                    {
                        string? dir = Path.GetDirectoryName(clean);
                        if (!string.IsNullOrEmpty(dir))
                        {
                            string exe = Path.Combine(dir, "Everything.exe");
                            if (File.Exists(exe)) return exe;
                            string exe64 = Path.Combine(dir, "Everything64.exe");
                            if (File.Exists(exe64)) return exe64;
                        }
                    }
                    else if (Directory.Exists(clean))
                    {
                        string exe = Path.Combine(clean, "Everything.exe");
                        if (File.Exists(exe)) return exe;
                        string exe64 = Path.Combine(clean, "Everything64.exe");
                        if (File.Exists(exe64)) return exe64;
                    }
                }
                catch
                {
                    // Ignore inaccessible registry hive
                }
            }
        }

        return null;
    }

    public static (bool ok, string msg) TryStartEverythingBackground()
    {
        if (IsEverythingRunning())
        {
            return (true, "Everything 已在后台运行中");
        }

        string? exe = FindInstalledEverythingExe();
        if (string.IsNullOrWhiteSpace(exe))
        {
            return (false, "未在默认位置找到 Everything.exe，请手动打开你电脑上的 Everything");
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "-startup",
                UseShellExecute = true
            });
            return (true, "已启动 Everything 后台服务，稍等 1 秒后即可搜索");
        }
        catch (Exception ex)
        {
            return (false, $"启动 Everything 失败：{ex.Message}");
        }
    }

    // ==================== 100% Non-Blocking Anti-Freeze Shell Launchers ====================

    /// <summary>
    /// Opens a file or folder directly via background thread so Explorer/shell stalls NEVER freeze the pet UI.
    /// </summary>
    public static Task<(bool ok, string msg)> OpenItemSafeAsync(EverythingSearchItem item)
    {
        return Task.Run(() =>
        {
            string fullPath = item.FullPath;
            if (string.IsNullOrWhiteSpace(fullPath))
                return (false, "文件路径为空");

            try
            {
                if (item.IsFolder)
                {
                    // Use fresh detached explorer.exe without blocking COM shell calls
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{fullPath}\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                    return (true, $"📁 已在后台打开文件夹：{item.Name}");
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = fullPath,
                    WorkingDirectory = string.IsNullOrWhiteSpace(item.DirectoryPath) ? "" : item.DirectoryPath,
                    UseShellExecute = true
                });
                return (true, $"▶ 已在后台打开：{item.Name}");
            }
            catch (Exception ex)
            {
                return (false, $"打开失败：{ex.Message}");
            }
        });
    }

    /// <summary>
    /// Anti-freeze "Locate in Explorer" using detached `explorer.exe /n,/select,"path"` on a background thread.
    /// Avoids synchronous SHOpenFolderAndSelectItems UI-thread freezes!
    /// </summary>
    public static Task<(bool ok, string msg)> RevealInExplorerSafeAsync(EverythingSearchItem item)
    {
        return Task.Run(() =>
        {
            string fullPath = item.FullPath;
            if (string.IsNullOrWhiteSpace(fullPath))
                return (false, "路径为空");

            try
            {
                // /n launches a fresh isolated window instead of deadlocking on a hung Explorer view!
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/n,/select,\"{fullPath}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                return (true, $"📂 已异步唤起定位「{item.Name}」（桌宠零卡顿；大目录若慢可改点「📁 目录」）");
            }
            catch (Exception ex)
            {
                return (false, $"定位文件失败：{ex.Message}");
            }
        });
    }

    /// <summary>
    /// Ultra-fast anti-freeze "Open Parent Directory Only" (skips /select item enumeration that often hangs huge folders!).
    /// </summary>
    public static Task<(bool ok, string msg)> OpenParentFolderOnlySafeAsync(EverythingSearchItem item)
    {
        return Task.Run(() =>
        {
            string targetDir = item.IsFolder ? item.FullPath : item.DirectoryPath;
            if (string.IsNullOrWhiteSpace(targetDir))
                return (false, "目录路径为空");

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/n,\"{targetDir}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                return (true, $"📁 已极速打开目录（跳过高亮选中防卡死）：{targetDir}");
            }
            catch (Exception ex)
            {
                return (false, $"打开目录失败：{ex.Message}");
            }
        });
    }

    /// <summary>
    /// Opens the item's folder directly in Windows Terminal / PowerShell — completely bypasses Explorer if Explorer is lagging!
    /// </summary>
    public static Task<(bool ok, string msg)> OpenInTerminalSafeAsync(EverythingSearchItem item)
    {
        return Task.Run(() =>
        {
            string targetDir = item.IsFolder ? item.FullPath : item.DirectoryPath;
            if (string.IsNullOrWhiteSpace(targetDir))
                return (false, "目录路径为空");

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "wt.exe",
                    Arguments = $"-d \"{targetDir}\"",
                    UseShellExecute = true
                });
                return (true, $"⚡ 已在 Windows Terminal 打开目录");
            }
            catch
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-NoExit -Command \"Set-Location -LiteralPath '{targetDir.Replace("'", "''")}'\"",
                        UseShellExecute = true
                    });
                    return (true, $"⚡ 已在 PowerShell 打开目录");
                }
                catch (Exception ex)
                {
                    return (false, $"打开终端失败：{ex.Message}");
                }
            }
        });
    }

    public void Dispose()
    {
        if (_receiverSource != null)
        {
            _receiverSource.RemoveHook(WndProc);
            _receiverSource.Dispose();
            _receiverSource = null;
        }
    }
}
