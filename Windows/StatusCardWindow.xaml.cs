using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GeminiCatPet.Models;
using GeminiCatPet.Services;

namespace GeminiCatPet.Windows;

public partial class StatusCardWindow : Window
{
    private readonly Func<PetConfig> _getConfig;
    private readonly TokenQuotaService _tokenService;
    private readonly Action _openSettings;
    private readonly Action _pokePet;
    private readonly Action<TokenQuotaResult>? _onTokenUpdated;
    private readonly DispatcherTimer _tickTimer;
    private bool _allowClose = false;
    private double _lastWorkRatio = 0;
    private double? _lastTokenRatio = null;

    public StatusCardWindow(
        Func<PetConfig> getConfig,
        TokenQuotaService tokenService,
        Action openSettings,
        Action pokePet,
        Action<TokenQuotaResult>? onTokenUpdated = null)
    {
        InitializeComponent();
        _getConfig = getConfig;
        _tokenService = tokenService;
        _openSettings = openSettings;
        _pokePet = pokePet;
        _onTokenUpdated = onTokenUpdated;

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tickTimer.Tick += (_, _) => UpdateCountdownUi();

        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                UpdateCountdownUi();
                _tickTimer.Start();
            }
            else
            {
                _tickTimer.Stop();
            }
        };

        SizeChanged += (_, _) => UpdateProgressBars();
        Closing += (_, e) =>
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                Hide();
            }
        };
    }

    public void ForceClose()
    {
        _allowClose = true;
        _tickTimer.Stop();
        Close();
    }

    public void SetTopmost(bool topmost) => Topmost = topmost;

    public void FollowAnchor(Window anchor)
    {
        var wa = SystemParameters.WorkArea;
        double cardW = Width > 0 ? Width : 334;
        double cardH = ActualHeight > 0 ? ActualHeight : 360;

        // Prefer placing cleanly to the left of the pet; flip to right if near left screen edge
        double targetLeft = anchor.Left - cardW + 26;
        if (targetLeft < wa.Left + 8)
        {
            targetLeft = anchor.Left + anchor.Width - 26;
        }
        double targetTop = anchor.Top + anchor.Height - cardH - 12;

        Left = Math.Clamp(targetLeft, wa.Left + 8, Math.Max(wa.Left + 8, wa.Right - cardW - 8));
        Top = Math.Clamp(targetTop, wa.Top + 8, Math.Max(wa.Top + 8, wa.Bottom - cardH - 8));
    }

    public async void RefreshAllAsync()
    {
        UpdateCountdownUi();
        await RefreshTokenAsync();
    }

    private void UpdateCountdownUi()
    {
        var info = WorkCountdownService.Compute(_getConfig());
        TxtOffWorkTitle.Text = info.HeadlineText;
        TxtCountdownClock.Text = info.CountdownClock;
        TxtCountdownClock.Foreground = info.IsOffWork
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 231, 183))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 255, 255));
        TxtProgressPct.Text = $"{info.ProgressRatio * 100:F0}%";
        TxtWorkMood.Text = info.SubStatusText;

        _lastWorkRatio = Math.Clamp(info.ProgressRatio, 0, 1);
        UpdateProgressBars();
    }

    private async System.Threading.Tasks.Task RefreshTokenAsync()
    {
        BtnRefresh.IsEnabled = false;
        BtnRefresh.Content = "⏳ 查询中...";
        try
        {
            var res = await _tokenService.QueryAsync(_getConfig());
            _onTokenUpdated?.Invoke(res);
            TxtProviderName.Text = res.ProviderDisplayName;
            TxtTokenPrimary.Text = res.PrimaryValueText;
            TxtTokenPrimary.Foreground = res.Success
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(248, 250, 252))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133));
            TxtTokenDetail.Text = res.SecondaryDetailText;
            TxtTokenUpdatedAt.Text = $"更新时间：{res.UpdatedAt:HH:mm:ss}";

            _lastTokenRatio = res.RemainingRatio;
            TokenBarTrack.Visibility = res.RemainingRatio.HasValue ? Visibility.Visible : Visibility.Collapsed;
            UpdateProgressBars();
        }
        finally
        {
            BtnRefresh.IsEnabled = true;
            BtnRefresh.Content = "🔄 刷新余量";
        }
    }

    private void UpdateProgressBars()
    {
        double workTrackW = BarWorkProgress.Parent is FrameworkElement p1 && p1.ActualWidth > 0 ? p1.ActualWidth : 254;
        BarWorkProgress.Width = workTrackW * Math.Clamp(_lastWorkRatio, 0, 1);

        if (_lastTokenRatio.HasValue)
        {
            double tokTrackW = BarTokenRemain.Parent is FrameworkElement p2 && p2.ActualWidth > 0 ? p2.ActualWidth : 254;
            BarTokenRemain.Width = tokTrackW * Math.Clamp(_lastTokenRatio.Value, 0, 1);
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Hide();
    private async void BtnRefresh_Click(object sender, RoutedEventArgs e) => await RefreshTokenAsync();
    private void BtnConfig_Click(object sender, RoutedEventArgs e) => _openSettings();
    private void BtnPoke_Click(object sender, RoutedEventArgs e) => _pokePet();
}
