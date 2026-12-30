using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    private readonly FormulaPresetService _formulas;
    private readonly Func<PetForm> _getActiveForm;
    private readonly Action<double, double>? _onSizeSaved;
    private readonly DispatcherTimer _debounceTimer;
    private CancellationTokenSource? _searchCts;
    private MathEvalResult? _currentCalcResult;
    private FormulaPreset? _selectedFormula;
    private readonly Dictionary<string, System.Windows.Controls.TextBox> _formulaParamBoxes = new(StringComparer.OrdinalIgnoreCase);
    private MathEvalResult? _activeFormulaResult;
    private string _activeFormulaSubstituted = string.Empty;
    private bool _isInitializing = true;
    private bool _forceClosing = false;
    private bool _isCustomMaximized = false;
    private Rect _restoreBounds;

    public EverythingSearchWindow(
        EverythingService everything,
        FormulaPresetService formulas,
        Func<PetForm> getActiveForm,
        double initialWidth = 780,
        double initialHeight = 560,
        Action<double, double>? onSizeSaved = null)
    {
        InitializeComponent();
        _everything = everything;
        _formulas = formulas;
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

        _formulas.PresetsChanged += () => Dispatcher.Invoke(RenderFormulaChips);
        RenderFormulaChips();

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

    public void OpenAndFocus(Window anchor, bool openFormulaPanel = false)
    {
        PositionNearAnchorOrCenter(anchor);
        RefreshConnectionBadge();
        UpdatePersonaEmptyHint();

        if (openFormulaPanel)
        {
            FormulaPanel.Visibility = Visibility.Visible;
            AddFormulaDrawer.Visibility = Visibility.Collapsed;
            RenderFormulaChips();
        }

        Show();
        Activate();

        if (openFormulaPanel && _formulaParamBoxes.Count > 0)
        {
            var firstBox = _formulaParamBoxes.Values.First();
            firstBox.Focus();
            firstBox.SelectAll();
        }
        else
        {
            TxtQuery.Focus();
            TxtQuery.SelectAll();
            if (!string.IsNullOrWhiteSpace(TxtQuery.Text))
            {
                _ = ExecuteSearchAsync();
            }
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
            TxtEmptyHint.Text = "未检测到正在运行的 Everything 后台服务。点右上角「🚀 启动 Everything」或直接使用右上角「🧮 公式模板」进行极速计算！";
            return;
        }

        TxtEmptyIcon.Text = "🔍";
        TxtEmptyHint.Text = _getActiveForm() == PetForm.Youen
            ? "柚恩帮柚恩蜜秒搜全盘文件！也可直接输 =tax 1000 13 或点右上角「🧮 公式模板」套用常用方程式～"
            : "输入关键词秒搜全盘文件喵！也可直接输算式或点右上角「🧮 公式模板」套用快捷方程式 ✦";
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

    // ==================== Instant Calculator & Quick Formula Templates ====================

    private void UpdateInstantCalculator()
    {
        if (_formulas.TryEvaluateInlineCommand(TxtQuery.Text, out var formulaCalc, out _))
        {
            _currentCalcResult = formulaCalc;
            TxtCalcTitle.Text = formulaCalc.FormulaTitle ?? "🧮 快捷公式";
            TxtCalcExpr.Text = $"{formulaCalc.NormalizedExpr} =";
            TxtCalcValue.Text = formulaCalc.DisplayValue;
            BtnSaveExprAsFormula.Visibility = Visibility.Collapsed;
            CalcResultCard.Visibility = Visibility.Visible;
            return;
        }

        if (MathEvaluator.TryEvaluate(TxtQuery.Text, out var calc))
        {
            _currentCalcResult = calc;
            TxtCalcTitle.Text = "🧮 极速计算";
            TxtCalcExpr.Text = $"{calc.NormalizedExpr} =";
            TxtCalcValue.Text = calc.DisplayValue;
            BtnSaveExprAsFormula.Visibility = Visibility.Visible;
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

    private void RenderFormulaChips()
    {
        var all = _formulas.GetAll();
        FormulaChipsPanel.Children.Clear();

        if (all.Count == 0)
        {
            _selectedFormula = null;
            ActiveFormulaBox.Visibility = Visibility.Collapsed;
            return;
        }

        if (_selectedFormula == null || !all.Any(p => p.Id == _selectedFormula.Id))
        {
            _selectedFormula = all[0];
        }

        foreach (var preset in all)
        {
            bool isSelected = _selectedFormula != null && preset.Id == _selectedFormula.Id;
            var btn = new System.Windows.Controls.Button
            {
                Content = preset.ChipLabel,
                Tag = preset,
                Cursor = System.Windows.Input.Cursors.Hand,
                Margin = new Thickness(0, 0, 6, 5),
                Padding = new Thickness(10, 4, 10, 4),
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                FontSize = 11.5,
                FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = isSelected
                    ? System.Windows.Media.Brushes.White
                    : new SolidColorBrush(System.Windows.Media.Color.FromRgb(212, 204, 238)),
                Background = isSelected
                    ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(109, 40, 217))
                    : new SolidColorBrush(System.Windows.Media.Color.FromRgb(37, 31, 61)),
                BorderBrush = isSelected
                    ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(196, 181, 253))
                    : new SolidColorBrush(System.Windows.Media.Color.FromRgb(70, 58, 112)),
                BorderThickness = new Thickness(1),
                ToolTip = $"{preset.Expression}\n{preset.Description}\n快捷命令：{preset.UsageHint}"
            };

            // Give clean rounded corners via ControlTemplate
            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            borderFactory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            borderFactory.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            borderFactory.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            borderFactory.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
            cp.SetValue(VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
            borderFactory.AppendChild(cp);
            btn.Template = new ControlTemplate(typeof(System.Windows.Controls.Button)) { VisualTree = borderFactory };

            btn.Click += (_, _) => SelectFormula(preset);
            FormulaChipsPanel.Children.Add(btn);
        }

        if (_selectedFormula != null)
        {
            BuildActiveFormulaEditor(_selectedFormula);
        }
    }

    private void SelectFormula(FormulaPreset preset)
    {
        _selectedFormula = preset;
        RenderFormulaChips();
        if (_formulaParamBoxes.Count > 0)
        {
            var first = _formulaParamBoxes.Values.First();
            first.Focus();
            first.SelectAll();
        }
    }

    private void BuildActiveFormulaEditor(FormulaPreset preset)
    {
        ActiveFormulaBox.Visibility = Visibility.Visible;
        TxtActiveFormulaTitle.Text = preset.ChipLabel;
        TxtActiveFormulaExpr.Text = preset.Expression;
        TxtActiveFormulaDesc.Text = preset.Description;
        BtnInsertFormulaCmd.Content = preset.UsageHint;

        FormulaParamsPanel.Children.Clear();
        _formulaParamBoxes.Clear();

        var vars = MathEvaluator.ExtractVariables(preset.Expression);
        if (vars.Count == 0)
        {
            FormulaParamsPanel.Children.Add(new TextBlock
            {
                Text = "固定常量算式（无需传参）",
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(157, 146, 196)),
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        else
        {
            foreach (string varName in vars)
            {
                string labelText = preset.ParamLabels.TryGetValue(varName, out var customLabel) && !string.IsNullOrWhiteSpace(customLabel)
                    ? (string.Equals(customLabel, varName, StringComparison.OrdinalIgnoreCase) ? varName : $"{customLabel} ({varName})")
                    : varName;
                string defaultVal = preset.DefaultValues.TryGetValue(varName, out var defVal) && !string.IsNullOrWhiteSpace(defVal)
                    ? defVal
                    : "10";

                var group = new StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    Margin = new Thickness(0, 2, 12, 2),
                    VerticalAlignment = VerticalAlignment.Center
                };
                group.Children.Add(new TextBlock
                {
                    Text = labelText,
                    FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(203, 195, 232)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 0)
                });

                var tb = new System.Windows.Controls.TextBox
                {
                    Text = defaultVal,
                    Width = 76,
                    Style = (Style)FindResource("MiniInputBox")
                };
                tb.TextChanged += (_, _) => RecalculateActiveFormula();
                tb.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        e.Handled = true;
                        CopyActiveFormulaResult();
                    }
                };
                group.Children.Add(tb);
                FormulaParamsPanel.Children.Add(group);
                _formulaParamBoxes[varName] = tb;
            }
        }

        RecalculateActiveFormula();
    }

    private void RecalculateActiveFormula()
    {
        if (_selectedFormula == null)
        {
            _activeFormulaResult = null;
            _activeFormulaSubstituted = string.Empty;
            TxtFormulaLiveResult.Text = "--";
            return;
        }

        var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (varName, tb) in _formulaParamBoxes)
        {
            string raw = (tb.Text ?? string.Empty).Trim().TrimEnd('%', '％');
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            {
                _activeFormulaResult = null;
                _activeFormulaSubstituted = string.Empty;
                TxtFormulaLiveResult.Text = "…";
                return;
            }
            values[varName] = v;
        }

        if (FormulaPresetService.EvaluatePreset(_selectedFormula, values, out var eval, out string sub))
        {
            _activeFormulaResult = eval;
            _activeFormulaSubstituted = sub;
            TxtFormulaLiveResult.Text = eval.DisplayValue;
        }
        else
        {
            _activeFormulaResult = null;
            _activeFormulaSubstituted = string.Empty;
            TxtFormulaLiveResult.Text = "无法计算";
        }
    }

    private void CopyActiveFormulaResult()
    {
        if (_activeFormulaResult == null || !_activeFormulaResult.Success)
        {
            SetStatus("请先填写有效的数字参数后再复制结果。", isError: true);
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(_activeFormulaResult.CopyValue);
            SetToastSuccess($"🧮 已复制「{_selectedFormula?.Name}」计算结果：{_activeFormulaResult.CopyValue}");
        }
        catch (Exception ex)
        {
            SetStatus($"复制结果失败：{ex.Message}", isError: true);
        }
    }

    private void ToggleFormulaPanel()
    {
        bool opening = FormulaPanel.Visibility != Visibility.Visible;
        FormulaPanel.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
        if (opening)
        {
            RenderFormulaChips();
            if (_formulaParamBoxes.Count > 0)
            {
                var first = _formulaParamBoxes.Values.First();
                first.Focus();
                first.SelectAll();
            }
        }
        else
        {
            AddFormulaDrawer.Visibility = Visibility.Collapsed;
            TxtQuery.Focus();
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
        if (rawTrimmed.StartsWith("=") || rawTrimmed.StartsWith("＝"))
        {
            LstResults.ItemsSource = null;
            EmptyOverlay.Visibility = Visibility.Visible;
            TxtEmptyIcon.Text = "🧮";

            if (_currentCalcResult != null)
            {
                string titlePrefix = !string.IsNullOrWhiteSpace(_currentCalcResult.FormulaTitle)
                    ? $"{_currentCalcResult.FormulaTitle}："
                    : "计算结果：";
                TxtEmptyHint.Text = $"{titlePrefix}{_currentCalcResult.DisplayValue}（直接按 Enter 一键复制结果）";
                SetToastSuccess($"🧮 极速计算完成：{_currentCalcResult.NormalizedExpr} = {_currentCalcResult.DisplayValue}");
            }
            else
            {
                var hints = _formulas.GetAll().Take(5).Select(p => $"{p.ChipLabel}({p.UsageHint})");
                TxtEmptyHint.Text = "输入算式或快捷公式命令即可秒算，例如：\n" + string.Join("  ·  ", hints) + "\n也可点击右上角「🧮 公式模板」可视化填参或新建自定义公式！";
                SetStatus("公式计算模式 · 支持直接输入 =算式 或 =公式代号 参数1 参数2", isError: false);
            }
            return;
        }

        RefreshConnectionBadge();
        string effective = BuildEffectiveQuery();
        if (string.IsNullOrWhiteSpace(effective))
        {
            LstResults.ItemsSource = null;
            EmptyOverlay.Visibility = Visibility.Visible;
            UpdatePersonaEmptyHint();
            SetStatus("就绪 · 输入关键词即时搜索（Alt+E 呼出 · Ctrl+M 公式模板）", isError: false);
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
        SetStatus("正在极速打开目录（防卡死跳过选中）...", isError: false);
        var (ok, msg) = await EverythingService.OpenParentFolderOnlySafeAsync(item);
        if (ok) SetToastSuccess(msg);
        else SetStatus(msg, isError: true);
    }

    private async Task RunOpenTerminalAsync(EverythingSearchItem? item)
    {
        if (item == null) return;
        SetStatus("正在终端中打开目录...", isError: false);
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

    // ==================== Formula Panel UI Handlers ====================

    private void BtnToggleFormulas_Click(object sender, RoutedEventArgs e) => ToggleFormulaPanel();

    private void BtnSaveExprAsFormula_Click(object sender, RoutedEventArgs e)
    {
        string expr = _currentCalcResult?.NormalizedExpr ?? (TxtQuery.Text ?? string.Empty).TrimStart('=', '＝').Trim();
        FormulaPanel.Visibility = Visibility.Visible;
        AddFormulaDrawer.Visibility = Visibility.Visible;
        TxtNewFormulaExpr.Text = expr;
        TxtNewFormulaName.Text = string.Empty;
        TxtNewFormulaKey.Text = string.Empty;
        TxtNewFormulaIcon.Text = "📐";
        TxtNewFormulaName.Focus();
    }

    private void BtnShowAddFormula_Click(object sender, RoutedEventArgs e)
    {
        bool show = AddFormulaDrawer.Visibility != Visibility.Visible;
        AddFormulaDrawer.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show)
        {
            TxtNewFormulaName.Clear();
            TxtNewFormulaKey.Clear();
            TxtNewFormulaIcon.Text = "📐";
            TxtNewFormulaExpr.Clear();
            TxtDetectedVars.Text = "输入方程式自动识别变量（例：10 + (w - 1) * 4）";
            TxtNewFormulaName.Focus();
        }
    }

    private void BtnCancelNewFormula_Click(object sender, RoutedEventArgs e)
    {
        AddFormulaDrawer.Visibility = Visibility.Collapsed;
    }

    private void TxtNewFormulaExpr_TextChanged(object sender, TextChangedEventArgs e)
    {
        string expr = (TxtNewFormulaExpr.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(expr))
        {
            TxtDetectedVars.Text = "输入方程式自动识别变量（例：10 + (w - 1) * 4）";
            TxtDetectedVars.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(125, 211, 252));
            return;
        }

        if (MathEvaluator.ValidateFormula(expr, out var vars, out _))
        {
            TxtDetectedVars.Text = vars.Count > 0
                ? $"✓ 语法有效 · 自动识别变量：{string.Join(", ", vars)}"
                : "✓ 语法有效（固定常量算式）";
            TxtDetectedVars.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 231, 183));
        }
        else
        {
            TxtDetectedVars.Text = "⚠ 语法尚未完整（支持 + - * / ^ % () 与 sqrt/round/min/max）";
            TxtDetectedVars.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36));
        }
    }

    private void BtnSaveNewFormula_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg, saved) = _formulas.AddCustomPreset(
            TxtNewFormulaName.Text ?? string.Empty,
            TxtNewFormulaKey.Text ?? string.Empty,
            TxtNewFormulaExpr.Text ?? string.Empty,
            description: string.Empty,
            icon: TxtNewFormulaIcon.Text ?? "📐");

        if (!ok || saved == null)
        {
            SetStatus(msg, isError: true);
            return;
        }

        AddFormulaDrawer.Visibility = Visibility.Collapsed;
        _selectedFormula = saved;
        RenderFormulaChips();
        SetToastSuccess($"✅ {msg}（已持久化保存至 formulas.json）");
    }

    private void BtnDeleteFormula_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedFormula == null) return;
        string name = _selectedFormula.ChipLabel;
        if (_formulas.DeletePreset(_selectedFormula.Id))
        {
            _selectedFormula = null;
            RenderFormulaChips();
            SetToastSuccess($"已删除公式「{name}」（点「↺ 补全默认」可恢复内置模板）");
        }
    }

    private void BtnRestoreFormulas_Click(object sender, RoutedEventArgs e)
    {
        _formulas.RestoreMissingDefaults();
        RenderFormulaChips();
        SetToastSuccess("↺ 已补全所有内置默认快捷公式模板！");
    }

    private void BtnCopyFormulaResult_Click(object sender, RoutedEventArgs e) => CopyActiveFormulaResult();

    private void BtnFillFormulaToQuery_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_activeFormulaSubstituted))
        {
            SetStatus("请先填写有效数字参数。", isError: true);
            return;
        }
        TxtQuery.Text = "=" + _activeFormulaSubstituted;
        TxtQuery.Focus();
        TxtQuery.CaretIndex = TxtQuery.Text.Length;
    }

    private void BtnInsertFormulaCmd_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedFormula == null) return;
        TxtQuery.Text = _selectedFormula.UsageHint;
        TxtQuery.Focus();
        TxtQuery.CaretIndex = TxtQuery.Text.Length;
    }

    // ==================== Window & Keyboard Events ====================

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

        // Evaluate math / formula immediately with 0ms lag while debouncing Everything file search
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
            if (AddFormulaDrawer.Visibility == Visibility.Visible)
            {
                AddFormulaDrawer.Visibility = Visibility.Collapsed;
            }
            else
            {
                Hide();
            }
            e.Handled = true;
        }
        else if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control)
        {
            ToggleFormulaPanel();
            e.Handled = true;
        }
        else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
        {
            bool allowCopyFile = Keyboard.FocusedElement is not System.Windows.Controls.TextBox focusedTb ||
                                 (focusedTb == TxtQuery && string.IsNullOrEmpty(focusedTb.SelectedText));
            if (allowCopyFile && LstResults.SelectedItem is EverythingSearchItem item)
            {
                RunCopyPath(item);
                e.Handled = true;
            }
        }
    }
}
