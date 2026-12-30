using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GeminiCatPet.Models;
using GeminiCatPet.Services;

namespace GeminiCatPet.Windows;

public partial class SettingsWindow : Window
{
    private readonly PetConfig _source;
    private readonly TokenQuotaService _tokenService;
    private readonly QuoteService _quoteService;
    private readonly Action<PetConfig> _onSaved;
    private bool _isInitializing = true;

    public SettingsWindow(PetConfig current, TokenQuotaService tokenService, QuoteService quoteService, Action<PetConfig> onSaved)
    {
        InitializeComponent();
        _source = current;
        _tokenService = tokenService;
        _quoteService = quoteService;
        _onSaved = onSaved;

        LoadIntoUi(current);
        TxtSettingsVersion.Text = AppVersionInfo.CurrentVersion;
        _isInitializing = false;
        UpdateProviderVisibility();
    }

    private void LoadIntoUi(PetConfig c)
    {
        // Tab 1
        TxtOffWorkTime.Text = c.OffWorkTime;
        TxtWorkStartTime.Text = c.WorkStartTime;
        ChkWeekendRelax.IsChecked = c.WeekendRelaxMode;
        ChkEnableOffWorkReminder.IsChecked = c.EnableOffWorkReminder;
        TxtOffWorkReminderTime.Text = string.IsNullOrWhiteSpace(c.OffWorkReminderTime) ? c.OffWorkTime : c.OffWorkReminderTime;
        ChkSkipReminderWeekend.IsChecked = c.SkipReminderOnWeekend;
        SelectFormTag(c.CurrentForm);
        TxtRageThreshold.Text = Math.Clamp(c.RagePokeThreshold, 3, 20).ToString();
        SliderScale.Value = Math.Clamp(c.PetScale, 0.6, 1.6);
        TxtScaleValue.Text = $"{Math.Round(SliderScale.Value * 100)}%";
        ChkShowBottomHud.IsChecked = c.ShowBottomHud;
        ChkShowSystemStats.IsChecked = c.ShowSystemStats;
        bool autoOn = AutoStartService.IsEnabled();
        ChkAutoStart.IsChecked = autoOn;
        string regPath = AutoStartService.GetRegisteredPath();
        TxtAutoStartPath.Text = autoOn
            ? $"当前自启指向：{System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(regPath) ?? "")}\\{System.IO.Path.GetFileName(regPath)}"
            : "当前未开启开机自启";
        ChkEverythingHotkey.IsChecked = c.EnableEverythingHotkey;
        ChkClipboardHotkey.IsChecked = c.EnableClipboardHotkey;
        ChkTopmost.IsChecked = c.AlwaysOnTop;
        ChkBreathing.IsChecked = c.EnableIdleBreathing;
        ChkAutoBlink.IsChecked = c.EnableAutoBlink;
        ChkEnableHealthReminder.IsChecked = c.EnableHealthReminder;
        TxtHealthIntervalMin.Text = Math.Clamp(c.HealthReminderMinutes, 10, 240).ToString();
        ChkEnableIdleAnims.IsChecked = c.EnableIdleAnimations;
        TxtIdleInterval.Text = Math.Clamp(c.IdleAnimationIntervalSec, 15, 600).ToString();
        ChkIdleInPeekForm.IsChecked = c.AllowIdleAnimInPeekForm;
        ChkPackYouen.IsChecked = c.EnableYouenPack;
        ChkPackJojo.IsChecked = c.EnableJojoPack;
        ChkPackGundam.IsChecked = c.EnableGundamPack;
        ChkPackCsm.IsChecked = c.EnableChainsawManPack;
        ChkPackCat.IsChecked = c.EnableCatDailyPack;

        // Tab 2
        SelectProviderTag(c.TokenProvider);
        TxtTokenBaseUrl.Text = c.TokenApiBaseUrl;
        TxtTokenApiKey.Text = c.TokenApiKey;
        TxtTokenUserId.Text = c.TokenUserId;
        TxtCustomJsonPath.Text = c.CustomJsonPath;
        TxtCustomUnit.Text = c.CustomUnitLabel;
        TxtCustomName.Text = c.CustomDisplayName;
        TxtLocalTotal.Text = c.LocalTotalTokens.ToString();
        TxtLocalRemain.Text = c.LocalRemainingTokens.ToString();

        // Tab 3
        ChkEnableAiQuotes.IsChecked = c.EnableAiQuotes;
        TxtAiUrl.Text = c.AiApiUrl;
        TxtAiKey.Text = c.AiApiKey;
        TxtAiModel.Text = c.AiModel;
        TxtAiMaxTokens.Text = c.AiMaxTokens.ToString();
        TxtAiUsageStat.Text = $"累计 AI 动态台词已消耗：{c.SessionAiTokensUsed:N0} Tokens";
    }

    private void SelectFormTag(string tag)
    {
        string target = (tag ?? "full").Trim().ToLowerInvariant() switch
        {
            "peek" => "peek",
            "youen" => "youen",
            _ => "full"
        };
        foreach (ComboBoxItem item in CmbPetForm.Items)
        {
            if (string.Equals(item.Tag?.ToString(), target, StringComparison.OrdinalIgnoreCase))
            {
                CmbPetForm.SelectedItem = item;
                return;
            }
        }
        CmbPetForm.SelectedIndex = 0;
    }

    private string SelectedFormTag =>
        (CmbPetForm.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "full";

    private void SelectProviderTag(string tag)
    {
        string target = (tag ?? "demo").Trim().ToLowerInvariant();
        foreach (ComboBoxItem item in CmbProvider.Items)
        {
            if (string.Equals(item.Tag?.ToString(), target, StringComparison.OrdinalIgnoreCase))
            {
                CmbProvider.SelectedItem = item;
                return;
            }
        }
        CmbProvider.SelectedIndex = 0;
    }

    private string SelectedProviderTag =>
        (CmbProvider.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "demo";

    private void CmbProvider_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        UpdateProviderVisibility();

        // Populate helpful default URL when switching provider
        TxtTokenBaseUrl.Text = SelectedProviderTag switch
        {
            "deepseek" => "https://api.deepseek.com",
            "openrouter" => "https://openrouter.ai/api/v1",
            "newapi" => "https://你的中转站域名",
            "siliconflow" => "https://api.siliconflow.cn",
            "custom" => string.IsNullOrWhiteSpace(TxtTokenBaseUrl.Text) ? "https://api.example.com/balance" : TxtTokenBaseUrl.Text,
            _ => TxtTokenBaseUrl.Text
        };
    }

    private void UpdateProviderVisibility()
    {
        if (PanelOnlineApi == null) return;
        string p = SelectedProviderTag;
        PanelAntigravityInfo.Visibility = p == "antigravity" ? Visibility.Visible : Visibility.Collapsed;
        PanelLocalDemo.Visibility = p == "demo" ? Visibility.Visible : Visibility.Collapsed;
        PanelOnlineApi.Visibility = (p == "demo" || p == "antigravity") ? Visibility.Collapsed : Visibility.Visible;
        PanelNewApiExtra.Visibility = p == "newapi" ? Visibility.Visible : Visibility.Collapsed;
        PanelCustomExtra.Visibility = p == "custom" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SliderScale_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtScaleValue != null)
        {
            TxtScaleValue.Text = $"{Math.Round(e.NewValue * 100)}%";
        }
    }

    private PetConfig BuildConfigFromUi()
    {
        long total = long.TryParse(TxtLocalTotal.Text.Trim(), out long t) && t > 0 ? t : 1_000_000;
        long remain = long.TryParse(TxtLocalRemain.Text.Trim(), out long r) && r >= 0 ? r : 786_420;
        int maxTok = int.TryParse(TxtAiMaxTokens.Text.Trim(), out int mt) ? Math.Clamp(mt, 32, 256) : 96;
        int rageTh = int.TryParse(TxtRageThreshold.Text.Trim(), out int rt) ? Math.Clamp(rt, 3, 20) : 6;
        int idleSec = int.TryParse(TxtIdleInterval.Text.Trim(), out int isec) ? Math.Clamp(isec, 15, 600) : 50;
        int healthMin = int.TryParse(TxtHealthIntervalMin.Text.Trim(), out int hm) ? Math.Clamp(hm, 10, 240) : 45;

        return new PetConfig
        {
            WindowLeft = _source.WindowLeft,
            WindowTop = _source.WindowTop,
            SearchWindowWidth = _source.SearchWindowWidth,
            SearchWindowHeight = _source.SearchWindowHeight,
            SessionAiTokensUsed = _source.SessionAiTokensUsed,

            CurrentForm = SelectedFormTag,
            RagePokeThreshold = rageTh,
            ShowBottomHud = ChkShowBottomHud.IsChecked == true,
            ShowSystemStats = ChkShowSystemStats.IsChecked == true,
            EnableAutoStart = ChkAutoStart.IsChecked == true,
            EnableEverythingHotkey = ChkEverythingHotkey.IsChecked == true,
            EnableClipboardHotkey = ChkClipboardHotkey.IsChecked == true,
            EnableHealthReminder = ChkEnableHealthReminder.IsChecked == true,
            HealthReminderMinutes = healthMin,

            OffWorkTime = string.IsNullOrWhiteSpace(TxtOffWorkTime.Text) ? "18:00" : TxtOffWorkTime.Text.Trim(),
            WorkStartTime = string.IsNullOrWhiteSpace(TxtWorkStartTime.Text) ? "09:00" : TxtWorkStartTime.Text.Trim(),
            WeekendRelaxMode = ChkWeekendRelax.IsChecked == true,
            EnableOffWorkReminder = ChkEnableOffWorkReminder.IsChecked == true,
            OffWorkReminderTime = string.IsNullOrWhiteSpace(TxtOffWorkReminderTime.Text) ? "18:00" : TxtOffWorkReminderTime.Text.Trim(),
            SkipReminderOnWeekend = ChkSkipReminderWeekend.IsChecked == true,
            PetScale = Math.Round(SliderScale.Value, 2),
            AlwaysOnTop = ChkTopmost.IsChecked == true,
            EnableIdleBreathing = ChkBreathing.IsChecked == true,
            EnableAutoBlink = ChkAutoBlink.IsChecked == true,
            EnableIdleAnimations = ChkEnableIdleAnims.IsChecked == true,
            IdleAnimationIntervalSec = idleSec,
            AllowIdleAnimInPeekForm = ChkIdleInPeekForm.IsChecked == true,

            EnableYouenPack = ChkPackYouen.IsChecked == true,
            EnableJojoPack = ChkPackJojo.IsChecked == true,
            EnableGundamPack = ChkPackGundam.IsChecked == true,
            EnableChainsawManPack = ChkPackCsm.IsChecked == true,
            EnableCatDailyPack = ChkPackCat.IsChecked == true,

            TokenProvider = SelectedProviderTag,
            TokenApiBaseUrl = TxtTokenBaseUrl.Text.Trim(),
            TokenApiKey = TxtTokenApiKey.Text.Trim(),
            TokenUserId = TxtTokenUserId.Text.Trim(),
            CustomJsonPath = TxtCustomJsonPath.Text.Trim(),
            CustomUnitLabel = TxtCustomUnit.Text.Trim(),
            CustomDisplayName = TxtCustomName.Text.Trim(),
            LocalTotalTokens = total,
            LocalRemainingTokens = remain,

            EnableAiQuotes = ChkEnableAiQuotes.IsChecked == true,
            AiApiUrl = TxtAiUrl.Text.Trim(),
            AiApiKey = TxtAiKey.Text.Trim(),
            AiModel = TxtAiModel.Text.Trim(),
            AiMaxTokens = maxTok
        };
    }

    private async void BtnTestToken_Click(object sender, RoutedEventArgs e)
    {
        BtnTestToken.IsEnabled = false;
        TxtTestStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(196, 181, 253));
        TxtTestStatus.Text = "正在测试查询接口...";
        try
        {
            var cfg = BuildConfigFromUi();
            var res = await _tokenService.QueryAsync(cfg);
            if (res.Success)
            {
                TxtTestStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(134, 239, 172));
                TxtTestStatus.Text = $"✔ 成功：{res.PrimaryValueText}（{res.SecondaryDetailText}）";
            }
            else
            {
                TxtTestStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133));
                TxtTestStatus.Text = $"✖ {res.SecondaryDetailText}";
            }
        }
        finally
        {
            BtnTestToken.IsEnabled = true;
        }
    }

    private async void BtnTestAi_Click(object sender, RoutedEventArgs e)
    {
        BtnTestAi.IsEnabled = false;
        TxtAiTestStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(196, 181, 253));
        TxtAiTestStatus.Text = "正在测试联网生成 AI 台词...";
        try
        {
            var cfg = BuildConfigFromUi();
            var cd = WorkCountdownService.Compute(cfg);
            PetForm activeForm = cfg.CurrentForm switch
            {
                "peek" => PetForm.DeskPeek,
                "youen" => PetForm.Youen,
                _ => PetForm.FullBody
            };
            var res = await _quoteService.TestAiQuoteAsync(cfg, cd, activeForm);
            if (res.Success)
            {
                if (res.TokensUsed > 0)
                {
                    _source.SessionAiTokensUsed += res.TokensUsed;
                    TxtAiUsageStat.Text = $"累计 AI 动态台词已消耗：{_source.SessionAiTokensUsed:N0} Tokens";
                }
                TxtAiTestStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(134, 239, 172));
                TxtAiTestStatus.Text = $"✔ {res.Message}";
            }
            else
            {
                TxtAiTestStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133));
                TxtAiTestStatus.Text = $"✖ {res.Message}";
            }
        }
        finally
        {
            BtnTestAi.IsEnabled = true;
        }
    }

    private void PresetDeepSeek_Click(object sender, RoutedEventArgs e)
    {
        TxtAiUrl.Text = "https://api.deepseek.com/v1/chat/completions";
        TxtAiModel.Text = "deepseek-chat";
        TxtAiMaxTokens.Text = "64";
    }

    private void PresetGemini_Click(object sender, RoutedEventArgs e)
    {
        TxtAiUrl.Text = "https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";
        TxtAiModel.Text = "gemini-3.5-flash-lite";
        TxtAiMaxTokens.Text = "96";
    }

    private void PresetVertexExpress_Click(object sender, RoutedEventArgs e)
    {
        TxtAiUrl.Text = "https://aiplatform.googleapis.com/v1/publishers/google/models/{model}:generateContent";
        TxtAiModel.Text = "gemini-3.5-flash-lite";
        TxtAiMaxTokens.Text = "96";
    }

    private void PresetOpenRouter_Click(object sender, RoutedEventArgs e)
    {
        TxtAiUrl.Text = "https://openrouter.ai/api/v1/chat/completions";
        TxtAiModel.Text = "google/gemini-3.5-flash-lite";
        TxtAiMaxTokens.Text = "64";
    }

    private void PresetSiliconFlow_Click(object sender, RoutedEventArgs e)
    {
        TxtAiUrl.Text = "https://api.siliconflow.cn/v1/chat/completions";
        TxtAiModel.Text = "Qwen/Qwen2.5-7B-Instruct";
        TxtAiMaxTokens.Text = "64";
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (!TimeSpan.TryParse(TxtOffWorkTime.Text.Trim(), out _))
        {
            System.Windows.MessageBox.Show("下班时间格式无效，请使用 24 小时制（例如 18:00）！", "格式提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var updated = BuildConfigFromUi();
        var (autoOk, autoMsg) = AutoStartService.SetEnabled(updated.EnableAutoStart);
        if (!autoOk)
        {
            System.Windows.MessageBox.Show(autoMsg, "开机自启提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        _onSaved(updated);
        Close();
    }

    private void BtnPreviewReminder_Click(object sender, RoutedEventArgs e)
    {
        PetForm form = SelectedFormTag switch
        {
            "peek" => PetForm.DeskPeek,
            "youen" => PetForm.Youen,
            _ => PetForm.FullBody
        };
        string t = string.IsNullOrWhiteSpace(TxtOffWorkReminderTime.Text) ? "18:00" : TxtOffWorkReminderTime.Text.Trim();
        var win = new ClockOutReminderWindow(form, t, isPreview: true);
        win.Show();
        win.Activate();
    }

    private void BtnOpenChangelog_Click(object sender, RoutedEventArgs e)
    {
        PetForm form = SelectedFormTag switch
        {
            "peek" => PetForm.DeskPeek,
            "youen" => PetForm.Youen,
            _ => PetForm.FullBody
        };
        var about = new AboutWindow(form) { Owner = this };
        about.ShowDialog();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
