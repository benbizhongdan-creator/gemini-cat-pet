using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;

namespace GeminiCatPet.Services;

public sealed class ClipboardHistoryItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = string.Empty;
    public DateTime CopiedAt { get; set; } = DateTime.Now;
    public bool IsPinned { get; set; } = false;

    public string PreviewText
    {
        get
        {
            string flat = (Text ?? string.Empty).Replace("\r\n", " ↵ ").Replace('\n', '↵').Replace('\r', ' ').Trim();
            return flat.Length > 140 ? flat[..140] + "…" : flat;
        }
    }

    public string MetaText => $"{CopiedAt:MM-dd HH:mm}  ·  {Text.Length} 字";
    public string PinGlyph => IsPinned ? "⭐" : "☆";
    public string PinToolTip => IsPinned ? "取消收藏置顶" : "收藏置顶（清空历史时保留）";
}

/// <summary>
/// Event-driven Windows clipboard history manager using AddClipboardFormatListener (WM_CLIPBOARDUPDATE).
/// Zero polling CPU overhead; persists recent 50 items + pinned favorites locally.
/// </summary>
public sealed class ClipboardHistoryService : IDisposable
{
    private const int WM_CLIPBOARDUPDATE = 0x031D;
    private const int MaxUnpinnedItems = 50;
    private const int MaxItemChars = 8000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    private readonly string _storagePath;
    private readonly List<ClipboardHistoryItem> _items = new();
    private HwndSource? _listenerSource;
    private bool _isListening = false;
    private string? _suppressNextText;
    private DateTime _suppressUntilUtc = DateTime.MinValue;

    public event Action? HistoryChanged;

    public ClipboardHistoryService(string configFilePath)
    {
        string dir = Path.GetDirectoryName(configFilePath) ?? AppContext.BaseDirectory;
        _storagePath = Path.Combine(dir, "clipboard_history.json");
        LoadFromDisk();
    }

    public void StartListening()
    {
        if (_isListening) return;
        try
        {
            var parameters = new HwndSourceParameters("GeminiCatPet_ClipboardListener")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0
            };
            _listenerSource = new HwndSource(parameters);
            _listenerSource.AddHook(WndProc);
            _isListening = AddClipboardFormatListener(_listenerSource.Handle);
        }
        catch
        {
            // Ignore listener setup failures in restricted environments
        }
    }

    public IReadOnlyList<ClipboardHistoryItem> GetItems(string? filter = null, bool pinnedOnly = false)
    {
        IEnumerable<ClipboardHistoryItem> q = _items;
        if (pinnedOnly) q = q.Where(x => x.IsPinned);
        if (!string.IsNullOrWhiteSpace(filter))
        {
            string kw = filter.Trim();
            q = q.Where(x => x.Text.Contains(kw, StringComparison.OrdinalIgnoreCase));
        }
        return q.OrderByDescending(x => x.IsPinned)
                .ThenByDescending(x => x.CopiedAt)
                .ToList();
    }

    public bool CopyBackToClipboard(ClipboardHistoryItem item)
    {
        if (item == null || string.IsNullOrEmpty(item.Text)) return false;
        try
        {
            _suppressNextText = item.Text;
            _suppressUntilUtc = DateTime.UtcNow.AddSeconds(2);
            System.Windows.Clipboard.SetText(item.Text);
            item.CopiedAt = DateTime.Now;
            SaveToDisk();
            HistoryChanged?.Invoke();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void TogglePin(string id)
    {
        var item = _items.FirstOrDefault(x => x.Id == id);
        if (item == null) return;
        item.IsPinned = !item.IsPinned;
        SaveToDisk();
        HistoryChanged?.Invoke();
    }

    public void DeleteItem(string id)
    {
        if (_items.RemoveAll(x => x.Id == id) > 0)
        {
            SaveToDisk();
            HistoryChanged?.Invoke();
        }
    }

    public void ClearUnpinned()
    {
        if (_items.RemoveAll(x => !x.IsPinned) > 0)
        {
            SaveToDisk();
            HistoryChanged?.Invoke();
        }
    }

    public void RecordText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (text.Length > MaxItemChars) text = text[..MaxItemChars];

        if (_suppressNextText != null &&
            DateTime.UtcNow <= _suppressUntilUtc &&
            string.Equals(_suppressNextText, text, StringComparison.Ordinal))
        {
            _suppressNextText = null;
            return;
        }

        var existing = _items.FirstOrDefault(x => string.Equals(x.Text, text, StringComparison.Ordinal));
        if (existing != null)
        {
            existing.CopiedAt = DateTime.Now;
        }
        else
        {
            _items.Add(new ClipboardHistoryItem
            {
                Text = text,
                CopiedAt = DateTime.Now,
                IsPinned = false
            });
        }

        // Keep all pinned items + latest MaxUnpinnedItems unpinned items
        var unpinned = _items.Where(x => !x.IsPinned).OrderByDescending(x => x.CopiedAt).ToList();
        if (unpinned.Count > MaxUnpinnedItems)
        {
            var dropSet = new HashSet<string>(unpinned.Skip(MaxUnpinnedItems).Select(x => x.Id));
            _items.RemoveAll(x => dropSet.Contains(x.Id));
        }

        SaveToDisk();
        HistoryChanged?.Invoke();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_CLIPBOARDUPDATE)
        {
            try
            {
                if (System.Windows.Clipboard.ContainsText())
                {
                    string text = System.Windows.Clipboard.GetText();
                    RecordText(text);
                }
            }
            catch
            {
                // Clipboard may momentarily be locked by another process; ignore gracefully
            }
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void LoadFromDisk()
    {
        try
        {
            if (!File.Exists(_storagePath)) return;
            string json = File.ReadAllText(_storagePath);
            var loaded = JsonSerializer.Deserialize<List<ClipboardHistoryItem>>(json, JsonOptions);
            if (loaded != null)
            {
                _items.Clear();
                _items.AddRange(loaded.Where(x => !string.IsNullOrWhiteSpace(x.Text)));
            }
        }
        catch
        {
            // Ignore malformed cache
        }
    }

    private void SaveToDisk()
    {
        try
        {
            string json = JsonSerializer.Serialize(_items, JsonOptions);
            File.WriteAllText(_storagePath, json);
        }
        catch
        {
            // Ignore transient IO failures
        }
    }

    public void Dispose()
    {
        if (_listenerSource != null)
        {
            if (_isListening && _listenerSource.Handle != IntPtr.Zero)
            {
                try { RemoveClipboardFormatListener(_listenerSource.Handle); } catch { /* ignore */ }
                _isListening = false;
            }
            _listenerSource.RemoveHook(WndProc);
            _listenerSource.Dispose();
            _listenerSource = null;
        }
    }
}
