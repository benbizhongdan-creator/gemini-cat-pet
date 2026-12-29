using System;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeminiCatPet.Models;

namespace GeminiCatPet.Windows;

public partial class ClockOutReminderWindow : Window
{
    private readonly Action<int>? _onSnoozeMinutes;
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _bounceTimer;

    public ClockOutReminderWindow(
        PetForm activeForm,
        string reminderTimeText,
        bool isPreview = false,
        Action<int>? onSnoozeMinutes = null)
    {
        InitializeComponent();
        _onSnoozeMinutes = onSnoozeMinutes;

        // Size dynamically to ~HALF THE SCREEN (72% width × 68% height = ~49% area!)
        var wa = SystemParameters.WorkArea;
        Width = Math.Clamp(Math.Round(wa.Width * 0.72), 780, wa.Width - 36);
        Height = Math.Clamp(Math.Round(wa.Height * 0.68), 480, wa.Height - 36);
        Left = wa.Left + (wa.Width - Width) / 2.0;
        Top = wa.Top + (wa.Height - Height) / 2.0;

        ApplyCharacterTheme(activeForm, reminderTimeText, isPreview);
        UpdateLiveClock();

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => UpdateLiveClock();
        _clockTimer.Start();

        _bounceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
        _bounceTimer.Tick += (_, _) => PlayHeroBounce();
        _bounceTimer.Start();

        Loaded += (_, _) =>
        {
            PlayEntranceAnimation();
            PlayHeroBounce();
            try { SystemSounds.Exclamation.Play(); } catch { /* ignore */ }
        };

        Closed += (_, _) =>
        {
            _clockTimer.Stop();
            _bounceTimer.Stop();
        };
    }

    private void ApplyCharacterTheme(PetForm form, string reminderTimeText, bool isPreview)
    {
        string prefix = isPreview ? "🧪 预览效果 · " : "";
        TxtAlarmBadge.Text = $"{prefix}⏰ {reminderTimeText} 准点下班打卡提醒 · 防止漏打卡！";

        string spriteFile = form == PetForm.Youen
            ? Path.Combine(AppContext.BaseDirectory, "assets", "sprites", "youen", "happy_squish.png")
            : Path.Combine(AppContext.BaseDirectory, "assets", "sprites", "gemini", "happy_squish.png");

        if (File.Exists(spriteFile))
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(spriteFile, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            ImgHeroPet.Source = bmp;
        }

        if (form == PetForm.Youen)
        {
            TxtBigHeadline.Text = "柚恩蜜！别忘钉钉打卡！！";
            TxtCharacterSpeech.Text =
                $"「柚恩蜜！{reminderTimeText} 下班时间到啦！快去钉钉打下班卡，别光顾着摸鱼忘了打卡白忙活一天，打完卡就跟着柚恩光速开溜 (*¯︶¯*)」";
            CardBorderBrush.GradientStops[0].Color = System.Windows.Media.Color.FromRgb(251, 146, 60);
            CardBorderBrush.GradientStops[1].Color = System.Windows.Media.Color.FromRgb(56, 189, 248);
            CardBorderBrush.GradientStops[2].Color = System.Windows.Media.Color.FromRgb(244, 114, 182);
        }
        else
        {
            TxtBigHeadline.Text = "别忘钉钉下班打卡！！";
            TxtCharacterSpeech.Text =
                $"「喵呜！{reminderTimeText} 下班时间到啦！快打开钉钉打下班卡再关电脑，今晚绝不加班，打完立刻回家躺平喵 ✦」";
        }
    }

    private void UpdateLiveClock()
    {
        DateTime now = DateTime.Now;
        TxtLiveClock.Text = now.ToString("HH:mm:ss");
        TxtDateLabel.Text = $"{now:yyyy年MM月dd日}  ·  该打下班卡啦！";
    }

    private void PlayEntranceAnimation()
    {
        var dur = TimeSpan.FromMilliseconds(260);
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };
        CardPopScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.86, 1.0, dur) { EasingFunction = ease });
        CardPopScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1.0, dur) { EasingFunction = ease });
    }

    private void PlayHeroBounce()
    {
        var up = new DoubleAnimation(0, -18, TimeSpan.FromMilliseconds(240))
        {
            AutoReverse = true,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        HeroBounceY.BeginAnimation(TranslateTransform.YProperty, up);

        var squishY = new DoubleAnimation(1.0, 1.08, TimeSpan.FromMilliseconds(220)) { AutoReverse = true };
        var squishX = new DoubleAnimation(1.0, 0.94, TimeSpan.FromMilliseconds(220)) { AutoReverse = true };
        HeroBounceScale.BeginAnimation(ScaleTransform.ScaleYProperty, squishY);
        HeroBounceScale.BeginAnimation(ScaleTransform.ScaleXProperty, squishX);
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void BtnDone_Click(object sender, RoutedEventArgs e) => Close();

    private void BtnSnooze_Click(object sender, RoutedEventArgs e)
    {
        _onSnoozeMinutes?.Invoke(5);
        Close();
    }

    private async void BtnOpenDingTalk_Click(object sender, RoutedEventArgs e)
    {
        TxtLaunchFeedback.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(196, 181, 253));
        TxtLaunchFeedback.Text = "正在尝试拉起电脑版钉钉（请在钉钉内由本人手动打卡）...";

        var (ok, msg) = await Task.Run(() => TryLaunchDingTalkClient());
        TxtLaunchFeedback.Foreground = ok
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 231, 183))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(253, 186, 116));
        TxtLaunchFeedback.Text = msg;
    }

    private static (bool ok, string msg) TryLaunchDingTalkClient()
    {
        string[] candidates =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "DingDing", "DingtalkLauncher.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DingDing", "DingtalkLauncher.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DingDing", "DingtalkLauncher.exe"),
            @"D:\Program Files (x86)\DingDing\DingtalkLauncher.exe",
            @"D:\DingDing\DingtalkLauncher.exe"
        };

        foreach (string exe in candidates)
        {
            if (File.Exists(exe))
            {
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = exe, UseShellExecute = true });
                    return (true, "📱 已拉起电脑版钉钉！请亲自完成打卡哦～");
                }
                catch
                {
                    // Fall through to protocol launch
                }
            }
        }

        // Fallback: Windows registered dingtalk:// URL protocol (works wherever PC DingTalk is installed!)
        try
        {
            Process.Start(new ProcessStartInfo { FileName = "dingtalk://", UseShellExecute = true });
            return (true, "📱 已通过钉钉协议唤起客户端！如果平时用手机打卡，快拿起手机点一下～");
        }
        catch
        {
            return (false, "未检测到电脑版钉钉客户端——快拿起手机打开钉钉完成下班打卡吧！");
        }
    }
}
