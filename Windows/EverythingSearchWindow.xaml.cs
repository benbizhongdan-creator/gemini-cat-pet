using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GeminiCatPet.Models;
using GeminiCatPet.Services;

namespace GeminiCatPet.Windows;

public partial class EverythingSearchWindow : Window
{
    private readonly EverythingService _everything;
    private readonly Func<PetForm> _getActiveForm;
    private readonly Action<double, double>? _onSizeSaved;
    private readonly DispatcherTimer _debounceTimer;
    private CancellationTokenSource? _searchCts;
    private MathEvalResult? _currentCalcResult;
    private bool _isInitializing = true;
    private bool _forceClosing = false;
    private bool _isCustomMaximized = false;
    private Rect _restoreBounds;

    public EverythingSearchWindow(
        EverythingService everything,
        Func<PetForm> getActiveForm,
        double initialWidth = 780,
        double initialHeight = 560,
        Action<double, double>? onSizeSaved = null)
    {
        InitializeComponent();
        _everything = everything;
        _getActiveForm = getActiveForm;
        _onSizeSaved = onSizeSaved;

        Width = Math.Clamp(initialWidth, MinWidth, SystemParameters.WorkArea.Width - 24);
        Height = Math.Clamp(initialHeight, MinHeight, SystemParameters.WorkArea.Height - 24);

        _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _debounceTimer.Tick += async (_, _) =>
        {
            _debounceTimer.Stop();
            await ExecuteSearchAsync();
        };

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
        _debounceTimer.Stop();
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = null;
        Close();
    }

    public void SetTopmost(bool topmost) => Topmost = topmost;

    public void OpenAndFocus(Window anchor)
    {
        PositionNearAnchorOrCenter(anchor);
        RefreshConnectionBadge();
        UpdatePersonaEmptyHint();
        Show();
        Activate();
        TxtQuery.Focus();
        TxtQuery.SelectAll();

        if (!string.IsNullOrWhiteSpace(TxtQuery.Text))
        {
            _ = ExecuteSearchAsync();
        }
    }

    private void PositionNearAnchorOrCenter(Window anchor)
    {
        var wa = SystemParameters.WorkArea;
        double targetLeft = anchor.Left - Width + 18;
        if (targetLeft < wa.Left + 12)
        {
            targetLeft = anchor.Left + anchor.Width - 18;
        }
        if (targetLeft + Width > wa.Right - 12 || targetLeft < wa.Left + 12)
        {
            targetLeft = wa.Left + (wa.Width - Width) / 2.0;
        }

        double targetTop = anchor.Top + (anchor.Height - Height) * 0.45;
        targetTop = Math.Clamp(targetTop, wa.Top + 14, Math.Max(wa.Top + 14, wa.Bottom - Height - 14));

        Left = targetLeft;
        Top = targetTop;
    }

    private void UpdatePersonaEmptyHint()
    {
        if (LstResults.Items.Count > 0) return;
        bool running = EverythingService.IsEverythingRunning();
        if (!running)
        {
            TxtEmptyIcon.Text = "⚡";
            TxtEmptyHint.Text = "未检测到正在运行的 Everything 后台服务。点右上角「🚀 启动 Everything」或先手动打开 Everything 即可秒搜全盘！";
            return;
        }

        TxtEmptyIcon.Text = "🔍";
        TxtEmptyHint.Text = _getActiveForm() == PetForm.Youen
            ? "柚恩帮柚恩蜜秒搜全盘文件！打开路径全走后台异步防卡死，大目录推荐直接点「📁 目录」～"
            : "输入关键词秒搜全盘文件喵！所有定位与打开均走独立异步进程，彻底告别打开路径卡死 ✦";
    }

    private void RefreshConnectionBadge()
    {
        bool running = EverythingService.IsEverythingRunning();
        if (running)
        {
            TxtConnStatus.Text = "● Everything 已连接";
            TxtConnStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 231, 183));
            StatusPill.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 57, 42));
            StatusPill.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(52, 211, 153));
            BtnStartEverything.Visibility = Visibility.Collapsed;
        }
        else
        {
            TxtConnStatus.Text = "● Everything 未运行";
            TxtConnStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(253, 186, 116));
            StatusPill.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(64, 34, 20));
            StatusPill.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 146, 60));
            BtnStartEverything.Visibility = Visibility.Visible;
        }
    }

    private string BuildEffectiveQuery()
    {
        string userText = (TxtQuery.Text ?? string.Empty).Trim();
        string prefix = string.Empty;
        if (ChipFolder.IsChecked == true)
            prefix = "folder:";
        else if (ChipDoc.IsChecked == true)
            prefix = "ext:pdf;doc;docx;xls;xlsx;ppt;pptx;txt;md";
        else if (ChipPic.IsChecked == true)
            prefix = "ext:png;jpg;jpeg;webp;gif;bmp;svg;psd";
        else if (ChipVideo.IsChecked == true)
            prefix = "ext:mp4;mkv;avi;mov;flv;wmv;webm";
        else if (ChipArchive.IsChecked == true)
            prefix = "ext:zip;rar;7z;tar;gz";

        if (string.IsNullOrEmpty(prefix)) return userText;
        if (string.IsNullOrEmpty(userText)) return prefix;
        return $"{prefix} {userText}";
    }

    private EverythingSortMode SelectedSortMode
    {
        get
        {
            string tag = (CmbSort.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "date";
            return tag switch
            {
                "name" => EverythingSortMode.NameAsc,
                "size" => EverythingSortMode.SizeDesc,
                _ => EverythingSortMode.DateModifiedDesc
            };
        }
    }

    private void UpdateInstantCalculator()
    {
        if (MathEvaluator.TryEvaluate(TxtQuery.Text, out var calc))
        {
            _currentCalcResult = calc;
            TxtCalcExpr.Text = $"{calc.NormalizedExpr} =";
            TxtCalcValue.Text = calc.DisplayValue;
            CalcResultCard.Visibility = Visibility.Visible;
        }
        else
        {
            _currentCalcResult = null;
            CalcResultCard.Visibility = Visibility.Collapsed;
        }
    }

    private void CopyCalcResult()
    {
        if (_currentCalcResult == null || !_currentCalcResult.Success) return;
        try
        {
            System.Windows.Clipboard.SetText(_currentCalcResult.CopyValue);
            SetToastSuccess($"🧮 已复制计算结果：{_currentCalcResult.CopyValue}");
        }
        catch (Exception ex)
        {
            SetStatus($"复制结果失败：{ex.Message}", isError: true);
        }
    }

    private async Task ExecuteSearchAsync()
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        var cts = new CancellationTokenSource();
        _searchCts = cts;

        UpdateInstantCalculator();
        string rawTrimmed = (TxtQuery.Text ?? string.Empty).Trim();
        if (_currentCalcResult != null && (rawTrimmed.StartsWith("=") || rawTrimmed.StartsWith("＝")))
        {
            LstResults.ItemsSource = null;
            EmptyOverlay.Visibility = Visibility.Visible;
            TxtEmptyIcon.Text = "🧮";
            TxtEmptyHint.Text = $"计算结果：{_currentCalcResult.DisplayValue}（直接按 Enter 一键复制结果）";
            SetToastSuccess($"🧮 极速计算完成：{_currentCalcResult.NormalizedExpr} = {_currentCalcResult.DisplayValue}");
            return;
        }

        RefreshConnectionBadge();
        string effective = BuildEffectiveQuery();
        if (string.IsNullOrWhiteSpace(effective))
        {
            LstResults.ItemsSource = null;
            EmptyOverlay.Visibility = Visibility.Visible;
            UpdatePersonaEmptyHint();
            SetStatus("就绪 · 输入关键词即时搜索（Alt+E 随时呼出）", isError: false);
            return;
        }

        SetStatus("正在极速检索 Everything 索引...", isError: false);
        var res = await _everything.QueryAsync(effective, maxResults: 80, sortMode: SelectedSortMode, ct: cts.Token);
        if (cts.IsCancellationRequested) return;

        if (!res.Success)
        {
            LstResults.ItemsSource = null;
            EmptyOverlay.Visibility = Visibility.Visible;
            TxtEmptyIcon.Text = res.EverythingNotRunning ? "⚡" : "⚠";
            TxtEmptyHint.Text = res.StatusMessage;
            SetStatus(res.StatusMessage, isError: true);
            return;
        }

        LstResults.ItemsSource = res.Items;
        if (res.Items.Count > 0)
        {
            EmptyOverlay.Visibility = Visibility.Collapsed;
            LstResults.SelectedIndex = 0;
        }
        else
        {
            EmptyOverlay.Visibility = Visibility.Visible;
            TxtEmptyIcon.Text = "🫧";
            TxtEmptyHint.Text = $"没有匹配「{(TxtQuery.Text ?? string.Empty).Trim()}」的文件，换个关键词或切换左侧「全部」筛选试试～";
        }
        SetStatus(res.StatusMessage, isError: false);
    }

    private void SetStatus(string text, bool isError)
    {
        TxtFooterStatus.Text = text;
        TxtFooterStatus.Foreground = isError
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(184, 175, 214));
    }

    private void SetToastSuccess(string text)
    {
        TxtFooterStatus.Text = text;
        TxtFooterStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 231, 183));
    }

    // ==================== Non-Blocking Anti-Freeze Actions ====================

    private async Task RunOpenItemAsync(EverythingSearchItem? item)
    {
        if (item == null) return;
        SetStatus($"正在后台打开：{item.Name} ...", isError: false);
        var (ok, msg) = await EverythingService.OpenItemSafeAsync(item);
        if (ok) SetToastSuccess(msg);
        else SetStatus(msg, isError: true);
    }

    private async Task RunLocateItemAsync(EverythingSearchItem? item)
    {
        if (item == null) return;
        SetStatus($"正在后台独立进程定位：{item.Name} ...", isError: false);
        var (ok, msg) = await EverythingService.RevealInExplorerSafeAsync(item);
        if (ok) SetToastSuccess(msg);
        else SetStatus(msg, isError: true);
    }

    private async Task RunOpenDirOnlyAsync(EverythingSearchItem? item)
    {
        if (item == null) return;
        SetStatus($"正在极速打开目录（防卡死跳过选中）...", isError: false);
        var (ok, msg) = await EverythingService.OpenParentFolderOnlySafeAsync(item);
        if (ok) SetToastSuccess(msg);
        else SetStatus(msg, isError: true);
    }

    private async Task RunOpenTerminalAsync(EverythingSearchItem? item)
    {
        if (item == null) return;
        var (ok, msg) = await EverythingService.OpenInTerminalSafeAsync(item);
        if (ok) SetToastSuccess(msg);
        else SetStatus(msg, isError: true);
    }

    private void RunCopyPath(EverythingSearchItem? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.FullPath)) return;
        try
        {
            System.Windows.Clipboard.SetText(item.FullPath);
            SetToastSuccess($"📋 已复制完整路径：{item.FullPath}");
        }
        catch (Exception ex)
        {
            SetStatus($"复制路径失败：{ex.Message}", isError: true);
        }
    }

    // ==================== UI & Keyboard Events ====================

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximizeRestore();
            return;
        }
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            if (_isCustomMaximized)
            {
                ToggleMaximizeRestore();
            }
            DragMove();
        }
    }

    private void ToggleMaximizeRestore()
    {
        var wa = SystemParameters.WorkArea;
        if (!_isCustomMaximized)
        {
            _restoreBounds = new Rect(Left, Top, Width, Height);
            _isCustomMaximized = true;
            Left = wa.Left + 8;
            Top = wa.Top + 8;
            Width = Math.Max(MinWidth, wa.Width - 16);
            Height = Math.Max(MinHeight, wa.Height - 16);
            BtnMaxRestore.Content = "❐";
        }
        else
        {
            _isCustomMaximized = false;
            Left = _restoreBounds.Left;
            Top = _restoreBounds.Top;
            Width = Math.Max(MinWidth, _restoreBounds.Width);
            Height = Math.Max(MinHeight, _restoreBounds.Height);
            BtnMaxRestore.Content = "□";
        }
    }

    private void BtnMaxRestore_Click(object sender, RoutedEventArgs e) => ToggleMaximizeRestore();

    private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_isCustomMaximized) return;
        var wa = SystemParameters.WorkArea;
        Width = Math.Clamp(Width + e.HorizontalChange, MinWidth, wa.Width - 16);
        Height = Math.Clamp(Height + e.VerticalChange, MinHeight, wa.Height - 16);
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_isInitializing || _isCustomMaximized || !IsLoaded) return;
        _onSizeSaved?.Invoke(Math.Round(Width), Math.Round(Height));
    }

    private void TxtQuery_TextChanged(object sender, TextChangedEventArgs e)
    {
        bool hasText = !string.IsNullOrEmpty(TxtQuery.Text);
        TxtPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        BtnClearQuery.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;

        // Evaluate math immediately with 0ms lag while debouncing Everything file search
        UpdateInstantCalculator();
        _debounceTimer.Stop();
        _debounceTimer.Start();
    }

    private void BtnCopyCalc_Click(object sender, RoutedEventArgs e) => CopyCalcResult();

    private void BtnClearQuery_Click(object sender, RoutedEventArgs e)
    {
        TxtQuery.Clear();
        TxtQuery.Focus();
    }

    private void FilterChip_Checked(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _ = ExecuteSearchAsync();
    }

    private void CmbSort_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        _ = ExecuteSearchAsync();
    }

    private async void BtnStartEverything_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = EverythingService.TryStartEverythingBackground();
        if (ok)
        {
            SetToastSuccess(msg);
            await Task.Delay(1200);
            RefreshConnectionBadge();
            if (!string.IsNullOrWhiteSpace(BuildEffectiveQuery())) await ExecuteSearchAsync();
            else UpdatePersonaEmptyHint();
        }
        else
        {
            SetStatus(msg, isError: true);
        }
    }

    private void BtnRecheck_Click(object sender, RoutedEventArgs e)
    {
        RefreshConnectionBadge();
        _ = ExecuteSearchAsync();
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Hide();

    private async void LstResults_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstResults.SelectedItem is EverythingSearchItem item)
        {
            await RunOpenItemAsync(item);
        }
    }

    private async void BtnLocateItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is EverythingSearchItem item)
            await RunLocateItemAsync(item);
    }

    private async void BtnOpenDirOnly_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is EverythingSearchItem item)
            await RunOpenDirOnlyAsync(item);
    }

    private void BtnCopyPath_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is EverythingSearchItem item)
            RunCopyPath(item);
    }

    private async void BtnOpenTerminal_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is EverythingSearchItem item)
            await RunOpenTerminalAsync(item);
    }

    private void TxtQuery_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Down && LstResults.Items.Count > 0)
        {
            LstResults.SelectedIndex = Math.Min(LstResults.Items.Count - 1, Math.Max(0, LstResults.SelectedIndex + 1));
            LstResults.ScrollIntoView(LstResults.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && LstResults.Items.Count > 0)
        {
            LstResults.SelectedIndex = Math.Max(0, LstResults.SelectedIndex - 1);
            LstResults.ScrollIntoView(LstResults.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter || e.Key == Key.System)
        {
            _ = HandleEnterShortcutAsync(e);
        }
    }

    private void LstResults_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter || e.Key == Key.System)
        {
            _ = HandleEnterShortcutAsync(e);
        }
        else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (LstResults.SelectedItem is EverythingSearchItem item)
            {
                RunCopyPath(item);
                e.Handled = true;
            }
        }
    }

    private async Task HandleEnterShortcutAsync(System.Windows.Input.KeyEventArgs e)
    {
        bool isAltEnter = (e.Key == Key.System && e.SystemKey == Key.Enter) ||
                          (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Alt) != 0);
        bool isCtrlEnter = e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool isPlainEnter = e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None;

        if (!isAltEnter && !isCtrlEnter && !isPlainEnter) return;
        if (isPlainEnter && _currentCalcResult != null && LstResults.SelectedItem == null)
        {
            e.Handled = true;
            CopyCalcResult();
            return;
        }
        if (LstResults.SelectedItem is not EverythingSearchItem item) return;

        e.Handled = true;
        if (isAltEnter) await RunOpenDirOnlyAsync(item);
        else if (isCtrlEnter) await RunLocateItemAsync(item);
        else await RunOpenItemAsync(item);
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
        else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && string.IsNullOrEmpty(TxtQuery.SelectedText))
        {
            if (LstResults.SelectedItem is EverythingSearchItem item)
            {
                RunCopyPath(item);
                e.Handled = true;
            }
        }
    }
}
