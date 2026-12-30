using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeminiCatPet.Models;
using GeminiCatPet.Services;
using Forms = System.Windows.Forms;

namespace GeminiCatPet.Windows;

public partial class MainWindow : Window
{
    private readonly ConfigService _configService = new();
    private readonly TokenQuotaService _tokenQuotaService = new();
    private readonly QuoteService _quoteService = new();
    private readonly EverythingService _everythingService = new();
    private readonly SystemMonitorService _systemMonitor = new();
    private readonly ClipboardHistoryService _clipboardService;
    private readonly FormulaPresetService _formulaService;
    private PetConfig _config;

    // Optional Global Hotkeys: Alt+E (Everything + Calculator) & Alt+V (Clipboard History)
    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_ID_EVERYTHING = 0x4556;
    private const int HOTKEY_ID_CLIPBOARD = 0x434C;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_E = 0x45;
    private const uint VK_V = 0x56;
    private HwndSource? _mainHwndSource;
    private bool _hotkeyRegistered = false;
    private bool _clipHotkeyRegistered = false;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly Dictionary<PetForm, Dictionary<PetExpression, BitmapImage>> _spritesByForm = new();
    private readonly Dictionary<IdleAnimationType, BitmapImage[]> _idleFrames = new();
    private readonly Dictionary<PetForm, BitmapImage[]> _dragFramesByForm = new();
    private PetForm _activeForm = PetForm.FullBody;
    private PetExpression _activeExpression = PetExpression.Normal;
    private bool _isBlinking = false;

    // Choreographed Idle Animation Engine ("JOJO 欧拉 / 电锯猫变身 / 高达出击")
    private DateTime _lastInteractionUtc = DateTime.UtcNow;
    private IdleAnimationType _activeIdleAnim = IdleAnimationType.None;
    private IdleAnimationType _lastPlayedIdleAnim = IdleAnimationType.None;
    private double _idleAnimElapsed = 0;
    private int _idleAnimPhase = -1;
    private double _idleFxPulseCooldown = 0;
    private double _idleLiftY = 0;
    private double _idleTiltDeg = 0;
    private double _idleScaleBoost = 1.0;
    private double _idleShakeAmp = 0;
    private double _idleShakeFreq = 58.0;
    private bool _idleWasPeekForm = false;

    // Poke-rage state ("多戳会生气哈气")
    private readonly Queue<DateTime> _recentPokes = new();
    private bool _isAngryHissing = false;
    private double _angryShakeRemaining = 0;

    // 2nd-order Q-Bounce Jelly Physics state
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastFrameSeconds = 0;
    private double _qY = 0;
    private double _vY = 0;
    private double _skew = 0;
    private double _vSkew = 0;
    private double _hopY = 0;
    private double _vHop = 0;
    private double _dragSwayTarget = 0;

    // Timers
    private readonly DispatcherTimer _bubbleHideTimer;
    private readonly DispatcherTimer _blinkTimer;
    private readonly DispatcherTimer _blinkCloseTimer;
    private readonly DispatcherTimer _hudClockTimer;
    private readonly DispatcherTimer _hudTokenRefreshTimer;
    private readonly Random _rng = new();

    // Zero-Drift High-DPI Drag + Picked-Up Pendulum Dangling Animation state
    private bool _isMouseDown = false;
    private bool _isDragging = false;
    private System.Drawing.Point _dragStartCursorPx;
    private System.Windows.Point _windowStartPos;
    private double _dragDpiScaleX = 1.0;
    private double _dragDpiScaleY = 1.0;
    private double _lastDragWindowX = 0;
    private double _dragAnimElapsed = 0;
    private int _dragFrameIdx = -1;
    private double _dragSwingAngle = 0;
    private double _dragSwingVel = 0;
    private double _dragSwingTarget = 0;
    private static readonly string[] DragLines =
    {
        "呜哇！别拎本猫的后颈衣领啦喵！！",
        "悬空了悬空了！小短腿够不到地啦喵～",
        "轻点轻点～要把猫猫搬去哪里摸鱼呀？",
        "晃来晃去的要晕猫啦！快放我下来喵！"
    };
    private static readonly string[] YouenDragLines =
    {
        "呜哇！别拎柚恩的领子啦，官服蝴蝶结要被拽歪了！",
        "柚恩蜜造反啦！快把柚恩放回桌面上，短发都要晃乱啦！",
        "悬空了悬空了！柚恩的小皮鞋够不到地啦！",
        "晃来晃去要把柚恩晃晕啦！柚恩蜜快放柚恩下来！"
    };

    // Comic VFX particle system
    private sealed class FxParticle
    {
        public UIElement Element { get; init; } = null!;
        public double X, Y, Vx, Vy, Age, Life, WobblePhase;
    }
    private readonly List<FxParticle> _fxParticles = new();

    // Child windows & System Tray
    private StatusCardWindow? _statusCard;
    private EverythingSearchWindow? _searchWindow;
    private ClipboardHistoryWindow? _clipboardWindow;
    private QuickTimerWindow? _quickTimerWindow;
    private SettingsWindow? _settingsWindow;
    private AboutWindow? _aboutWindow;
    private ClockOutReminderWindow? _clockOutReminderWindow;
    private DateTime _lastClockOutRemindedDate = DateTime.MinValue;
    private DateTime? _clockOutSnoozeAt = null;
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ToolStripMenuItem? _trayHudItem;
    private Forms.ToolStripMenuItem? _traySysStatsItem;
    private Forms.ToolStripMenuItem? _trayAutoStartItem;

    // Quick Countdown Timer & Health Break (Drink Water / Eye Rest) + High RAM Monitor state
    private DateTime? _quickTimerEndUtc = null;
    private TimeSpan? _quickTimerPausedRemaining = null;
    private string _quickTimerLabel = "临时倒计时";
    private DateTime _nextHealthReminderUtc = DateTime.UtcNow.AddMinutes(45);
    private int _sysMonitorTickCounter = 0;
    private int _highRamStreak = 0;
    private DateTime _lastHighRamAlertUtc = DateTime.MinValue;

    private static readonly string[] YouenHealthLines =
    {
        "柚恩蜜已经连看屏幕好久啦！快喝口温水、抬头远眺 20 秒歇歇眼，别光靠冰美式硬撑 (*¯︶¯*)",
        "滴——喝水护眼打卡！柚恩蜜快站起来伸个懒腰活动下脖子，身体才是准点下班的本钱！",
        "久坐警告！快喝两口水、转转肩膀，柚恩在这帮你看着电脑，歇两分钟不会耽误事的～",
        "眼睛酸不酸呀柚恩蜜？看会儿窗外放松一下焦距，再喝口水续上元气！"
    };
    private static readonly string[] GeminiHealthLines =
    {
        "喵呜～已经连盯屏幕很久啦！快喝口水、远眺窗外 20 秒保护眼睛喵 ✦",
        "久坐警报！快站起来伸个大懒腰、转转脖子，摸两分钟健康鱼效率更高喵～",
        "补水时间到！喝口温水润润嗓子、眨眨眼，精神满满熬到 18:00 下班喵！"
    };

    public MainWindow()
    {
        InitializeComponent();
        _config = _configService.Load();
        _clipboardService = new ClipboardHistoryService(_configService.ConfigPath);
        _formulaService = new FormulaPresetService(_configService.ConfigPath);
        _activeForm = ParseForm(_config.CurrentForm);
        _nextHealthReminderUtc = DateTime.UtcNow.AddMinutes(Math.Clamp(_config.HealthReminderMinutes, 10, 240));

        LoadSprites();
        ApplyVisualConfig();
        RestoreOrDefaultPosition();
        SetupSystemTray();
        MenuAbout.Header = $"ℹ 版本信息 & 更新日志（{AppVersionInfo.CurrentVersion}）";
        AutoStartService.SyncCurrentPathIfEnabled();
        SyncAutoStartIndicators();

        _bubbleHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.8) };
        _bubbleHideTimer.Tick += (_, _) => HideBubbleAndResetFace();

        _blinkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.6) };
        _blinkTimer.Tick += (_, _) => TriggerNaturalBlink();
        _blinkTimer.Start();

        _blinkCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(135) };
        _blinkCloseTimer.Tick += (_, _) =>
        {
            _blinkCloseTimer.Stop();
            _isBlinking = false;
            RefreshSpriteVisual();
        };

        // Live bottom HUD timers (1s countdown + quick timer + health break + 2s CPU/RAM + 18:00 alarm + idle check)
        _hudClockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _hudClockTimer.Tick += (_, _) =>
        {
            UpdateBottomHudCountdown();
            TickQuickTimer();
            TickHealthReminder();
            TickSystemMonitor();
            CheckOffWorkReminder();
            CheckAutoIdleAnimationTrigger();
        };
        _hudClockTimer.Start();

        _hudTokenRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(3) };
        _hudTokenRefreshTimer.Tick += async (_, _) => await RefreshHudTokenAsync();
        _hudTokenRefreshTimer.Start();

        CompositionTarget.Rendering += OnRenderFrame;
        SourceInitialized += (_, _) =>
        {
            _mainHwndSource = HwndSource.FromVisual(this) as HwndSource;
            _mainHwndSource?.AddHook(MainWindowWndProc);
            SyncGlobalHotkeys();
            _clipboardService.StartListening();
        };
        Loaded += async (_, _) =>
        {
            UpdateBottomHudCountdown();
            UpdateFormActionLabels();
            TriggerJellyBounce(intensity: 0.9, clickBias: 0.2, withHop: true);

            var cd = WorkCountdownService.Compute(_config);
            string formGreeting = _activeForm switch
            {
                PetForm.Youen => cd.IsOffWork
                    ? "柚恩蜜已经到下班时间啦！干完最后一口不加糖冰美式，立刻光速下班 (*¯︶¯*)"
                    : $"柚恩蜜好呀～柚恩端着不加糖冰美式上线陪你啦！{cd.ShortSummaryForAi}，别一直戳小心柚恩喊出去哦！",
                PetForm.DeskPeek => cd.IsOffWork
                    ? "趴桌仰望中～已经到下班时间啦，快拎包溜走喵！👀"
                    : $"啪叽～本猫趴在桌子上 45° 仰望你啦！{cd.ShortSummaryForAi}，别猛按我脑袋喵 ✦",
                _ => cd.IsOffWork
                    ? "喵呜～已经到下班时间啦！双击我或点下方信息栏查看详情喵！"
                    : $"喵呜～Gemini 猫猫上线啦！{cd.ShortSummaryForAi}，别连续猛戳会哈气喵 ✦"
            };

            ShowQuote(new PetQuote
            {
                Category = _activeForm switch
                {
                    PetForm.Youen => "🍊 柚恩不加糖",
                    PetForm.DeskPeek => "Gemini · 趴桌仰望",
                    _ => "Gemini 猫猫"
                },
                Expression = PetExpression.HappySquish,
                Effect = ComicEffectType.Sparkles,
                Text = formGreeting
            }, durationSec: 5.5);

            if (_config.EnableAiQuotes)
            {
                _quoteService.PrefetchNow(_config, cd, _activeForm, usedTokens =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        _config.SessionAiTokensUsed += usedTokens;
                        _configService.Save(_config);
                    });
                });
            }

            await RefreshHudTokenAsync();
        };
        Closed += (_, _) => CleanupOnExit();
    }

    private static PetForm ParseForm(string? name) => (name ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "peek" => PetForm.DeskPeek,
        "youen" => PetForm.Youen,
        _ => PetForm.FullBody
    };

    private static string FormToConfigTag(PetForm form) => form switch
    {
        PetForm.DeskPeek => "peek",
        PetForm.Youen => "youen",
        _ => "full"
    };

    private void LoadSprites()
    {
        string spritesRoot = Path.Combine(AppContext.BaseDirectory, "assets", "sprites");
        var map = new (PetExpression expr, string file)[]
        {
            (PetExpression.Normal, "normal.png"),
            (PetExpression.Blink, "blink.png"),
            (PetExpression.HappySquish, "happy_squish.png"),
            (PetExpression.YouenShock, "youen_shock.png"),
            (PetExpression.AngryHiss, "angry_hiss.png"),
            (PetExpression.JojoRohan, "jojo_rohan.png"),
            (PetExpression.JojoDio, "jojo_dio.png"),
            (PetExpression.GundamNewtype, "gundam_newtype.png"),
            (PetExpression.CsmMakima, "csm_makima.png"),
            (PetExpression.CsmDenjiPower, "csm_denji_power.png"),
        };

        void LoadFormFolder(PetForm form, string subFolder)
        {
            var dict = new Dictionary<PetExpression, BitmapImage>();
            string dir = Path.Combine(spritesRoot, subFolder);
            foreach (var (expr, file) in map)
            {
                string full = Path.Combine(dir, file);
                if (!File.Exists(full)) continue;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(full, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                dict[expr] = bmp;
            }
            _spritesByForm[form] = dict;
        }

        LoadFormFolder(PetForm.FullBody, "gemini");
        LoadFormFolder(PetForm.DeskPeek, "gemini_peek");
        LoadFormFolder(PetForm.Youen, "youen");
        LoadIdleFrames(Path.Combine(spritesRoot, "idle"));
        LoadDragFrames(PetForm.FullBody, Path.Combine(spritesRoot, "gemini"));
        LoadDragFrames(PetForm.DeskPeek, Path.Combine(spritesRoot, "gemini"));
        LoadDragFrames(PetForm.Youen, Path.Combine(spritesRoot, "youen"));
        RefreshSpriteVisual();
    }

    private void LoadDragFrames(PetForm form, string folderDir)
    {
        var list = new List<BitmapImage>();
        foreach (string f in new[] { "drag_1.png", "drag_2.png" })
        {
            string full = Path.Combine(folderDir, f);
            if (!File.Exists(full)) continue;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(full, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            list.Add(bmp);
        }
        if (list.Count > 0)
        {
            _dragFramesByForm[form] = list.ToArray();
        }
    }

    private BitmapImage[] GetActiveDragFrames()
    {
        if (_dragFramesByForm.TryGetValue(_activeForm, out var arr) && arr.Length > 0)
            return arr;
        if (_dragFramesByForm.TryGetValue(PetForm.FullBody, out var fb) && fb.Length > 0)
            return fb;
        return Array.Empty<BitmapImage>();
    }

    private void LoadIdleFrames(string idleDir)
    {
        BitmapImage? TryLoad(string file)
        {
            string full = Path.Combine(idleDir, file);
            if (!File.Exists(full)) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(full, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        void Register(IdleAnimationType type, string p1, string p2, string p3)
        {
            var b1 = TryLoad(p1);
            var b2 = TryLoad(p2);
            var b3 = TryLoad(p3);
            if (b1 != null && b2 != null && b3 != null)
            {
                _idleFrames[type] = new[] { b1, b2, b3 };
            }
        }

        Register(IdleAnimationType.JojoOra, "jojo_1.png", "jojo_2.png", "jojo_3.png");
        Register(IdleAnimationType.ChainsawTransform, "chainsaw_1.png", "chainsaw_2.png", "chainsaw_3.png");
        Register(IdleAnimationType.GundamLaunch, "gundam_1.png", "gundam_2.png", "gundam_3.png");
    }

    private void ApplyVisualConfig()
    {
        _activeForm = ParseForm(_config.CurrentForm);
        Topmost = _config.AlwaysOnTop;
        MenuTopmost.IsChecked = _config.AlwaysOnTop;
        MenuShowHud.IsChecked = _config.ShowBottomHud;
        MenuShowSysStats.IsChecked = _config.ShowSystemStats;
        if (_trayHudItem != null) _trayHudItem.Checked = _config.ShowBottomHud;
        if (_traySysStatsItem != null) _traySysStatsItem.Checked = _config.ShowSystemStats;

        BottomHudBar.Visibility = _config.ShowBottomHud ? Visibility.Visible : Visibility.Collapsed;
        HudSysStatsPanel.Visibility = _config.ShowSystemStats ? Visibility.Visible : Visibility.Collapsed;
        bool hasQuickTimer = _quickTimerEndUtc.HasValue || _quickTimerPausedRemaining.HasValue;
        HudQuickTimerPill.Visibility = hasQuickTimer ? Visibility.Visible : Visibility.Collapsed;
        bool hasExtraRow = _config.ShowSystemStats || hasQuickTimer;
        HudExtraRow.Visibility = hasExtraRow ? Visibility.Visible : Visibility.Collapsed;

        double oldHeight = Height;
        double s = Math.Clamp(_config.PetScale, 0.55, 1.8);
        bool isPeek = _activeForm == PetForm.DeskPeek;
        PetImage.Width = (isPeek ? 206 : 216) * s;
        PetImage.Height = (isPeek ? 206 : 216) * s;
        PetImage.Margin = isPeek ? new Thickness(0, 0, 0, 4) : new Thickness(0, 0, 0, 10);
        GroundShadow.Width = (isPeek ? 168 : 136) * s;
        GroundShadow.Height = Math.Max(12, (isPeek ? 15 : 20) * s);
        PetStage.Width = Math.Max(264, 216 * s + 64);
        PetStage.Height = Math.Max(isPeek ? 196 : 242, (isPeek ? 172 : 216) * s + 26);
        FxCanvas.Width = PetStage.Width;
        FxCanvas.Height = PetStage.Height;

        double hudH = _config.ShowBottomHud ? (hasExtraRow ? 64 : 44) : 8;
        Width = Math.Max(380, PetStage.Width + 60);
        double newHeight = 144 + PetStage.Height + hudH;
        Height = newHeight;
        // Keep bottom edge anchored cleanly when toggling between FullBody and DeskPeek!
        if (IsLoaded && Math.Abs(oldHeight - newHeight) > 0.5)
        {
            Top += (oldHeight - newHeight);
        }

        UpdateFormActionLabels();
        RefreshSpriteVisual();
        UpdateBottomHudCountdown();
        SyncGlobalHotkeys();
        _statusCard?.SetTopmost(_config.AlwaysOnTop);
        _searchWindow?.SetTopmost(_config.AlwaysOnTop);
        _clipboardWindow?.SetTopmost(_config.AlwaysOnTop);
        _quickTimerWindow?.SetTopmost(_config.AlwaysOnTop);
    }

    private void SyncGlobalHotkeys()
    {
        if (_mainHwndSource == null || _mainHwndSource.Handle == IntPtr.Zero) return;
        if (_config.EnableEverythingHotkey && !_hotkeyRegistered)
        {
            _hotkeyRegistered = RegisterHotKey(_mainHwndSource.Handle, HOTKEY_ID_EVERYTHING, MOD_ALT | MOD_NOREPEAT, VK_E);
        }
        else if (!_config.EnableEverythingHotkey && _hotkeyRegistered)
        {
            UnregisterHotKey(_mainHwndSource.Handle, HOTKEY_ID_EVERYTHING);
            _hotkeyRegistered = false;
        }

        if (_config.EnableClipboardHotkey && !_clipHotkeyRegistered)
        {
            _clipHotkeyRegistered = RegisterHotKey(_mainHwndSource.Handle, HOTKEY_ID_CLIPBOARD, MOD_ALT | MOD_NOREPEAT, VK_V);
        }
        else if (!_config.EnableClipboardHotkey && _clipHotkeyRegistered)
        {
            UnregisterHotKey(_mainHwndSource.Handle, HOTKEY_ID_CLIPBOARD);
            _clipHotkeyRegistered = false;
        }
    }

    private IntPtr MainWindowWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == HOTKEY_ID_EVERYTHING)
            {
                Dispatcher.BeginInvoke(ToggleEverythingSearch);
                handled = true;
            }
            else if (id == HOTKEY_ID_CLIPBOARD)
            {
                Dispatcher.BeginInvoke(ToggleClipboardHistory);
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void UpdateFormActionLabels()
    {
        MenuFormFull.IsChecked = _activeForm == PetForm.FullBody;
        MenuFormPeek.IsChecked = _activeForm == PetForm.DeskPeek;
        MenuFormYouen.IsChecked = _activeForm == PetForm.Youen;

        BtnSwitchForm.ApplyTemplate();
        if (BtnSwitchForm.Template.FindName("TxtFormGlyph", BtnSwitchForm) is TextBlock tb)
        {
            tb.Text = _activeForm switch
            {
                PetForm.FullBody => "👀",
                PetForm.DeskPeek => "🍊",
                PetForm.Youen => "🐱",
                _ => "👀"
            };
        }
        BtnSwitchForm.ToolTip = _activeForm switch
        {
            PetForm.FullBody => "点击切换为 👀 Gemini 趴桌仰望形态（右键可直选 🍊 柚恩）",
            PetForm.DeskPeek => "点击切换为 🍊 柚恩不加糖形态（银白短发官服 + 90+ 语录）",
            PetForm.Youen => "点击切换回 🐱 Gemini 全身猫娘形态",
            _ => "一键切换桌宠形态"
        };
    }

    private void SyncAutoStartIndicators()
    {
        bool enabled = AutoStartService.IsEnabled();
        _config.EnableAutoStart = enabled;
        MenuAutoStart.IsChecked = enabled;
        if (_trayAutoStartItem != null) _trayAutoStartItem.Checked = enabled;
    }

    private void RestoreOrDefaultPosition()
    {
        var wa = SystemParameters.WorkArea;
        if (_config.WindowLeft >= wa.Left - 100 && _config.WindowLeft <= wa.Right - 80 &&
            _config.WindowTop >= wa.Top - 100 && _config.WindowTop <= wa.Bottom - 80)
        {
            Left = _config.WindowLeft;
            Top = _config.WindowTop;
        }
        else
        {
            ResetToBottomRight();
        }
    }

    private void ResetToBottomRight()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Right - Width - 22;
        Top = wa.Bottom - Height - 8;
        SavePosition();
    }

    private void SavePosition()
    {
        _config.WindowLeft = Left;
        _config.WindowTop = Top;
        _configService.Save(_config);
    }

    private void SetupSystemTray()
    {
        _trayIcon = new Forms.NotifyIcon
        {
            Text = $"Gemini 猫娘桌宠 {AppVersionInfo.CurrentVersion} · Alt+E 搜文件",
            Visible = true
        };

        string icoPath = Path.Combine(AppContext.BaseDirectory, "assets", "sprites", "app.ico");
        _trayIcon.Icon = File.Exists(icoPath)
            ? new System.Drawing.Icon(icoPath)
            : System.Drawing.SystemIcons.Application;

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("🔍 Everything 搜文件 & 计算器（Alt+E）", null, (_, _) => Dispatcher.Invoke(ToggleEverythingSearch));
        menu.Items.Add("🧮 快捷公式 / 方程式模板计算器", null, (_, _) => Dispatcher.Invoke(OpenFormulaCalculator));
        menu.Items.Add("📋 剪贴板历史管家（Alt+V）", null, (_, _) => Dispatcher.Invoke(ToggleClipboardHistory));
        menu.Items.Add("⏱️ 快速倒计时 / 喝水护眼提醒", null, (_, _) => Dispatcher.Invoke(ToggleQuickTimer));
        menu.Items.Add("✦ 查看 Token 余量与下班倒计时", null, (_, _) => Dispatcher.Invoke(ToggleStatusCard));
        menu.Items.Add("⏰ 预览 18:00 半屏打卡大提醒", null, (_, _) => Dispatcher.Invoke(() => ShowOffWorkReminderPopup(isPreview: true)));
        menu.Items.Add("🐱 切换形态：Gemini 全身猫娘", null, (_, _) => Dispatcher.Invoke(() => SwitchToPetForm(PetForm.FullBody)));
        menu.Items.Add("👀 切换形态：Gemini 趴桌仰望", null, (_, _) => Dispatcher.Invoke(() => SwitchToPetForm(PetForm.DeskPeek)));
        menu.Items.Add("🍊 切换形态：柚恩不加糖（银白短发）", null, (_, _) => Dispatcher.Invoke(() => SwitchToPetForm(PetForm.Youen)));
        menu.Items.Add("🎬 播放随机待机动画", null, (_, _) => Dispatcher.Invoke(StartRandomIdleAnimation));
        menu.Items.Add("🐾 戳一下（随机台词 + 表情）", null, (_, _) => Dispatcher.Invoke(() => PerformPoke(0)));
        menu.Items.Add(new Forms.ToolStripSeparator());

        _trayHudItem = new Forms.ToolStripMenuItem("📊 显示底部下班与 Token 栏")
        {
            Checked = _config.ShowBottomHud,
            CheckOnClick = false
        };
        _trayHudItem.Click += (_, _) => Dispatcher.Invoke(ToggleBottomHud);
        menu.Items.Add(_trayHudItem);

        _traySysStatsItem = new Forms.ToolStripMenuItem("💻 底部栏显示 CPU / 内存占用")
        {
            Checked = _config.ShowSystemStats,
            CheckOnClick = false
        };
        _traySysStatsItem.Click += (_, _) => Dispatcher.Invoke(ToggleSystemStats);
        menu.Items.Add(_traySysStatsItem);

        _trayAutoStartItem = new Forms.ToolStripMenuItem("🚀 开机自启")
        {
            Checked = AutoStartService.IsEnabled(),
            CheckOnClick = false
        };
        _trayAutoStartItem.Click += (_, _) => Dispatcher.Invoke(ToggleAutoStart);
        menu.Items.Add(_trayAutoStartItem);

        menu.Items.Add("⚙ 打开设置", null, (_, _) => Dispatcher.Invoke(OpenSettings));
        menu.Items.Add($"ℹ 版本信息 & 更新日志（{AppVersionInfo.CurrentVersion}）", null, (_, _) => Dispatcher.Invoke(OpenAbout));
        menu.Items.Add("↺ 重置到桌面右下角", null, (_, _) => Dispatcher.Invoke(() =>
        {
            Show();
            Activate();
            ResetToBottomRight();
        }));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("✕ 退出桌宠", null, (_, _) => Dispatcher.Invoke(Close));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(() =>
        {
            Show();
            Activate();
            ToggleStatusCard();
        });
    }

    private void CleanupOnExit()
    {
        CompositionTarget.Rendering -= OnRenderFrame;
        _bubbleHideTimer.Stop();
        _blinkTimer.Stop();
        _blinkCloseTimer.Stop();
        _hudClockTimer.Stop();
        _hudTokenRefreshTimer.Stop();
        SavePosition();

        if (_hotkeyRegistered && _mainHwndSource != null && _mainHwndSource.Handle != IntPtr.Zero)
        {
            UnregisterHotKey(_mainHwndSource.Handle, HOTKEY_ID_EVERYTHING);
            _hotkeyRegistered = false;
        }
        if (_clipHotkeyRegistered && _mainHwndSource != null && _mainHwndSource.Handle != IntPtr.Zero)
        {
            UnregisterHotKey(_mainHwndSource.Handle, HOTKEY_ID_CLIPBOARD);
            _clipHotkeyRegistered = false;
        }
        if (_mainHwndSource != null)
        {
            _mainHwndSource.RemoveHook(MainWindowWndProc);
            _mainHwndSource = null;
        }

        if (_searchWindow != null)
        {
            _searchWindow.ForceClose();
            _searchWindow = null;
        }
        if (_clipboardWindow != null)
        {
            _clipboardWindow.ForceClose();
            _clipboardWindow = null;
        }
        if (_quickTimerWindow != null)
        {
            _quickTimerWindow.ForceClose();
            _quickTimerWindow = null;
        }
        _everythingService.Dispose();
        _clipboardService.Dispose();

        if (_statusCard != null)
        {
            _statusCard.ForceClose();
            _statusCard = null;
        }
        if (_settingsWindow != null)
        {
            _settingsWindow.Close();
            _settingsWindow = null;
        }
        if (_aboutWindow != null)
        {
            _aboutWindow.Close();
            _aboutWindow = null;
        }
        if (_clockOutReminderWindow != null)
        {
            _clockOutReminderWindow.Close();
            _clockOutReminderWindow = null;
        }
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
    }

    // ==================== Mini CPU / RAM Monitor + Quick Timer + Health Break ====================

    private void ToggleSystemStats()
    {
        _config.ShowSystemStats = !_config.ShowSystemStats;
        _configService.Save(_config);
        ApplyVisualConfig();
        if (_config.ShowSystemStats)
        {
            _sysMonitorTickCounter = 0;
            TickSystemMonitor();
        }
    }

    private void TickSystemMonitor()
    {
        if (!_config.ShowSystemStats) return;
        if ((_sysMonitorTickCounter++ % 2) != 0) return;

        var snap = _systemMonitor.Sample();
        TxtHudCpu.Text = $"{snap.CpuPercent}%";
        TxtHudRam.Text = $"{snap.MemoryPercent}%";

        TxtHudCpu.Foreground = snap.CpuPercent >= 85
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133))
            : (snap.CpuPercent >= 60
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(147, 197, 253)));

        TxtHudRam.Foreground = snap.MemoryPercent >= 88
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133))
            : (snap.MemoryPercent >= 72
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(134, 239, 172)));

        HudSysStatsPanel.ToolTip = $"CPU 占用：{snap.CpuPercent}%\n内存占用：{snap.UsedMemoryGb:F1} / {snap.TotalMemoryGb:F1} GB（{snap.MemoryPercent}%）";

        // Gentle high-RAM warning if memory stays >= 88% (12-minute cooldown so it never spams)
        if (snap.MemoryPercent >= 88)
        {
            _highRamStreak++;
            if (_highRamStreak >= 3 && (DateTime.UtcNow - _lastHighRamAlertUtc).TotalMinutes >= 12 && !_isDragging && _activeIdleAnim == IdleAnimationType.None)
            {
                _lastHighRamAlertUtc = DateTime.UtcNow;
                _highRamStreak = 0;
                TriggerJellyBounce(intensity: 0.9, clickBias: 0, withHop: false);
                ShowQuote(new PetQuote
                {
                    Category = _activeForm == PetForm.Youen ? "💻 柚恩 · 内存预警" : "💻 内存预警",
                    Expression = _activeForm == PetForm.Youen ? PetExpression.YouenShock : PetExpression.JojoRohan,
                    Effect = ComicEffectType.CsmAura,
                    Text = _activeForm == PetForm.Youen
                        ? $"柚恩蜜！内存飙到 {snap.MemoryPercent}%（{snap.UsedMemoryGb:F1}GB）啦！快关几个浏览器标签页，电脑要跟柚恩 CPU 一样烧干啦！"
                        : $"警告喵！内存占用已达 {snap.MemoryPercent}%（{snap.UsedMemoryGb:F1}GB），快清理一下多余标签页防止卡顿喵！"
                }, durationSec: 6.0);
            }
        }
        else
        {
            _highRamStreak = 0;
        }
    }

    private void StartQuickTimer(int minutes, string label)
    {
        _quickTimerLabel = string.IsNullOrWhiteSpace(label) ? $"{minutes} 分钟提醒" : label;
        _quickTimerPausedRemaining = null;
        _quickTimerEndUtc = DateTime.UtcNow.AddMinutes(Math.Clamp(minutes, 1, 720));
        ApplyVisualConfig();
        TickQuickTimer();

        TriggerJellyBounce(intensity: 0.85, clickBias: 0.15, withHop: false);
        ShowQuote(new PetQuote
        {
            Category = "⏱️ 临时倒计时已启动",
            Expression = PetExpression.HappySquish,
            Effect = ComicEffectType.Sparkles,
            Text = _activeForm == PetForm.Youen
                ? $"好哒！柚恩帮柚恩蜜定好 {minutes} 分钟倒计时「{_quickTimerLabel}」，到点第一时间叫你 (*¯︶¯*)"
                : $"收到喵！已设定 {minutes} 分钟倒计时「{_quickTimerLabel}」，到点准时跳起来喊你 ✦"
        }, durationSec: 4.0);
    }

    private void TogglePauseQuickTimer()
    {
        if (_quickTimerEndUtc.HasValue)
        {
            TimeSpan rem = _quickTimerEndUtc.Value - DateTime.UtcNow;
            _quickTimerPausedRemaining = rem > TimeSpan.Zero ? rem : TimeSpan.FromSeconds(1);
            _quickTimerEndUtc = null;
        }
        else if (_quickTimerPausedRemaining.HasValue)
        {
            _quickTimerEndUtc = DateTime.UtcNow + _quickTimerPausedRemaining.Value;
            _quickTimerPausedRemaining = null;
        }
        TickQuickTimer();
    }

    private void CancelQuickTimer()
    {
        _quickTimerEndUtc = null;
        _quickTimerPausedRemaining = null;
        ApplyVisualConfig();
        _quickTimerWindow?.UpdateActiveTimerDisplay(false, false, TimeSpan.Zero, string.Empty);
    }

    private void TickQuickTimer()
    {
        if (_quickTimerPausedRemaining.HasValue)
        {
            var r = _quickTimerPausedRemaining.Value;
            TxtHudQuickTimer.Text = r.TotalHours >= 1
                ? $"⏸ {(int)r.TotalHours:D2}:{r.Minutes:D2}:{r.Seconds:D2}"
                : $"⏸ {r.Minutes:D2}:{r.Seconds:D2}";
            _quickTimerWindow?.UpdateActiveTimerDisplay(false, true, r, _quickTimerLabel);
            return;
        }

        if (!_quickTimerEndUtc.HasValue) return;

        TimeSpan remaining = _quickTimerEndUtc.Value - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            string finishedLabel = _quickTimerLabel;
            _quickTimerEndUtc = null;
            ApplyVisualConfig();
            _quickTimerWindow?.UpdateActiveTimerDisplay(false, false, TimeSpan.Zero, string.Empty);

            try { SystemSounds.Asterisk.Play(); } catch { /* ignore */ }
            TriggerJellyBounce(intensity: 1.3, clickBias: 0, withHop: true);
            ShowQuote(new PetQuote
            {
                Category = "⏰ 倒计时到点啦！",
                Expression = PetExpression.HappySquish,
                Effect = ComicEffectType.Sparkles,
                Text = _activeForm == PetForm.Youen
                    ? $"叮咚——柚恩蜜！「{finishedLabel}」时间到啦！！快去处理吧，别忘啦 (*¯︶¯*)"
                    : $"叮咚喵——！「{finishedLabel}」倒计时时间到啦！快去忙正事吧 ✦"
            }, durationSec: 8.5);
            return;
        }

        TxtHudQuickTimer.Text = remaining.TotalHours >= 1
            ? $"⏱ {(int)remaining.TotalHours:D2}:{remaining.Minutes:D2}:{remaining.Seconds:D2}"
            : $"⏱ {remaining.Minutes:D2}:{remaining.Seconds:D2}";
        _quickTimerWindow?.UpdateActiveTimerDisplay(true, false, remaining, _quickTimerLabel);
    }

    private void TickHealthReminder()
    {
        if (!_config.EnableHealthReminder || _isDragging || _isAngryHissing || _activeIdleAnim != IdleAnimationType.None)
            return;

        if (DateTime.UtcNow < _nextHealthReminderUtc) return;

        int intervalMin = Math.Clamp(_config.HealthReminderMinutes, 10, 240);
        _nextHealthReminderUtc = DateTime.UtcNow.AddMinutes(intervalMin);
        ShowHealthReminderBubble();
    }

    private void ShowHealthReminderBubble()
    {
        TriggerJellyBounce(intensity: 0.9, clickBias: 0.15, withHop: true);
        string text = _activeForm == PetForm.Youen
            ? YouenHealthLines[_rng.Next(YouenHealthLines.Length)]
            : GeminiHealthLines[_rng.Next(GeminiHealthLines.Length)];
        ShowQuote(new PetQuote
        {
            Category = _activeForm == PetForm.Youen ? "💧 柚恩 · 喝水护眼提醒" : "💧 喝水护眼提醒",
            Expression = PetExpression.HappySquish,
            Effect = ComicEffectType.Sparkles,
            Text = text
        }, durationSec: 6.5);
    }

    // ==================== Half-Screen 18:00 Off-Work Clock-Out Reminder ====================

    private void CheckOffWorkReminder()
    {
        if (!_config.EnableOffWorkReminder) return;

        DateTime now = DateTime.Now;
        // 1. Check snoozed 5-minute reminder first
        if (_clockOutSnoozeAt.HasValue && now >= _clockOutSnoozeAt.Value)
        {
            _clockOutSnoozeAt = null;
            ShowOffWorkReminderPopup(isPreview: false);
            return;
        }

        // 2. Check daily scheduled clock-out reminder (default 18:00)
        if (_lastClockOutRemindedDate == now.Date) return;
        if (_config.SkipReminderOnWeekend && (now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday))
            return;

        string targetStr = string.IsNullOrWhiteSpace(_config.OffWorkReminderTime)
            ? _config.OffWorkTime
            : _config.OffWorkReminderTime;
        if (!TimeSpan.TryParse(targetStr, out TimeSpan targetTime))
            targetTime = new TimeSpan(18, 0, 0);

        // Trigger within a 30-minute window starting at targetTime (catches 18:00 exact or launching at 18:02, avoids late-night false alarms)
        if (now.TimeOfDay >= targetTime && now.TimeOfDay < targetTime.Add(TimeSpan.FromMinutes(30)))
        {
            _lastClockOutRemindedDate = now.Date;
            ShowOffWorkReminderPopup(isPreview: false);
        }
    }

    private void ShowOffWorkReminderPopup(bool isPreview)
    {
        if (_clockOutReminderWindow != null && _clockOutReminderWindow.IsVisible)
        {
            _clockOutReminderWindow.Activate();
            return;
        }

        string reminderTime = string.IsNullOrWhiteSpace(_config.OffWorkReminderTime)
            ? _config.OffWorkTime
            : _config.OffWorkReminderTime;

        _clockOutReminderWindow = new ClockOutReminderWindow(
            _activeForm,
            reminderTime,
            isPreview,
            snoozeMinutes =>
            {
                _clockOutSnoozeAt = DateTime.Now.AddMinutes(snoozeMinutes);
                ShowQuote(new PetQuote
                {
                    Category = _activeForm == PetForm.Youen ? "🍊 柚恩 · 稍后提醒" : "⏰ 打卡稍后提醒",
                    Expression = PetExpression.HappySquish,
                    Effect = ComicEffectType.Sparkles,
                    Text = _activeForm == PetForm.Youen
                        ? $"好哒！{snoozeMinutes} 分钟后柚恩再弹半屏大提醒催柚恩蜜打钉钉卡！"
                        : $"收到喵！{snoozeMinutes} 分钟后再弹半屏大弹窗催你打下班卡 ✦"
                }, durationSec: 4.0);
            });
        _clockOutReminderWindow.Closed += (_, _) => _clockOutReminderWindow = null;
        _clockOutReminderWindow.Show();
        _clockOutReminderWindow.Activate();
        TriggerJellyBounce(intensity: 1.25, clickBias: 0, withHop: true);
        SpawnComicEffect(ComicEffectType.Sparkles);
    }

    // ==================== Bottom Live HUD (Off-Work + Token Balance) ====================

    private void UpdateBottomHudCountdown()
    {
        var info = WorkCountdownService.Compute(_config);
        if (info.IsWeekend)
        {
            TxtHudCountdown.Text = "周末摸鱼";
            TxtHudCountdown.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 231, 183));
        }
        else if (info.IsOffWork)
        {
            TxtHudCountdown.Text = $"已下班 {info.CountdownClock}";
            TxtHudCountdown.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 231, 183));
        }
        else
        {
            TxtHudCountdown.Text = info.CountdownClock;
            TxtHudCountdown.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(250, 245, 255));
        }
    }

    private async Task RefreshHudTokenAsync()
    {
        try
        {
            var res = await _tokenQuotaService.QueryAsync(_config);
            ApplyTokenResultToHud(res);
        }
        catch
        {
            // Keep previous display on background refresh error
        }
    }

    private bool _hasValidHudToken = false;

    private void ApplyTokenResultToHud(TokenQuotaResult res)
    {
        if (!res.Success)
        {
            TxtHudToken.ToolTip = $"Token 查询失败：{res.SecondaryDetailText}（点击打开详情卡重试）";
            // Keep previous good reading on transient background blip; show error only if never succeeded
            if (!_hasValidHudToken)
            {
                TxtHudToken.Text = "查询异常";
                TxtHudToken.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133));
            }
            return;
        }

        _hasValidHudToken = true;
        TxtHudToken.ToolTip = $"{res.ProviderDisplayName}\n{res.SecondaryDetailText}\n更新时间：{res.UpdatedAt:HH:mm:ss}";

        // Dynamic color coding when remaining percentage is known!
        if (res.RemainingRatio.HasValue)
        {
            double r = res.RemainingRatio.Value;
            TxtHudToken.Foreground = r >= 0.50
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 231, 183))
                : (r >= 0.20
                    ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36))
                    : new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133)));
        }
        else
        {
            TxtHudToken.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(253, 230, 138));
        }

        TxtHudToken.Text = !string.IsNullOrWhiteSpace(res.CompactHudText)
            ? res.CompactHudText
            : FormatCompactTokenText(res.PrimaryValueText);
    }

    private static string FormatCompactTokenText(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "--";
        // Compact large integer token counts like "786,420 Tokens" -> "786.4K"
        var m = Regex.Match(raw, @"^([\d,]+)\s*Tokens$", RegexOptions.IgnoreCase);
        if (m.Success && long.TryParse(m.Groups[1].Value.Replace(",", ""), out long n))
        {
            if (n >= 1_000_000) return $"{n / 1_000_000.0:F2}M Tok";
            if (n >= 1_000) return $"{n / 1_000.0:F1}K Tok";
            return $"{n} Tok";
        }
        // Compact "¥18.52 CNY" -> "¥18.52", "$4.3200 USD" -> "$4.32"
        string trimmed = raw.Replace(" CNY", "").Replace(" USD", "").Trim();
        return trimmed.Length > 16 ? trimmed[..16] : trimmed;
    }

    private void ToggleBottomHud()
    {
        _config.ShowBottomHud = !_config.ShowBottomHud;
        _configService.Save(_config);
        ApplyVisualConfig();
        if (_config.ShowBottomHud)
        {
            _ = RefreshHudTokenAsync();
        }
    }

    // ==================== Form Switching (Gemini Full-Body <-> Gemini Desk-Peek <-> Youen) ====================

    private void SwitchPetForm()
    {
        PetForm next = _activeForm switch
        {
            PetForm.FullBody => PetForm.DeskPeek,
            PetForm.DeskPeek => PetForm.Youen,
            _ => PetForm.FullBody
        };
        SwitchToPetForm(next);
    }

    private void SwitchToPetForm(PetForm target)
    {
        StopIdleAnimation(resetToNormal: false);
        _lastInteractionUtc = DateTime.UtcNow;
        _activeForm = target;
        _config.CurrentForm = FormToConfigTag(target);
        _configService.Save(_config);
        _quoteService.ClearAiCache();

        _isAngryHissing = false;
        _recentPokes.Clear();
        ApplyVisualConfig();
        SavePosition();
        _statusCard?.FollowAnchor(this);

        if (_config.EnableAiQuotes)
        {
            _quoteService.PrefetchNow(_config, WorkCountdownService.Compute(_config), _activeForm, usedTokens =>
            {
                Dispatcher.Invoke(() =>
                {
                    _config.SessionAiTokensUsed += usedTokens;
                    _configService.Save(_config);
                });
            });
        }

        // Squishy transformation bounce + sparkles!
        TriggerJellyBounce(intensity: 1.18, clickBias: 0.35, withHop: _activeForm != PetForm.DeskPeek);
        ShowQuote(new PetQuote
        {
            Category = _activeForm switch
            {
                PetForm.Youen => "🍊 形态切换 · 柚恩不加糖",
                PetForm.DeskPeek => "形态切换 · 趴桌仰望",
                _ => "形态切换 · 全身猫娘"
            },
            Expression = _activeForm == PetForm.DeskPeek ? PetExpression.Normal : PetExpression.HappySquish,
            Effect = ComicEffectType.Sparkles,
            Text = _activeForm switch
            {
                PetForm.Youen => "柚恩上线啦！端着不加糖冰美式陪柚恩蜜熬到 18:00，不许在桌面刷“想了”哦 (*¯︶¯*)",
                PetForm.DeskPeek => "啪叽～只留一颗圆滚滚小脑袋趴在桌上 45° 仰望你啦喵！👀",
                _ => "咻——变回全身软萌 Gemini 猫娘形态！继续 Q 弹陪摸鱼喵 🐱"
            }
        }, durationSec: 4.5);
    }

    private void ToggleAutoStart()
    {
        bool target = !AutoStartService.IsEnabled();
        var (ok, msg) = AutoStartService.SetEnabled(target);
        if (ok)
        {
            _config.EnableAutoStart = target;
            _configService.Save(_config);
            SyncAutoStartIndicators();
            ShowQuote(new PetQuote
            {
                Category = "系统设置",
                Expression = PetExpression.HappySquish,
                Effect = ComicEffectType.Sparkles,
                Text = target
                    ? "已开启开机自启！下次打开电脑本猫就第一时间出来陪你喵 🚀"
                    : "已关闭开机自启，需要我的时候再双击叫醒我哦～"
            }, durationSec: 3.6);
        }
        else
        {
            System.Windows.MessageBox.Show(msg, "开机自启提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ==================== 60FPS Q-Bounce Jelly Physics + Angry Tremor + VFX ====================

    private void OnRenderFrame(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = now - _lastFrameSeconds;
        _lastFrameSeconds = now;
        if (dt <= 0 || dt > 0.05) dt = 0.016;

        // 1. Vertical squash & stretch spring
        const double kY = 320.0;
        const double cY = 10.2;
        double aY = -kY * _qY - cY * _vY;
        _vY += aY * dt;
        _qY += _vY * dt;

        // 2. Horizontal gelatin wobble skew spring
        const double kSkew = 240.0;
        const double cSkew = 9.5;
        double aSkew = -kSkew * (_skew - _dragSwayTarget) - cSkew * _vSkew;
        _vSkew += aSkew * dt;
        _skew += _vSkew * dt;
        if (!_isDragging) _dragSwayTarget *= Math.Pow(0.05, dt);

        // 3. Spring hop
        const double kHop = 290.0;
        const double cHop = 14.5;
        double aHop = -kHop * _hopY - cHop * _vHop;
        _vHop += aHop * dt;
        _hopY += _vHop * dt;

        // 4. Choreographed Anime Idle Animation Update (JOJO / Chainsaw / Gundam)
        if (_activeIdleAnim != IdleAnimationType.None)
        {
            UpdateIdleAnimationFrame(dt, now);
        }
        else
        {
            _idleLiftY *= Math.Pow(0.01, dt);
            _idleTiltDeg *= Math.Pow(0.01, dt);
            _idleScaleBoost += (1.0 - _idleScaleBoost) * Math.Min(1.0, dt * 12.0);
            _idleShakeAmp = 0;
        }

        // 5. Angry hissing tremor OR Idle animation rumble (ORA-ORA / Chainsaw rev / Gundam boost!)
        double shakeX = 0;
        double shakeY = 0;
        double angryBreathBoost = 0;
        if (_angryShakeRemaining > 0)
        {
            _angryShakeRemaining = Math.Max(0, _angryShakeRemaining - dt);
            double amp = 5.5 * Math.Min(1.0, _angryShakeRemaining * 2.2);
            shakeX = Math.Sin(now * 62.0) * amp;
        }
        else if (_idleShakeAmp > 0.05)
        {
            shakeX = Math.Sin(now * _idleShakeFreq) * _idleShakeAmp;
            shakeY = Math.Cos(now * _idleShakeFreq * 1.37) * (_idleShakeAmp * 0.45);
        }
        if (_isAngryHissing)
        {
            angryBreathBoost = Math.Sin(now * 14.0) * 0.025;
        }

        // 6. Picked-Up Dangling Drag Pendulum Physics & 2-Frame Kicking Loop!
        if (_isDragging)
        {
            _dragAnimElapsed += dt;
            var dragFrames = GetActiveDragFrames();
            if (dragFrames.Length >= 2)
            {
                int idx = ((int)(_dragAnimElapsed / 0.165)) % dragFrames.Length;
                if (idx != _dragFrameIdx)
                {
                    _dragFrameIdx = idx;
                    PetImage.Source = dragFrames[idx];
                }
            }

            // Polling-rate-independent horizontal velocity (DIPs/s) drives a natural damped pendulum!
            double velX = (Left - _lastDragWindowX) / dt;
            _lastDragWindowX = Left;
            double desiredTarget = Math.Clamp(velX * 0.024, -26.0, 26.0);
            _dragSwingTarget += (desiredTarget - _dragSwingTarget) * Math.Min(1.0, dt * 18.0);

            // 2nd-order damped pendulum suspended from pinched hood scruff (0.5, 0.08)
            const double kPend = 132.0;
            const double cPend = 8.4;
            double aPend = -kPend * (_dragSwingAngle - _dragSwingTarget) - cPend * _dragSwingVel;
            _dragSwingVel += aPend * dt;
            _dragSwingAngle += _dragSwingVel * dt;

            // Gentle kicking wiggle even while held stationary in mid-air
            double kickWiggle = Math.Sin(_dragAnimElapsed * 12.0) * 2.0;
            double liftEase = Math.Min(1.0, _dragAnimElapsed * 8.0);

            PetImage.RenderTransformOrigin = new System.Windows.Point(0.5, 0.08);
            PetScaleTransform.ScaleX = 1.0 - 0.04 * liftEase;
            PetScaleTransform.ScaleY = 1.0 + 0.04 * liftEase;
            PetSkewTransform.AngleX = 0;
            PetRotateTransform.Angle = Math.Clamp(_dragSwingAngle + kickWiggle, -28, 28);
            PetTranslateTransform.X = 0;
            PetTranslateTransform.Y = -8.0 * liftEase;

            GroundShadow.Opacity = 0.22;
            GroundShadow.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            GroundShadow.RenderTransform = new ScaleTransform(0.62, 0.75);
            UpdateFxParticles(dt, now);
            return;
        }

        // 7. Idle breathing (resting on ground / desk)
        PetImage.RenderTransformOrigin = new System.Windows.Point(0.5, 0.92);
        double breath = _config.EnableIdleBreathing && !_isAngryHissing && _activeIdleAnim == IdleAnimationType.None
            ? Math.Sin(now * 2.5) * 0.016
            : angryBreathBoost;

        double scaleY = Math.Clamp(1.0 + _qY + breath, 0.62, 1.38);
        double scaleX = 1.0 / Math.Sqrt(scaleY);

        PetScaleTransform.ScaleX = scaleX * _idleScaleBoost;
        PetScaleTransform.ScaleY = scaleY * _idleScaleBoost;
        PetSkewTransform.AngleX = Math.Clamp(_skew, -18, 18);
        PetRotateTransform.Angle = Math.Clamp(_skew * 0.35 + _idleTiltDeg, -14, 14);
        PetTranslateTransform.X = shakeX;
        PetTranslateTransform.Y = Math.Clamp(_hopY + _idleLiftY + shakeY, -78, 16);

        double totalLift = _hopY + _idleLiftY;
        double shadowScale = Math.Clamp(scaleX * (1.0 + totalLift / 110.0), 0.52, 1.3);
        GroundShadow.Opacity = Math.Clamp(1.0 + totalLift / 95.0, 0.35, 1.0);
        GroundShadow.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
        GroundShadow.RenderTransform = new ScaleTransform(shadowScale, 1.0);

        UpdateFxParticles(dt, now);
    }

    // ==================== Choreographed Anime Idle Animation System ====================

    private void CheckAutoIdleAnimationTrigger()
    {
        if (!_config.EnableIdleAnimations || _activeIdleAnim != IdleAnimationType.None || _isAngryHissing || _isDragging || _isMouseDown)
            return;
        if (_activeForm == PetForm.Youen)
            return; // Keep Youen form in her authentic Youen persona unless user manually triggers anime idle!
        if (_activeForm == PetForm.DeskPeek && !_config.AllowIdleAnimInPeekForm)
            return;
        if (_idleFrames.Count == 0)
            return;

        int interval = Math.Clamp(_config.IdleAnimationIntervalSec, 15, 600);
        if ((DateTime.UtcNow - _lastInteractionUtc).TotalSeconds >= interval)
        {
            StartRandomIdleAnimation();
        }
    }

    private void StartRandomIdleAnimation()
    {
        var pool = new List<IdleAnimationType>();
        if (_idleFrames.ContainsKey(IdleAnimationType.JojoOra)) pool.Add(IdleAnimationType.JojoOra);
        if (_idleFrames.ContainsKey(IdleAnimationType.ChainsawTransform)) pool.Add(IdleAnimationType.ChainsawTransform);
        if (_idleFrames.ContainsKey(IdleAnimationType.GundamLaunch)) pool.Add(IdleAnimationType.GundamLaunch);
        if (pool.Count == 0) return;

        if (pool.Count > 1 && _lastPlayedIdleAnim != IdleAnimationType.None)
        {
            pool.Remove(_lastPlayedIdleAnim);
        }
        var picked = pool[_rng.Next(pool.Count)];
        StartIdleAnimation(picked);
    }

    private void StartIdleAnimation(IdleAnimationType type)
    {
        if (!_idleFrames.TryGetValue(type, out var frames) || frames.Length < 3) return;

        _lastInteractionUtc = DateTime.UtcNow;
        _isAngryHissing = false;
        _isBlinking = false;
        _bubbleHideTimer.Stop();

        _idleWasPeekForm = (_activeForm == PetForm.DeskPeek);
        if (_idleWasPeekForm)
        {
            _activeForm = PetForm.FullBody;
            ApplyVisualConfig();
        }

        _activeIdleAnim = type;
        _lastPlayedIdleAnim = type;
        _idleAnimElapsed = 0;
        _idleAnimPhase = -1;
        _idleFxPulseCooldown = 0;
        _idleLiftY = 0;
        _idleTiltDeg = 0;
        _idleShakeAmp = 0;
        // Scale up JOJO slightly so Gemini herself matches normal height while Star Platinum Cat towers above!
        _idleScaleBoost = type == IdleAnimationType.JojoOra ? 1.24 : 1.04;

        UpdateIdleAnimationFrame(0, _clock.Elapsed.TotalSeconds);
    }

    private void StopIdleAnimation(bool resetToNormal = true)
    {
        if (_activeIdleAnim == IdleAnimationType.None) return;

        bool restorePeek = _idleWasPeekForm && resetToNormal;
        _activeIdleAnim = IdleAnimationType.None;
        _idleAnimElapsed = 0;
        _idleAnimPhase = -1;
        _idleShakeAmp = 0;
        _idleLiftY = 0;
        _idleTiltDeg = 0;
        _idleScaleBoost = 1.0;
        _idleWasPeekForm = false;
        _lastInteractionUtc = DateTime.UtcNow;

        if (restorePeek)
        {
            _activeForm = PetForm.DeskPeek;
            ApplyVisualConfig();
        }

        if (resetToNormal)
        {
            _activeExpression = PetExpression.Normal;
            RefreshSpriteVisual();
            TriggerJellyBounce(intensity: 0.72, clickBias: 0, withHop: false);
            var dur = TimeSpan.FromMilliseconds(260);
            BubbleHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, dur));
        }
    }

    private void UpdateIdleAnimationFrame(double dt, double now)
    {
        if (!_idleFrames.TryGetValue(_activeIdleAnim, out var frames))
        {
            StopIdleAnimation(resetToNormal: true);
            return;
        }

        _idleAnimElapsed += dt;
        _idleFxPulseCooldown -= dt;

        if (_activeIdleAnim == IdleAnimationType.JojoOra)
        {
            // Phase 0 (0.0..1.35s): Stand Summon | Phase 1 (1.35..3.40s): Stand ORA-ORA | Phase 2 (3.40..5.20s): Point Finish
            if (_idleAnimElapsed < 1.35)
            {
                if (_idleAnimPhase != 0)
                {
                    _idleAnimPhase = 0;
                    PetImage.Source = frames[0];
                    TriggerJellyBounce(intensity: 0.95, clickBias: 0, withHop: false);
                    ShowIdleBubble("JOJO · 白金猫之星", "白金猫之星——现身吧！", System.Windows.Media.Color.FromRgb(109, 40, 217));
                    SpawnComicEffect(ComicEffectType.JojoMenacing);
                }
                _idleShakeAmp = 0.8;
                _idleShakeFreq = 35.0;
            }
            else if (_idleAnimElapsed < 3.40)
            {
                if (_idleAnimPhase != 1)
                {
                    _idleAnimPhase = 1;
                    PetImage.Source = frames[1];
                    TriggerJellyBounce(intensity: 1.05, clickBias: -0.35, withHop: false);
                    ShowIdleBubble("JOJO · 欧拉连打", "オラオラオラオラオラ——！！", System.Windows.Media.Color.FromRgb(126, 34, 206));
                }
                _idleShakeAmp = 3.8;
                _idleShakeFreq = 68.0;
                if (_idleFxPulseCooldown <= 0)
                {
                    _idleFxPulseCooldown = 0.24;
                    SpawnJojoOraBurst();
                }
            }
            else if (_idleAnimElapsed < 5.20)
            {
                if (_idleAnimPhase != 2)
                {
                    _idleAnimPhase = 2;
                    PetImage.Source = frames[2];
                    _idleShakeAmp = 0;
                    TriggerJellyBounce(intensity: 0.88, clickBias: 0.3, withHop: true);
                    ShowIdleBubble("JOJO · やれやれだぜ", "真是够了……离下班又近了一秒喵。", System.Windows.Media.Color.FromRgb(91, 33, 182));
                    SpawnComicEffect(ComicEffectType.Sparkles);
                }
            }
            else
            {
                StopIdleAnimation(resetToNormal: true);
            }
        }
        else if (_activeIdleAnim == IdleAnimationType.ChainsawTransform)
        {
            // Phase 0 (0.0..1.20s): Grab Ring | Phase 1 (1.20..2.30s): Yank Cord! | Phase 2 (2.30..5.10s): Chainsaw Cat-Devil!
            if (_idleAnimElapsed < 1.20)
            {
                if (_idleAnimPhase != 0)
                {
                    _idleAnimPhase = 0;
                    PetImage.Source = frames[0];
                    TriggerJellyBounce(intensity: 0.85, clickBias: 0.15, withHop: false);
                    ShowIdleBubble("电锯人 · 拉绳就位", "摸鱼能量蓄满……抓紧胸口启动拉环！", System.Windows.Media.Color.FromRgb(190, 24, 93));
                }
                _idleShakeAmp = 0;
            }
            else if (_idleAnimElapsed < 2.30)
            {
                if (_idleAnimPhase != 1)
                {
                    _idleAnimPhase = 1;
                    PetImage.Source = frames[1];
                    _vSkew = -140.0;
                    TriggerJellyBounce(intensity: 1.15, clickBias: -0.5, withHop: false);
                    ShowIdleBubble("电锯人 · 拉绳点火", "拉——！！嗡嗡嗡启动！！⚡", System.Windows.Media.Color.FromRgb(220, 38, 38));
                    SpawnChainsawSparks(burstCount: 5);
                }
                _idleShakeAmp = 2.6;
                _idleShakeFreq = 56.0;
            }
            else if (_idleAnimElapsed < 5.10)
            {
                if (_idleAnimPhase != 2)
                {
                    _idleAnimPhase = 2;
                    PetImage.Source = frames[2];
                    TriggerJellyBounce(intensity: 1.22, clickBias: 0, withHop: true);
                    ShowIdleBubble("电锯猫恶魔参上！", "嗡嗡嗡！！区区需求全给你锯成碎片！！", System.Windows.Media.Color.FromRgb(234, 88, 12));
                    SpawnChainsawSparks(burstCount: 6);
                }
                _idleShakeAmp = 3.1;
                _idleShakeFreq = 78.0;
                if (_idleFxPulseCooldown <= 0)
                {
                    _idleFxPulseCooldown = 0.28;
                    SpawnChainsawSparks(burstCount: 3);
                }
            }
            else
            {
                StopIdleAnimation(resetToNormal: true);
            }
        }
        else if (_activeIdleAnim == IdleAnimationType.GundamLaunch)
        {
            // Phase 0 (0.0..1.20s): Catapult Crouch | Phase 1 (1.20..2.35s): Ignition + Newtype Flash | Phase 2 (2.35..5.05s): Real Launch Flight Arc!
            if (_idleAnimElapsed < 1.20)
            {
                if (_idleAnimPhase != 0)
                {
                    _idleAnimPhase = 0;
                    PetImage.Source = frames[0];
                    _qY = -0.15;
                    ShowIdleBubble("高达 · 弹射就位", "Gemini 猫猫，弹射轨道准备就绪！", System.Windows.Media.Color.FromRgb(185, 28, 28));
                }
                _idleShakeAmp = 0.6;
                _idleShakeFreq = 40.0;
            }
            else if (_idleAnimElapsed < 2.35)
            {
                if (_idleAnimPhase != 1)
                {
                    _idleAnimPhase = 1;
                    PetImage.Source = frames[1];
                    TriggerJellyBounce(intensity: 1.0, clickBias: 0.25, withHop: false);
                    ShowIdleBubble("高达 · 新人类闪光⚡", "推进器点火——Gemini 猫猫，出击！", System.Windows.Media.Color.FromRgb(220, 38, 38));
                    SpawnComicEffect(ComicEffectType.GundamNewtype);
                }
                _idleShakeAmp = 3.0;
                _idleShakeFreq = 64.0;
                if (_idleFxPulseCooldown <= 0)
                {
                    _idleFxPulseCooldown = 0.22;
                    SpawnGundamBoosterTrail();
                }
            }
            else if (_idleAnimElapsed < 5.05)
            {
                if (_idleAnimPhase != 2)
                {
                    _idleAnimPhase = 2;
                    PetImage.Source = frames[2];
                    _idleShakeAmp = 0.9;
                    _idleShakeFreq = 45.0;
                    ShowIdleBubble("高达 · 三倍速出击！", "推进巡航中～前方目标：18:00 准点下班！", System.Windows.Media.Color.FromRgb(37, 99, 235));
                }

                // Smooth upward takeoff -> buoyant midair glide -> gentle landing arc!
                double t = (_idleAnimElapsed - 2.35) / 2.70; // 0..1
                if (t < 0.22)
                {
                    double ease = 1.0 - Math.Pow(1.0 - t / 0.22, 2.0);
                    _idleLiftY = -48.0 * ease;
                    _idleTiltDeg = 5.5 * ease;
                }
                else if (t < 0.80)
                {
                    _idleLiftY = -48.0 + Math.Sin(now * 6.5) * 6.0;
                    _idleTiltDeg = 5.5 + Math.Sin(now * 5.0) * 1.8;
                }
                else
                {
                    double easeDown = (t - 0.80) / 0.20;
                    _idleLiftY = -48.0 * (1.0 - easeDown * easeDown);
                    _idleTiltDeg = 5.5 * (1.0 - easeDown);
                }

                if (_idleFxPulseCooldown <= 0)
                {
                    _idleFxPulseCooldown = 0.20;
                    SpawnGundamBoosterTrail();
                }
            }
            else
            {
                StopIdleAnimation(resetToNormal: true);
            }
        }
    }

    private void ShowIdleBubble(string tag, string text, System.Windows.Media.Color tagColor)
    {
        BubbleTagText.Text = tag;
        BubbleTagBorder.Background = new SolidColorBrush(tagColor);
        BubbleAiBadge.Visibility = Visibility.Collapsed;
        BubbleContentText.Text = text;

        var dur = TimeSpan.FromMilliseconds(200);
        BubbleHost.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, dur));
        BubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.86, 1.0, dur));
        BubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1.0, dur));
        BubbleSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, dur));
    }

    private void SpawnJojoOraBurst()
    {
        double w = FxCanvas.Width, h = FxCanvas.Height;
        string[] texts = { "オラ!", "🐾", "オラァ!", "💥" };
        for (int i = 0; i < 2; i++)
        {
            string sym = texts[_rng.Next(texts.Length)];
            var col = i == 0
                ? System.Windows.Media.Color.FromRgb(192, 132, 252)
                : System.Windows.Media.Color.FromRgb(244, 114, 182);
            var tb = new TextBlock
            {
                Text = sym,
                FontFamily = new System.Windows.Media.FontFamily("Meiryo, Microsoft YaHei UI"),
                FontSize = 15 + _rng.Next(6),
                FontWeight = FontWeights.Black,
                Foreground = new SolidColorBrush(col),
                Effect = new DropShadowEffect { Color = System.Windows.Media.Color.FromRgb(30, 10, 52), BlurRadius = 5, ShadowDepth = 1 }
            };
            double sx = w * 0.14 + _rng.NextDouble() * w * 0.28;
            double sy = h * 0.16 + _rng.NextDouble() * h * 0.34;
            AddParticle(tb, sx, sy, -55 - _rng.NextDouble() * 35, (_rng.NextDouble() - 0.5) * 28, 0.72);
        }
    }

    private void SpawnChainsawSparks(int burstCount)
    {
        double w = FxCanvas.Width, h = FxCanvas.Height;
        string[] syms = { "⚡", "✦", "💥", "★" };
        System.Windows.Media.Color[] cols =
        {
            System.Windows.Media.Color.FromRgb(251, 146, 60),
            System.Windows.Media.Color.FromRgb(253, 224, 71),
            System.Windows.Media.Color.FromRgb(248, 113, 113),
        };
        for (int i = 0; i < burstCount; i++)
        {
            var col = cols[i % cols.Length];
            var tb = new TextBlock
            {
                Text = syms[_rng.Next(syms.Length)],
                FontSize = 14 + _rng.Next(7),
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(col),
                Effect = new DropShadowEffect { Color = col, BlurRadius = 8, ShadowDepth = 0 }
            };
            double sx = w * 0.18 + _rng.NextDouble() * w * 0.64;
            double sy = h * 0.25 + _rng.NextDouble() * h * 0.35;
            AddParticle(tb, sx, sy, (_rng.NextDouble() - 0.5) * 75, -30 - _rng.NextDouble() * 35, 0.85);
        }
    }

    private void SpawnGundamBoosterTrail()
    {
        double w = FxCanvas.Width, h = FxCanvas.Height;
        string[] syms = { "✦", "✧", "●", "⚡" };
        System.Windows.Media.Color[] cols =
        {
            System.Windows.Media.Color.FromRgb(56, 189, 248),
            System.Windows.Media.Color.FromRgb(244, 114, 182),
            System.Windows.Media.Color.FromRgb(186, 230, 253),
        };
        for (int i = 0; i < 2; i++)
        {
            var col = cols[_rng.Next(cols.Length)];
            var tb = new TextBlock
            {
                Text = syms[_rng.Next(syms.Length)],
                FontSize = 13 + _rng.Next(6),
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(col),
                Effect = new DropShadowEffect { Color = col, BlurRadius = 9, ShadowDepth = 0 }
            };
            double sx = w * 0.22 + _rng.NextDouble() * w * 0.20;
            double sy = h * 0.62 + _rng.NextDouble() * h * 0.16 + _idleLiftY;
            AddParticle(tb, sx, sy, -48 - _rng.NextDouble() * 25, 34 + _rng.NextDouble() * 22, 0.78);
        }
    }

    private void TriggerJellyBounce(double intensity = 1.0, double clickBias = 0.0, bool withHop = false)
    {
        _qY = -0.22 * intensity;
        _vY = -2.1 * intensity;
        _vSkew += (clickBias == 0 ? (_rng.NextDouble() * 2 - 1) : clickBias) * 95.0 * intensity;
        if (withHop)
        {
            _vHop = -185.0 * intensity;
        }
    }

    private void TriggerNaturalBlink()
    {
        _blinkTimer.Interval = TimeSpan.FromSeconds(3.2 + _rng.NextDouble() * 3.0);
        if (!_config.EnableAutoBlink || _activeExpression != PetExpression.Normal || _isDragging || _isAngryHissing || _activeIdleAnim != IdleAnimationType.None)
            return;

        _isBlinking = true;
        RefreshSpriteVisual();
        _blinkCloseTimer.Stop();
        _blinkCloseTimer.Start();
    }

    private void RefreshSpriteVisual()
    {
        if (!_spritesByForm.TryGetValue(_activeForm, out var dict) || dict.Count == 0)
        {
            if (!_spritesByForm.TryGetValue(PetForm.FullBody, out dict) || dict.Count == 0)
                return;
        }

        PetExpression key = (_activeExpression == PetExpression.Normal && _isBlinking)
            ? PetExpression.Blink
            : _activeExpression;

        // Graceful expression mapping for Youen form if an anime-only expression is triggered manually
        if (_activeForm == PetForm.Youen && !dict.ContainsKey(key))
        {
            key = key switch
            {
                PetExpression.JojoRohan or PetExpression.JojoDio => PetExpression.AngryHiss,
                PetExpression.GundamNewtype or PetExpression.CsmMakima => PetExpression.YouenShock,
                PetExpression.CsmDenjiPower => PetExpression.HappySquish,
                _ => PetExpression.Normal
            };
        }

        if (dict.TryGetValue(key, out var bmp) || dict.TryGetValue(PetExpression.Normal, out bmp))
        {
            PetImage.Source = bmp;
        }
    }

    // ==================== Mouse Interactions ====================

    private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        AnimateOpacity(HoverActions, 1.0, 180);
    }

    private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging)
        {
            AnimateOpacity(HoverActions, 0.0, 260);
        }
    }

    private void PetImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _lastInteractionUtc = DateTime.UtcNow;
        if (_activeIdleAnim != IdleAnimationType.None)
        {
            StopIdleAnimation(resetToNormal: false);
            RefreshSpriteVisual();
        }
        if (e.ClickCount == 2)
        {
            _isMouseDown = false;
            _isDragging = false;
            PetImage.ReleaseMouseCapture();
            TriggerJellyBounce(intensity: 1.15, clickBias: 0, withHop: true);
            SpawnComicEffect(ComicEffectType.Sparkles);
            ToggleStatusCard();
            e.Handled = true;
            return;
        }

        _isMouseDown = true;
        _isDragging = false;
        // Use true hardware OS screen pixel cursor position + per-monitor DPI scaling -> ZERO drift at 125%/150%/200%!
        var dpi = VisualTreeHelper.GetDpi(this);
        _dragDpiScaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        _dragDpiScaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
        _dragStartCursorPx = Forms.Control.MousePosition;
        _windowStartPos = new System.Windows.Point(Left, Top);
        _lastDragWindowX = Left;
        PetImage.CaptureMouse();

        _qY = -0.10;
        _vY = -0.6;
        e.Handled = true;
    }

    private void PetImage_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isMouseDown) return;

        var curPx = Forms.Control.MousePosition;
        var dpi = VisualTreeHelper.GetDpi(this);
        double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

        // Re-anchor smoothly if dragged across monitors with different DPI scales
        if (Math.Abs(scaleX - _dragDpiScaleX) > 0.001 || Math.Abs(scaleY - _dragDpiScaleY) > 0.001)
        {
            _dragDpiScaleX = scaleX;
            _dragDpiScaleY = scaleY;
            _dragStartCursorPx = curPx;
            _windowStartPos = new System.Windows.Point(Left, Top);
        }

        double dxDip = (curPx.X - _dragStartCursorPx.X) / scaleX;
        double dyDip = (curPx.Y - _dragStartCursorPx.Y) / scaleY;

        if (!_isDragging && (Math.Abs(dxDip) > 5.0 || Math.Abs(dyDip) > 5.0))
        {
            _isDragging = true;
            _isAngryHissing = false;
            _angryShakeRemaining = 0;
            _dragAnimElapsed = 0;
            _dragFrameIdx = -1;
            _dragSwingAngle = 0;
            _dragSwingVel = 0;
            _dragSwingTarget = 0;
            _lastDragWindowX = Left;
            _isBlinking = false;
            _bubbleHideTimer.Stop();

            // Show adorable flustered picked-up speech bubble matching active character!
            if (_activeForm == PetForm.Youen)
            {
                ShowIdleBubble("🍊 柚恩被拎起来啦", YouenDragLines[_rng.Next(YouenDragLines.Length)], System.Windows.Media.Color.FromRgb(234, 88, 12));
            }
            else
            {
                ShowIdleBubble("被拎起来啦", DragLines[_rng.Next(DragLines.Length)], System.Windows.Media.Color.FromRgb(168, 85, 247));
            }
        }

        if (_isDragging)
        {
            Left = _windowStartPos.X + dxDip;
            Top = _windowStartPos.Y + dyDip;
            _statusCard?.FollowAnchor(this);
        }
    }

    private void FinishDragDrop()
    {
        _isDragging = false;
        _dragSwayTarget = 0;
        _dragSwingAngle = 0;
        _dragSwingVel = 0;
        _dragSwingTarget = 0;
        _dragFrameIdx = -1;
        _lastInteractionUtc = DateTime.UtcNow;

        PetImage.RenderTransformOrigin = new System.Windows.Point(0.5, 0.92);
        RefreshSpriteVisual();

        // Soft landing mochi squish bounce + fade out drag bubble smoothly!
        TriggerJellyBounce(intensity: 0.92, clickBias: 0, withHop: false);
        _bubbleHideTimer.Stop();
        _bubbleHideTimer.Interval = TimeSpan.FromSeconds(1.2);
        _bubbleHideTimer.Start();

        SavePosition();
        _statusCard?.FollowAnchor(this);
    }

    private void PetImage_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isMouseDown) return;
        _isMouseDown = false;
        if (_isDragging)
        {
            FinishDragDrop();
        }
    }

    private void PetImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isMouseDown) return;
        _isMouseDown = false;
        PetImage.ReleaseMouseCapture();

        if (_isDragging)
        {
            FinishDragDrop();
        }
        else
        {
            System.Windows.Point local = e.GetPosition(PetImage);
            double normX = (local.X / Math.Max(1, PetImage.ActualWidth)) * 2.0 - 1.0;
            PerformPoke(-normX);
        }
        e.Handled = true;
    }

    private void PetImage_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        SyncAutoStartIndicators();
        PetContextMenu.PlacementTarget = PetImage;
        PetContextMenu.IsOpen = true;
        e.Handled = true;
    }

    // ==================== Poke / Rage Hissing / Anime Expression Morph ====================

    private void PerformPoke(double clickBias)
    {
        _lastInteractionUtc = DateTime.UtcNow;
        if (_activeIdleAnim != IdleAnimationType.None) StopIdleAnimation(resetToNormal: false);
        DateTime nowUtc = DateTime.UtcNow;
        _recentPokes.Enqueue(nowUtc);
        while (_recentPokes.Count > 0 && (nowUtc - _recentPokes.Peek()).TotalSeconds > 9.0)
        {
            _recentPokes.Dequeue();
        }

        int threshold = Math.Clamp(_config.RagePokeThreshold, 3, 20);

        // Already enraged & still poking -> escalate hissing shake!
        if (_isAngryHissing)
        {
            TriggerJellyBounce(intensity: 1.2, clickBias: clickBias, withHop: true);
            _angryShakeRemaining = 0.85;
            ShowQuote(_quoteService.GetAngryHissQuote(_activeForm, escalated: true), durationSec: 5.5);
            return;
        }

        // Reached rage threshold -> enter full cat-hissing angry pose!
        if (_recentPokes.Count >= threshold)
        {
            _isAngryHissing = true;
            TriggerJellyBounce(intensity: 1.32, clickBias: clickBias, withHop: true);
            _angryShakeRemaining = 0.85;
            ShowQuote(_quoteService.GetAngryHissQuote(_activeForm, escalated: false), durationSec: 5.8);
            return;
        }

        // One poke away from exploding -> hilarious warning!
        if (_recentPokes.Count == threshold - 1)
        {
            TriggerJellyBounce(intensity: 1.15, clickBias: clickBias, withHop: false);
            _angryShakeRemaining = 0.35;
            ShowQuote(_quoteService.GetWarningQuote(_activeForm), durationSec: 3.8);
            return;
        }

        // Normal playful poke -> Q-bounce + random anime quip + facial-feature morph!
        TriggerJellyBounce(intensity: 1.08, clickBias: clickBias, withHop: _rng.NextDouble() < 0.35);

        var countdown = WorkCountdownService.Compute(_config);
        var quote = _quoteService.GetNextQuote(_config, countdown, _activeForm, usedTokens =>
        {
            Dispatcher.Invoke(() =>
            {
                _config.SessionAiTokensUsed += usedTokens;
                if (_config.TokenProvider == "demo" && _config.LocalRemainingTokens > usedTokens)
                {
                    _config.LocalRemainingTokens -= usedTokens;
                    ApplyTokenResultToHud(TokenQuotaService.BuildLocalDemoResult(_config));
                }
                _configService.Save(_config);
            });
        });

        ShowQuote(quote);
    }

    private void TriggerSpecificExpression(PetExpression expr)
    {
        _lastInteractionUtc = DateTime.UtcNow;
        if (_activeIdleAnim != IdleAnimationType.None) StopIdleAnimation(resetToNormal: false);
        if (expr == PetExpression.Normal)
        {
            HideBubbleAndResetFace();
            return;
        }
        if (expr == PetExpression.AngryHiss)
        {
            _isAngryHissing = true;
            _angryShakeRemaining = 0.85;
            TriggerJellyBounce(intensity: 1.25, clickBias: 0.25, withHop: true);
            ShowQuote(_quoteService.GetAngryHissQuote(_activeForm, escalated: false), durationSec: 5.8);
            return;
        }

        _isAngryHissing = false;
        TriggerJellyBounce(intensity: 1.12, clickBias: 0.25, withHop: true);
        var quote = _quoteService.GetQuoteForExpression(expr, _activeForm);
        ShowQuote(quote, durationSec: 5.5);
    }

    private void ShowQuote(PetQuote quote, double durationSec = 4.8)
    {
        _activeExpression = quote.Expression;
        _isBlinking = false;
        RefreshSpriteVisual();

        BubbleContentText.Text = quote.Text;
        BubbleTagText.Text = GetExpressionDisplayTag(quote);
        BubbleTagBorder.Background = GetTagBrush(quote.Category, quote.Expression);
        BubbleAiBadge.Visibility = quote.IsAiGenerated ? Visibility.Visible : Visibility.Collapsed;

        SpawnComicEffect(quote.Effect);

        var dur = TimeSpan.FromMilliseconds(220);
        BubbleHost.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, dur));
        BubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.82, 1.0, dur)
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 }
        });
        BubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.82, 1.0, dur)
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 }
        });
        BubbleSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, dur)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });

        _bubbleHideTimer.Stop();
        _bubbleHideTimer.Interval = TimeSpan.FromSeconds(durationSec);
        _bubbleHideTimer.Start();
    }

    private void HideBubbleAndResetFace()
    {
        _bubbleHideTimer.Stop();
        if (_isAngryHissing)
        {
            _isAngryHissing = false;
            _recentPokes.Clear();
        }
        _activeExpression = PetExpression.Normal;
        RefreshSpriteVisual();

        var dur = TimeSpan.FromMilliseconds(280);
        BubbleHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, dur));
        BubbleSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 8, dur));
    }

    private static string GetExpressionDisplayTag(PetQuote quote) => quote.Expression switch
    {
        PetExpression.AngryHiss => quote.Category.Contains("柚恩") ? $"💢 {quote.Category}" : $"😾 {quote.Category}",
        PetExpression.YouenShock => $"😱 {quote.Category}",
        PetExpression.JojoRohan => "JOJO · 岸边露伴",
        PetExpression.JojoDio => "JOJO · DIO",
        PetExpression.GundamNewtype => "高达 · 新人类",
        PetExpression.CsmMakima => "电锯人 · 玛奇玛",
        PetExpression.CsmDenjiPower => "电锯人 · 帕瓦/电次",
        _ => quote.Category
    };

    private static SolidColorBrush GetTagBrush(string category, PetExpression expr)
    {
        if (expr == PetExpression.AngryHiss || category.Contains("警告") || category.Contains("红温") || category.Contains("出去"))
            return new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38));

        if (category.Contains("柚恩"))
        {
            if (category.Contains("圣经") || category.Contains("才艺") || category.Contains("冰美式"))
                return new SolidColorBrush(System.Windows.Media.Color.FromRgb(234, 88, 12)); // Signature Youen tangerine orange!
            if (category.Contains("曹操"))
                return new SolidColorBrush(System.Windows.Media.Color.FromRgb(180, 83, 9));
            return new SolidColorBrush(System.Windows.Media.Color.FromRgb(2, 132, 199)); // Cool sky-blue matching her official 1.0 ribbon!
        }

        return category switch
        {
            "JOJO" => new SolidColorBrush(System.Windows.Media.Color.FromRgb(109, 40, 217)),
            "高达" => new SolidColorBrush(System.Windows.Media.Color.FromRgb(185, 28, 28)),
            "电锯人" => new SolidColorBrush(System.Windows.Media.Color.FromRgb(190, 24, 93)),
            _ => new SolidColorBrush(System.Windows.Media.Color.FromRgb(76, 53, 128))
        };
    }

    // ==================== Comic VFX Particle System ====================

    private void SpawnComicEffect(ComicEffectType effect)
    {
        if (effect == ComicEffectType.None) return;

        double w = FxCanvas.Width;
        double h = FxCanvas.Height;

        if (effect == ComicEffectType.AngryHiss)
        {
            // Fierce angry cat-hissing comic bursts: 💢 + bold red "哈!!" + angry sparks!
            (string text, double x, double y, double sz, System.Windows.Media.Color col)[] items =
            {
                ("💢", 20, h * 0.14, 24, System.Windows.Media.Color.FromRgb(239, 68, 68)),
                ("哈!!", w - 68, h * 0.10, 22, System.Windows.Media.Color.FromRgb(251, 113, 133)),
                ("⚡", 12, h * 0.42, 20, System.Windows.Media.Color.FromRgb(251, 191, 36)),
                ("💢", w - 48, h * 0.40, 22, System.Windows.Media.Color.FromRgb(239, 68, 68)),
            };
            foreach (var (text, sx, sy, sz, col) in items)
            {
                var tb = new TextBlock
                {
                    Text = text,
                    FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                    FontSize = sz,
                    FontWeight = FontWeights.Black,
                    Foreground = new SolidColorBrush(col),
                    Effect = new DropShadowEffect
                    {
                        Color = System.Windows.Media.Color.FromRgb(60, 5, 10),
                        BlurRadius = 5,
                        ShadowDepth = 2,
                        Opacity = 0.95
                    }
                };
                AddParticle(tb, sx, sy, (sx < w / 2 ? -18 : 18), -26 - _rng.NextDouble() * 14, 1.85);
            }
        }
        else if (effect == ComicEffectType.JojoMenacing)
        {
            (double x, double y, double sz)[] spots =
            {
                (16, h * 0.22, 24),
                (w - 50, h * 0.16, 26),
                (8, h * 0.50, 20),
                (w - 42, h * 0.45, 22)
            };
            foreach (var (sx, sy, sz) in spots)
            {
                var tb = new TextBlock
                {
                    Text = "ゴ",
                    FontFamily = new System.Windows.Media.FontFamily("Meiryo, Microsoft YaHei UI"),
                    FontSize = sz,
                    FontWeight = FontWeights.Black,
                    Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(168, 85, 247)),
                    Effect = new DropShadowEffect
                    {
                        Color = System.Windows.Media.Color.FromRgb(25, 10, 45),
                        BlurRadius = 4,
                        ShadowDepth = 2,
                        Opacity = 0.95
                    }
                };
                AddParticle(tb, sx, sy, (_rng.NextDouble() - 0.5) * 8, -16 - _rng.NextDouble() * 10, 2.2);
            }
        }
        else if (effect == ComicEffectType.GundamNewtype)
        {
            (string sym, double x, double y, double sz, System.Windows.Media.Color col)[] flashes =
            {
                ("⚡", w * 0.24, h * 0.08, 28, System.Windows.Media.Color.FromRgb(253, 224, 71)),
                ("✦", w * 0.50 - 14, h * 0.02, 30, System.Windows.Media.Color.FromRgb(244, 114, 182)),
                ("⚡", w * 0.72, h * 0.09, 26, System.Windows.Media.Color.FromRgb(56, 189, 248)),
            };
            foreach (var (sym, sx, sy, sz, col) in flashes)
            {
                var tb = new TextBlock
                {
                    Text = sym,
                    FontSize = sz,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(col),
                    Effect = new DropShadowEffect { Color = col, BlurRadius = 12, ShadowDepth = 0, Opacity = 0.95 }
                };
                AddParticle(tb, sx, sy, (sx - w * 0.5) * 0.25, -22, 1.35);
            }
        }
        else if (effect == ComicEffectType.CsmAura)
        {
            string[] syms = { "✦", "💢", "⚡", "★" };
            for (int i = 0; i < 4; i++)
            {
                double sx = i % 2 == 0 ? 18 + _rng.NextDouble() * 24 : w - 50 + _rng.NextDouble() * 20;
                double sy = h * (0.18 + i * 0.12);
                var col = i % 2 == 0
                    ? System.Windows.Media.Color.FromRgb(251, 113, 133)
                    : System.Windows.Media.Color.FromRgb(251, 191, 36);
                var tb = new TextBlock
                {
                    Text = syms[i % syms.Length],
                    FontSize = 18 + _rng.Next(6),
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(col),
                    Effect = new DropShadowEffect { Color = System.Windows.Media.Color.FromRgb(80, 10, 25), BlurRadius = 6, ShadowDepth = 0 }
                };
                AddParticle(tb, sx, sy, (sx < w / 2 ? -14 : 14), -24, 1.65);
            }
        }
        else
        {
            string[] syms = { "✦", "♥", "✧", "🐾" };
            System.Windows.Media.Color[] cols =
            {
                System.Windows.Media.Color.FromRgb(196, 181, 253),
                System.Windows.Media.Color.FromRgb(244, 114, 182),
                System.Windows.Media.Color.FromRgb(253, 224, 71),
                System.Windows.Media.Color.FromRgb(125, 211, 252),
            };

            for (int i = 0; i < 5; i++)
            {
                double sx = w * 0.22 + _rng.NextDouble() * w * 0.56;
                double sy = h * 0.16 + _rng.NextDouble() * h * 0.25;
                var col = cols[i % cols.Length];
                var tb = new TextBlock
                {
                    Text = syms[i % syms.Length],
                    FontSize = 15 + _rng.Next(7),
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(col),
                    Effect = new DropShadowEffect { Color = col, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.85 }
                };
                AddParticle(tb, sx, sy, (_rng.NextDouble() - 0.5) * 38, -32 - _rng.NextDouble() * 24, 1.35);
            }
        }
    }

    private void AddParticle(UIElement el, double x, double y, double vx, double vy, double life)
    {
        Canvas.SetLeft(el, x);
        Canvas.SetTop(el, y);
        FxCanvas.Children.Add(el);
        _fxParticles.Add(new FxParticle
        {
            Element = el,
            X = x,
            Y = y,
            Vx = vx,
            Vy = vy,
            Age = 0,
            Life = life,
            WobblePhase = _rng.NextDouble() * Math.PI * 2
        });
    }

    private void UpdateFxParticles(double dt, double now)
    {
        for (int i = _fxParticles.Count - 1; i >= 0; i--)
        {
            var p = _fxParticles[i];
            p.Age += dt;
            if (p.Age >= p.Life)
            {
                FxCanvas.Children.Remove(p.Element);
                _fxParticles.RemoveAt(i);
                continue;
            }

            p.X += p.Vx * dt + Math.Sin(now * 9.0 + p.WobblePhase) * 0.55;
            p.Y += p.Vy * dt;
            double t = p.Age / p.Life;
            double alpha = t < 0.18 ? t / 0.18 : (1.0 - (t - 0.18) / 0.82);

            Canvas.SetLeft(p.Element, p.X);
            Canvas.SetTop(p.Element, p.Y);
            p.Element.Opacity = Math.Clamp(alpha, 0, 1);
        }
    }

    // ==================== Child Windows: Everything Search, Status Card & Settings ====================

    private void ToggleClipboardHistory()
    {
        if (_clipboardWindow != null && _clipboardWindow.IsVisible)
        {
            _clipboardWindow.Hide();
            return;
        }

        if (_clipboardWindow == null)
        {
            _clipboardWindow = new ClipboardHistoryWindow(_clipboardService);
        }

        _clipboardWindow.SetTopmost(_config.AlwaysOnTop);
        _clipboardWindow.OpenAndFocus(this);
        TriggerJellyBounce(intensity: 0.65, clickBias: 0, withHop: false);
    }

    private void ToggleQuickTimer()
    {
        if (_quickTimerWindow != null && _quickTimerWindow.IsVisible)
        {
            _quickTimerWindow.Hide();
            return;
        }

        if (_quickTimerWindow == null)
        {
            _quickTimerWindow = new QuickTimerWindow(
                _config,
                StartQuickTimer,
                TogglePauseQuickTimer,
                CancelQuickTimer,
                (enabled, mins) =>
                {
                    _config.EnableHealthReminder = enabled;
                    _config.HealthReminderMinutes = Math.Clamp(mins, 10, 240);
                    _configService.Save(_config);
                    _nextHealthReminderUtc = DateTime.UtcNow.AddMinutes(_config.HealthReminderMinutes);
                },
                ShowHealthReminderBubble);
        }

        _quickTimerWindow.SetTopmost(_config.AlwaysOnTop);
        _quickTimerWindow.SyncHealthUi(_config);
        TickQuickTimer();
        _quickTimerWindow.OpenNear(this);
    }

    private void EnsureSearchWindowCreated()
    {
        if (_searchWindow == null)
        {
            _searchWindow = new EverythingSearchWindow(
                _everythingService,
                _formulaService,
                () => _activeForm,
                _config.SearchWindowWidth,
                _config.SearchWindowHeight,
                (w, h) =>
                {
                    _config.SearchWindowWidth = w;
                    _config.SearchWindowHeight = h;
                    _configService.Save(_config);
                });
        }
    }

    private void ToggleEverythingSearch()
    {
        if (_searchWindow != null && _searchWindow.IsVisible)
        {
            _searchWindow.Hide();
            return;
        }

        EnsureSearchWindowCreated();
        _searchWindow!.SetTopmost(_config.AlwaysOnTop);
        _searchWindow.OpenAndFocus(this, openFormulaPanel: false);
        TriggerJellyBounce(intensity: 0.72, clickBias: 0, withHop: false);
    }

    private void OpenFormulaCalculator()
    {
        EnsureSearchWindowCreated();
        _searchWindow!.SetTopmost(_config.AlwaysOnTop);
        _searchWindow.OpenAndFocus(this, openFormulaPanel: true);
        TriggerJellyBounce(intensity: 0.72, clickBias: 0.12, withHop: false);
    }

    private void ToggleStatusCard()
    {
        if (_statusCard != null && _statusCard.IsVisible)
        {
            _statusCard.Hide();
            return;
        }

        if (_statusCard == null)
        {
            _statusCard = new StatusCardWindow(
                () => _config,
                _tokenQuotaService,
                OpenSettings,
                () => PerformPoke(0.15),
                res => Dispatcher.Invoke(() => ApplyTokenResultToHud(res)));
        }

        _statusCard.SetTopmost(_config.AlwaysOnTop);
        _statusCard.FollowAnchor(this);
        _statusCard.Show();
        _statusCard.Activate();
        _statusCard.RefreshAllAsync();
    }

    private void OpenSettings()
    {
        if (_settingsWindow != null && _settingsWindow.IsVisible)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_config, _tokenQuotaService, _quoteService, async updated =>
        {
            _config = updated;
            _configService.Save(_config);
            _quoteService.ClearAiCache();
            _nextHealthReminderUtc = DateTime.UtcNow.AddMinutes(Math.Clamp(_config.HealthReminderMinutes, 10, 240));
            _quickTimerWindow?.SyncHealthUi(_config);
            ApplyVisualConfig();
            SyncAutoStartIndicators();
            _statusCard?.FollowAnchor(this);
            if (_statusCard != null && _statusCard.IsVisible)
            {
                _statusCard.RefreshAllAsync();
            }
            if (_config.EnableAiQuotes)
            {
                _quoteService.PrefetchNow(_config, WorkCountdownService.Compute(_config), _activeForm, usedTokens =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        _config.SessionAiTokensUsed += usedTokens;
                        _configService.Save(_config);
                    });
                });
            }
            await RefreshHudTokenAsync();
            TriggerJellyBounce(0.95, 0.2, withHop: true);
        });
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    // ==================== Button & Context Menu Handlers ====================

    private void BtnStatusCard_Click(object sender, RoutedEventArgs e) => ToggleStatusCard();
    private void BtnEverythingSearch_Click(object sender, RoutedEventArgs e) => ToggleEverythingSearch();
    private void BtnSwitchForm_Click(object sender, RoutedEventArgs e) => SwitchPetForm();
    private void BtnToggleHud_Click(object sender, RoutedEventArgs e) => ToggleBottomHud();
    private void BtnHideHud_Click(object sender, RoutedEventArgs e) => ToggleBottomHud();
    private void BtnSettings_Click(object sender, RoutedEventArgs e) => OpenSettings();
    private void BottomHudInfo_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => ToggleStatusCard();
    private void HudQuickTimerPill_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => ToggleQuickTimer();

    private void MenuOpenSearch_Click(object sender, RoutedEventArgs e) => ToggleEverythingSearch();
    private void MenuOpenFormulas_Click(object sender, RoutedEventArgs e) => OpenFormulaCalculator();
    private void MenuOpenClipboard_Click(object sender, RoutedEventArgs e) => ToggleClipboardHistory();
    private void MenuOpenQuickTimer_Click(object sender, RoutedEventArgs e) => ToggleQuickTimer();
    private void MenuOpenStatus_Click(object sender, RoutedEventArgs e) => ToggleStatusCard();
    private void MenuPreviewClockOut_Click(object sender, RoutedEventArgs e) => ShowOffWorkReminderPopup(isPreview: true);
    private void MenuFormFull_Click(object sender, RoutedEventArgs e) => SwitchToPetForm(PetForm.FullBody);
    private void MenuFormPeek_Click(object sender, RoutedEventArgs e) => SwitchToPetForm(PetForm.DeskPeek);
    private void MenuFormYouen_Click(object sender, RoutedEventArgs e) => SwitchToPetForm(PetForm.Youen);
    private void MenuPoke_Click(object sender, RoutedEventArgs e) => PerformPoke(0);
    private void MenuIdleJojo_Click(object sender, RoutedEventArgs e) => StartIdleAnimation(IdleAnimationType.JojoOra);
    private void MenuIdleChainsaw_Click(object sender, RoutedEventArgs e) => StartIdleAnimation(IdleAnimationType.ChainsawTransform);
    private void MenuIdleGundam_Click(object sender, RoutedEventArgs e) => StartIdleAnimation(IdleAnimationType.GundamLaunch);
    private void MenuIdleRandom_Click(object sender, RoutedEventArgs e) => StartRandomIdleAnimation();
    private void MenuFaceHiss_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.AngryHiss);
    private void MenuFaceYouenShock_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.YouenShock);
    private void MenuFaceRohan_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.JojoRohan);
    private void MenuFaceDio_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.JojoDio);
    private void MenuFaceGundam_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.GundamNewtype);
    private void MenuFaceMakima_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.CsmMakima);
    private void MenuFacePower_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.CsmDenjiPower);
    private void MenuFaceHappy_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.HappySquish);
    private void MenuFaceNormal_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.Normal);

    private void MenuShowHud_Click(object sender, RoutedEventArgs e) => ToggleBottomHud();
    private void MenuShowSysStats_Click(object sender, RoutedEventArgs e) => ToggleSystemStats();
    private void MenuAutoStart_Click(object sender, RoutedEventArgs e) => ToggleAutoStart();

    private void MenuTopmost_Click(object sender, RoutedEventArgs e)
    {
        _config.AlwaysOnTop = MenuTopmost.IsChecked;
        Topmost = _config.AlwaysOnTop;
        _statusCard?.SetTopmost(_config.AlwaysOnTop);
        _searchWindow?.SetTopmost(_config.AlwaysOnTop);
        _clipboardWindow?.SetTopmost(_config.AlwaysOnTop);
        _quickTimerWindow?.SetTopmost(_config.AlwaysOnTop);
        _configService.Save(_config);
    }

    private void OpenAbout()
    {
        if (_aboutWindow != null && _aboutWindow.IsVisible)
        {
            _aboutWindow.Activate();
            return;
        }

        _aboutWindow = new AboutWindow(_activeForm);
        _aboutWindow.Closed += (_, _) => _aboutWindow = null;
        _aboutWindow.Show();
        _aboutWindow.Activate();
    }

    private void MenuOpenSettings_Click(object sender, RoutedEventArgs e) => OpenSettings();
    private void MenuAbout_Click(object sender, RoutedEventArgs e) => OpenAbout();
    private void MenuResetPos_Click(object sender, RoutedEventArgs e) => ResetToBottomRight();
    private void MenuExit_Click(object sender, RoutedEventArgs e) => Close();

    private static void AnimateOpacity(UIElement el, double target, int ms)
    {
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(ms)));
    }
}
