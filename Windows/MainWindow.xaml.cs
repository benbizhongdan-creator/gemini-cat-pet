using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
    private PetConfig _config;

    private readonly Dictionary<PetForm, Dictionary<PetExpression, BitmapImage>> _spritesByForm = new();
    private PetForm _activeForm = PetForm.Gemini;
    private PetExpression _activeExpression = PetExpression.Normal;
    private bool _isBlinking = false;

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

    // Drag vs Click tracking
    private bool _isMouseDown = false;
    private bool _isDragging = false;
    private System.Windows.Point _mouseDownScreen;
    private System.Windows.Point _windowStartPos;
    private double _lastScreenX;

    // Comic VFX particle system
    private sealed class FxParticle
    {
        public UIElement Element { get; init; } = null!;
        public double X, Y, Vx, Vy, Age, Life, WobblePhase;
    }
    private readonly List<FxParticle> _fxParticles = new();

    // Child windows & System Tray
    private StatusCardWindow? _statusCard;
    private SettingsWindow? _settingsWindow;
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ToolStripMenuItem? _trayHudItem;
    private Forms.ToolStripMenuItem? _trayAutoStartItem;

    public MainWindow()
    {
        InitializeComponent();
        _config = _configService.Load();
        _activeForm = ParseForm(_config.CurrentForm);

        LoadSprites();
        ApplyVisualConfig();
        RestoreOrDefaultPosition();
        SetupSystemTray();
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

        // Live bottom HUD timers (1s countdown + 5min background token sync)
        _hudClockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _hudClockTimer.Tick += (_, _) => UpdateBottomHudCountdown();
        _hudClockTimer.Start();

        _hudTokenRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        _hudTokenRefreshTimer.Tick += async (_, _) => await RefreshHudTokenAsync();
        _hudTokenRefreshTimer.Start();

        CompositionTarget.Rendering += OnRenderFrame;
        Loaded += async (_, _) =>
        {
            UpdateBottomHudCountdown();
            UpdateFormActionLabels();
            TriggerJellyBounce(intensity: 0.9, clickBias: 0.2, withHop: true);

            var cd = WorkCountdownService.Compute(_config);
            string formGreeting = _activeForm == PetForm.DeepSeek
                ? (cd.IsOffWork
                    ? "蓝发鲸鱼女仆上线啦！已到下班时间快开溜～ 🐋"
                    : $"蓝发鲸鱼女仆报到！{cd.ShortSummaryForAi}，多戳我会哈气哦 🐋")
                : (cd.IsOffWork
                    ? "喵呜～已经到下班时间啦！双击我或点下方信息栏查看详情喵！"
                    : $"喵呜～Gemini 猫猫上线啦！{cd.ShortSummaryForAi}，别连续猛戳会哈气喵 ✦");

            ShowQuote(new PetQuote
            {
                Category = _activeForm == PetForm.DeepSeek ? "DeepSeek 女仆" : "Gemini 猫猫",
                Expression = PetExpression.HappySquish,
                Effect = ComicEffectType.Sparkles,
                Text = formGreeting
            }, durationSec: 5.5);

            await RefreshHudTokenAsync();
        };
        Closed += (_, _) => CleanupOnExit();
    }

    private static PetForm ParseForm(string? name) =>
        string.Equals(name, "deepseek", StringComparison.OrdinalIgnoreCase)
            ? PetForm.DeepSeek
            : PetForm.Gemini;

    private void LoadSprites()
    {
        string spritesRoot = Path.Combine(AppContext.BaseDirectory, "assets", "sprites");
        var map = new (PetExpression expr, string file)[]
        {
            (PetExpression.Normal, "normal.png"),
            (PetExpression.Blink, "blink.png"),
            (PetExpression.HappySquish, "happy_squish.png"),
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

        LoadFormFolder(PetForm.Gemini, "gemini");
        LoadFormFolder(PetForm.DeepSeek, "deepseek");
        RefreshSpriteVisual();
    }

    private void ApplyVisualConfig()
    {
        _activeForm = ParseForm(_config.CurrentForm);
        Topmost = _config.AlwaysOnTop;
        MenuTopmost.IsChecked = _config.AlwaysOnTop;
        MenuShowHud.IsChecked = _config.ShowBottomHud;
        if (_trayHudItem != null) _trayHudItem.Checked = _config.ShowBottomHud;

        BottomHudBar.Visibility = _config.ShowBottomHud ? Visibility.Visible : Visibility.Collapsed;

        double s = Math.Clamp(_config.PetScale, 0.55, 1.8);
        PetImage.Width = 216 * s;
        PetImage.Height = 216 * s;
        GroundShadow.Width = 136 * s;
        GroundShadow.Height = Math.Max(14, 20 * s);
        PetStage.Width = Math.Max(264, 216 * s + 64);
        PetStage.Height = Math.Max(242, 216 * s + 28);
        FxCanvas.Width = PetStage.Width;
        FxCanvas.Height = PetStage.Height;

        double hudH = _config.ShowBottomHud ? 44 : 8;
        Width = Math.Max(380, PetStage.Width + 60);
        Height = 144 + PetStage.Height + hudH;

        UpdateFormActionLabels();
        RefreshSpriteVisual();
        UpdateBottomHudCountdown();
        _statusCard?.SetTopmost(_config.AlwaysOnTop);
    }

    private void UpdateFormActionLabels()
    {
        bool isDs = _activeForm == PetForm.DeepSeek;
        MenuSwitchForm.Header = isDs
            ? "🔄 切换为 🐱 Gemini 紫发猫娘形态"
            : "🔄 切换为 🐋 DeepSeek 蓝发鲸鱼女仆形态";

        // Update the glyph inside BtnSwitchForm template if materialized
        BtnSwitchForm.ApplyTemplate();
        if (BtnSwitchForm.Template.FindName("TxtFormGlyph", BtnSwitchForm) is TextBlock tb)
        {
            tb.Text = isDs ? "🐱" : "🐋";
        }
        BtnSwitchForm.ToolTip = isDs
            ? "点击切换回 Gemini 紫发猫娘形态"
            : "点击切换为 DeepSeek 蓝发鲸鱼女仆形态（非像素高清）";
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
            Text = "Gemini 猫娘桌宠 · 双击查 Token & 下班倒计时",
            Visible = true
        };

        string icoPath = Path.Combine(AppContext.BaseDirectory, "assets", "sprites", "app.ico");
        _trayIcon.Icon = File.Exists(icoPath)
            ? new System.Drawing.Icon(icoPath)
            : System.Drawing.SystemIcons.Application;

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("✦ 查看 Token 余量与下班倒计时", null, (_, _) => Dispatcher.Invoke(ToggleStatusCard));
        menu.Items.Add("🔄 切换形态（Gemini ⇄ DeepSeek）", null, (_, _) => Dispatcher.Invoke(SwitchPetForm));
        menu.Items.Add("🐾 戳一下（随机台词 + 变脸）", null, (_, _) => Dispatcher.Invoke(() => PerformPoke(0)));
        menu.Items.Add(new Forms.ToolStripSeparator());

        _trayHudItem = new Forms.ToolStripMenuItem("📊 显示底部下班与 Token 栏")
        {
            Checked = _config.ShowBottomHud,
            CheckOnClick = false
        };
        _trayHudItem.Click += (_, _) => Dispatcher.Invoke(ToggleBottomHud);
        menu.Items.Add(_trayHudItem);

        _trayAutoStartItem = new Forms.ToolStripMenuItem("🚀 开机自启")
        {
            Checked = AutoStartService.IsEnabled(),
            CheckOnClick = false
        };
        _trayAutoStartItem.Click += (_, _) => Dispatcher.Invoke(ToggleAutoStart);
        menu.Items.Add(_trayAutoStartItem);

        menu.Items.Add("⚙ 打开设置", null, (_, _) => Dispatcher.Invoke(OpenSettings));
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
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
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

    private void ApplyTokenResultToHud(TokenQuotaResult res)
    {
        if (!res.Success)
        {
            TxtHudToken.Text = "查询异常";
            TxtHudToken.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133));
            return;
        }

        TxtHudToken.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(253, 230, 138));
        TxtHudToken.Text = FormatCompactTokenText(res.PrimaryValueText);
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

    // ==================== Form Switching (Gemini <-> DeepSeek) ====================

    private void SwitchPetForm()
    {
        _activeForm = _activeForm == PetForm.Gemini ? PetForm.DeepSeek : PetForm.Gemini;
        _config.CurrentForm = _activeForm == PetForm.DeepSeek ? "deepseek" : "gemini";
        _configService.Save(_config);

        _isAngryHissing = false;
        _recentPokes.Clear();
        UpdateFormActionLabels();

        // Magical transformation squish + hop + sparkles!
        TriggerJellyBounce(intensity: 1.25, clickBias: 0.45, withHop: true);
        ShowQuote(new PetQuote
        {
            Category = _activeForm == PetForm.DeepSeek ? "形态切换 · DeepSeek" : "形态切换 · Gemini",
            Expression = PetExpression.HappySquish,
            Effect = ComicEffectType.Sparkles,
            Text = _activeForm == PetForm.DeepSeek
                ? "叮咚～切换为蓝发鲸鱼女仆形态！非像素高清摸鱼中～ 🐋"
                : "喵呜～切换回紫发 Gemini 猫娘形态！继续陪你等下班喵 🐱"
        }, durationSec: 3.8);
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

        // 4. Angry hissing tremor vibration!
        double shakeX = 0;
        double angryBreathBoost = 0;
        if (_angryShakeRemaining > 0)
        {
            _angryShakeRemaining = Math.Max(0, _angryShakeRemaining - dt);
            double amp = 5.5 * Math.Min(1.0, _angryShakeRemaining * 2.2);
            shakeX = Math.Sin(now * 62.0) * amp;
        }
        if (_isAngryHissing)
        {
            // Fast angry huffing breath while hissing!
            angryBreathBoost = Math.Sin(now * 14.0) * 0.025;
        }

        // 5. Idle breathing
        double breath = _config.EnableIdleBreathing && !_isAngryHissing ? Math.Sin(now * 2.5) * 0.016 : angryBreathBoost;

        double scaleY = Math.Clamp(1.0 + _qY + breath, 0.62, 1.38);
        double scaleX = 1.0 / Math.Sqrt(scaleY);

        PetScaleTransform.ScaleX = scaleX;
        PetScaleTransform.ScaleY = scaleY;
        PetSkewTransform.AngleX = Math.Clamp(_skew, -18, 18);
        PetRotateTransform.Angle = Math.Clamp(_skew * 0.35, -8, 8);
        PetTranslateTransform.X = shakeX;
        PetTranslateTransform.Y = Math.Clamp(_hopY, -34, 14);

        double shadowScale = Math.Clamp(scaleX * (1.0 + _hopY / 90.0), 0.72, 1.3);
        GroundShadow.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
        GroundShadow.RenderTransform = new ScaleTransform(shadowScale, 1.0);

        UpdateFxParticles(dt, now);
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
        if (!_config.EnableAutoBlink || _activeExpression != PetExpression.Normal || _isDragging || _isAngryHissing)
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
            if (!_spritesByForm.TryGetValue(PetForm.Gemini, out dict) || dict.Count == 0)
                return;
        }

        PetExpression key = (_activeExpression == PetExpression.Normal && _isBlinking)
            ? PetExpression.Blink
            : _activeExpression;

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
        _mouseDownScreen = PointToScreen(e.GetPosition(this));
        _lastScreenX = _mouseDownScreen.X;
        _windowStartPos = new System.Windows.Point(Left, Top);
        PetImage.CaptureMouse();

        _qY = -0.10;
        _vY = -0.6;
        e.Handled = true;
    }

    private void PetImage_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isMouseDown) return;

        System.Windows.Point curScreen = PointToScreen(e.GetPosition(this));
        double dx = curScreen.X - _mouseDownScreen.X;
        double dy = curScreen.Y - _mouseDownScreen.Y;

        if (!_isDragging && (Math.Abs(dx) > 5 || Math.Abs(dy) > 5))
        {
            _isDragging = true;
        }

        if (_isDragging)
        {
            Left = _windowStartPos.X + dx;
            Top = _windowStartPos.Y + dy;

            double stepDx = curScreen.X - _lastScreenX;
            _lastScreenX = curScreen.X;
            _dragSwayTarget = Math.Clamp(-stepDx * 0.65, -13, 13);

            _statusCard?.FollowAnchor(this);
        }
    }

    private void PetImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isMouseDown) return;
        _isMouseDown = false;
        PetImage.ReleaseMouseCapture();

        if (_isDragging)
        {
            _isDragging = false;
            _dragSwayTarget = 0;
            TriggerJellyBounce(intensity: 0.72, clickBias: 0, withHop: false);
            SavePosition();
            _statusCard?.FollowAnchor(this);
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
        var quote = _quoteService.GetNextQuote(_config, countdown, usedTokens =>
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
        PetExpression.AngryHiss => $"😾 {quote.Category}",
        PetExpression.JojoRohan => "JOJO · 岸边露伴",
        PetExpression.JojoDio => "JOJO · DIO",
        PetExpression.GundamNewtype => "高达 · 新人类",
        PetExpression.CsmMakima => "电锯人 · 玛奇玛",
        PetExpression.CsmDenjiPower => "电锯人 · 帕瓦/电次",
        _ => quote.Category
    };

    private static SolidColorBrush GetTagBrush(string category, PetExpression expr)
    {
        if (expr == PetExpression.AngryHiss || category.Contains("警告"))
            return new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38));

        return category switch
        {
            "JOJO" => new SolidColorBrush(System.Windows.Media.Color.FromRgb(109, 40, 217)),
            "高达" => new SolidColorBrush(System.Windows.Media.Color.FromRgb(185, 28, 28)),
            "电锯人" => new SolidColorBrush(System.Windows.Media.Color.FromRgb(190, 24, 93)),
            _ when category.Contains("DeepSeek") => new SolidColorBrush(System.Windows.Media.Color.FromRgb(29, 78, 216)),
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
            string[] syms = _activeForm == PetForm.DeepSeek
                ? new[] { "✦", "🫧", "✧", "💙" }
                : new[] { "✦", "♥", "✧", "🐾" };
            System.Windows.Media.Color[] cols = _activeForm == PetForm.DeepSeek
                ? new[]
                {
                    System.Windows.Media.Color.FromRgb(96, 165, 250),
                    System.Windows.Media.Color.FromRgb(125, 211, 252),
                    System.Windows.Media.Color.FromRgb(196, 181, 253),
                    System.Windows.Media.Color.FromRgb(224, 242, 254),
                }
                : new[]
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

    // ==================== Child Windows: Status Card & Settings ====================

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

        _settingsWindow = new SettingsWindow(_config, _tokenQuotaService, async updated =>
        {
            _config = updated;
            _configService.Save(_config);
            _quoteService.ClearAiCache();
            ApplyVisualConfig();
            SyncAutoStartIndicators();
            _statusCard?.FollowAnchor(this);
            if (_statusCard != null && _statusCard.IsVisible)
            {
                _statusCard.RefreshAllAsync();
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
    private void BtnSwitchForm_Click(object sender, RoutedEventArgs e) => SwitchPetForm();
    private void BtnToggleHud_Click(object sender, RoutedEventArgs e) => ToggleBottomHud();
    private void BtnHideHud_Click(object sender, RoutedEventArgs e) => ToggleBottomHud();
    private void BtnSettings_Click(object sender, RoutedEventArgs e) => OpenSettings();
    private void BottomHudInfo_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => ToggleStatusCard();

    private void MenuOpenStatus_Click(object sender, RoutedEventArgs e) => ToggleStatusCard();
    private void MenuSwitchForm_Click(object sender, RoutedEventArgs e) => SwitchPetForm();
    private void MenuPoke_Click(object sender, RoutedEventArgs e) => PerformPoke(0);
    private void MenuFaceHiss_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.AngryHiss);
    private void MenuFaceRohan_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.JojoRohan);
    private void MenuFaceDio_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.JojoDio);
    private void MenuFaceGundam_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.GundamNewtype);
    private void MenuFaceMakima_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.CsmMakima);
    private void MenuFacePower_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.CsmDenjiPower);
    private void MenuFaceHappy_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.HappySquish);
    private void MenuFaceNormal_Click(object sender, RoutedEventArgs e) => TriggerSpecificExpression(PetExpression.Normal);

    private void MenuShowHud_Click(object sender, RoutedEventArgs e) => ToggleBottomHud();
    private void MenuAutoStart_Click(object sender, RoutedEventArgs e) => ToggleAutoStart();

    private void MenuTopmost_Click(object sender, RoutedEventArgs e)
    {
        _config.AlwaysOnTop = MenuTopmost.IsChecked;
        Topmost = _config.AlwaysOnTop;
        _statusCard?.SetTopmost(_config.AlwaysOnTop);
        _configService.Save(_config);
    }

    private void MenuOpenSettings_Click(object sender, RoutedEventArgs e) => OpenSettings();
    private void MenuResetPos_Click(object sender, RoutedEventArgs e) => ResetToBottomRight();
    private void MenuExit_Click(object sender, RoutedEventArgs e) => Close();

    private static void AnimateOpacity(UIElement el, double target, int ms)
    {
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(ms)));
    }
}
