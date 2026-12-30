using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GeminiCatPet.Services;

namespace GeminiCatPet.Windows;

public partial class ClipboardHistoryWindow : Window
{
    private readonly ClipboardHistoryService _service;
    private bool _isInitializing = true;
    private bool _forceClosing = false;

    public ClipboardHistoryWindow(ClipboardHistoryService service)
    {
        InitializeComponent();
        _service = service;
        _service.HistoryChanged += OnHistoryChanged;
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
        _service.HistoryChanged -= OnHistoryChanged;
        Close();
    }

    public void SetTopmost(bool topmost) => Topmost = topmost;

    public void OpenAndFocus(Window anchor)
    {
        var wa = SystemParameters.WorkArea;
        double targetLeft = anchor.Left - Width + 18;
        if (targetLeft < wa.Left + 12) targetLeft = anchor.Left + anchor.Width - 18;
        if (targetLeft + Width > wa.Right - 12 || targetLeft < wa.Left + 12)
            targetLeft = wa.Left + (wa.Width - Width) / 2.0;

        double targetTop = Math.Clamp(anchor.Top + (anchor.Height - Height) * 0.45, wa.Top + 14, Math.Max(wa.Top + 14, wa.Bottom - Height - 14));
        Left = targetLeft;
        Top = targetTop;

        RefreshList();
        Show();
        Activate();
        TxtSearch.Focus();
        TxtSearch.SelectAll();
    }

    private void OnHistoryChanged()
    {
        if (IsVisible)
        {
            Dispatcher.BeginInvoke(RefreshList);
        }
    }

    private void RefreshList()
    {
        bool pinnedOnly = ChipPinned.IsChecked == true;
        var items = _service.GetItems(TxtSearch.Text, pinnedOnly);
        LstHistory.ItemsSource = items;
        TxtCountBadge.Text = $"{items.Count} 条记录";
        EmptyState.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (items.Count > 0 && LstHistory.SelectedIndex < 0)
        {
            LstHistory.SelectedIndex = 0;
        }
    }

    private void CopyItemAndHide(ClipboardHistoryItem? item, bool hideAfter)
    {
        if (item == null) return;
        if (_service.CopyBackToClipboard(item))
        {
            TxtFooterToast.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 231, 183));
            TxtFooterToast.Text = "✔ 已复制到剪贴板！直接 Ctrl+V 即可粘贴";
            if (hideAfter) Hide();
        }
        else
        {
            TxtFooterToast.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133));
            TxtFooterToast.Text = "剪贴板暂时被其他程序占用，请重试一次";
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        TxtPlaceholder.Visibility = string.IsNullOrEmpty(TxtSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (!_isInitializing) RefreshList();
    }

    private void Filter_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitializing) RefreshList();
    }

    private void BtnCopy_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ClipboardHistoryItem item)
            CopyItemAndHide(item, hideAfter: true);
    }

    private void BtnPin_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ClipboardHistoryItem item)
        {
            _service.TogglePin(item.Id);
            RefreshList();
        }
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ClipboardHistoryItem item)
        {
            _service.DeleteItem(item.Id);
            RefreshList();
        }
    }

    private void BtnClearUnpinned_Click(object sender, RoutedEventArgs e)
    {
        _service.ClearUnpinned();
        RefreshList();
        TxtFooterToast.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(196, 181, 253));
        TxtFooterToast.Text = "🧹 已清空未收藏的历史记录（星标收藏已保留）";
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Hide();

    private void LstHistory_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstHistory.SelectedItem is ClipboardHistoryItem item)
            CopyItemAndHide(item, hideAfter: true);
    }

    private void TxtSearch_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Down && LstHistory.Items.Count > 0)
        {
            LstHistory.SelectedIndex = Math.Min(LstHistory.Items.Count - 1, Math.Max(0, LstHistory.SelectedIndex + 1));
            LstHistory.ScrollIntoView(LstHistory.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && LstHistory.Items.Count > 0)
        {
            LstHistory.SelectedIndex = Math.Max(0, LstHistory.SelectedIndex - 1);
            LstHistory.ScrollIntoView(LstHistory.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && LstHistory.SelectedItem is ClipboardHistoryItem item)
        {
            CopyItemAndHide(item, hideAfter: true);
            e.Handled = true;
        }
    }

    private void LstHistory_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && LstHistory.SelectedItem is ClipboardHistoryItem item)
        {
            CopyItemAndHide(item, hideAfter: true);
            e.Handled = true;
        }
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
