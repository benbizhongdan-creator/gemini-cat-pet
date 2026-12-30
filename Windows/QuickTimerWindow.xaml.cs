using System;
using System.Windows;
using System.Windows.Input;
using GeminiCatPet.Models;

namespace GeminiCatPet.Windows;

public partial class QuickTimerWindow : Window
{
    private readonly Action<int, string> _onStartTimer;
    private readonly Action _onPauseResumeTimer;
    private readonly Action _onCancelTimer;
    private readonly Action<bool, int> _onHealthSettingsChanged;
    private readonly Action _onTestHealthBubble;
    private bool _isInitializing = true;
    private bool _forceClosing = false;

    public QuickTimerWindow(
        PetConfig config,
        Action<int, string> onStartTimer,
        Action onPauseResumeTimer,
        Action onCancelTimer,
        Action<bool, int> onHealthSettingsChanged,
        Action onTestHealthBubble)
    {
        InitializeComponent();
        _onStartTimer = onStartTimer;
        _onPauseResumeTimer = onPauseResumeTimer;
        _onCancelTimer = onCancelTimer;
        _onHealthSettingsChanged = onHealthSettingsChanged;
        _onTestHealthBubble = onTestHealthBubble;

        ChkHealthReminder.IsChecked = config.EnableHealthReminder;
        TxtHealthMin.Text = Math.Clamp(config.HealthReminderMinutes, 10, 240).ToString();
        _isInitializing = false;

        Closing += (_, e) =>
        {
            if (!_forceClosing)
            {
                e.Cancel = true;
                Hide();
            }
        };
    }

    public void ForceClose()
    {
        _forceClosing = true;
        Close();
    }

    public void SetTopmost(bool topmost) => Topmost = topmost;

    public void SyncHealthUi(PetConfig config)
    {
        _isInitializing = true;
        ChkHealthReminder.IsChecked = config.EnableHealthReminder;
        TxtHealthMin.Text = Math.Clamp(config.HealthReminderMinutes, 10, 240).ToString();
        _isInitializing = false;
    }

    public void UpdateActiveTimerDisplay(bool isRunning, bool isPaused, TimeSpan remaining, string label)
    {
        if (!isRunning && !isPaused)
        {
            TxtTimerStatusLabel.Text = "当前无运行中的临时倒计时";
            TxtTimerClock.Text = "00:00";
            BtnPauseResume.Visibility = Visibility.Collapsed;
            BtnStopTimer.Visibility = Visibility.Collapsed;
            return;
        }

        string status = isPaused ? "（已暂停）" : "进行中";
        TxtTimerStatusLabel.Text = $"{label} · {status}";
        TxtTimerClock.Text = remaining.TotalHours >= 1
            ? $"{(int)remaining.TotalHours:D2}:{remaining.Minutes:D2}:{remaining.Seconds:D2}"
            : $"{remaining.Minutes:D2}:{remaining.Seconds:D2}";
        BtnPauseResume.Content = isPaused ? "▶ 继续" : "⏸ 暂停";
        BtnPauseResume.Visibility = Visibility.Visible;
        BtnStopTimer.Visibility = Visibility.Visible;
    }

    public void OpenNear(Window anchor)
    {
        var wa = SystemParameters.WorkArea;
        double targetLeft = anchor.Left - Width + 18;
        if (targetLeft < wa.Left + 12) targetLeft = anchor.Left + anchor.Width - 18;
        if (targetLeft + Width > wa.Right - 12 || targetLeft < wa.Left + 12)
            targetLeft = wa.Left + (wa.Width - Width) / 2.0;

        double targetTop = Math.Clamp(anchor.Top + (anchor.Height - Height) * 0.45, wa.Top + 14, Math.Max(wa.Top + 14, wa.Bottom - Height - 14));
        Left = targetLeft;
        Top = targetTop;
        Show();
        Activate();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void BtnPreset_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string tag) return;
        var parts = tag.Split('|');
        if (parts.Length >= 2 && int.TryParse(parts[0], out int min))
        {
            _onStartTimer(min, parts[1]);
        }
    }

    private void BtnStartCustom_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(TxtCustomMin.Text.Trim(), out int min) || min < 1 || min > 720)
        {
            System.Windows.MessageBox.Show("请输入 1 ～ 720 之间的整数分钟数！", "倒计时提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        string label = string.IsNullOrWhiteSpace(TxtCustomLabel.Text) ? $"{min} 分钟提醒" : TxtCustomLabel.Text.Trim();
        _onStartTimer(min, label);
    }

    private void BtnPauseResume_Click(object sender, RoutedEventArgs e) => _onPauseResumeTimer();
    private void BtnStopTimer_Click(object sender, RoutedEventArgs e) => _onCancelTimer();
    private void BtnClose_Click(object sender, RoutedEventArgs e) => Hide();
    private void BtnTestHealth_Click(object sender, RoutedEventArgs e) => _onTestHealthBubble();

    private void HealthSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        CommitHealthSettings();
    }

    private void TxtHealthMin_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        CommitHealthSettings();
    }

    private void CommitHealthSettings()
    {
        int mins = int.TryParse(TxtHealthMin.Text.Trim(), out int m) ? Math.Clamp(m, 10, 240) : 45;
        TxtHealthMin.Text = mins.ToString();
        _onHealthSettingsChanged(ChkHealthReminder.IsChecked == true, mins);
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
    }
}
