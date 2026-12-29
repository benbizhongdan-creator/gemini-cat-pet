using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using GeminiCatPet.Models;
using GeminiCatPet.Services;

namespace GeminiCatPet.Windows;

public partial class AboutWindow : Window
{
    private readonly PetForm _activeForm;

    public AboutWindow(PetForm activeForm)
    {
        InitializeComponent();
        _activeForm = activeForm;
        LoadVersionInfo();
    }

    private void LoadVersionInfo()
    {
        TxtVersionBadge.Text = AppVersionInfo.CurrentVersion;
        TxtBuildMeta.Text = $"构建时间：{AppVersionInfo.BuildTimeText}  ·  .NET 7 WPF";
        TxtActiveForm.Text = _activeForm switch
        {
            PetForm.Youen => "🍊 柚恩不加糖形态（银白短发 1.0 官服）",
            PetForm.DeskPeek => "👀 Gemini 趴桌 45° 仰望形态",
            _ => "🐱 Gemini 全身猫娘形态"
        };

        string currentExe = AutoStartService.GetExecutablePath();
        string appDir = Path.GetDirectoryName(currentExe) ?? AppContext.BaseDirectory;
        TxtAppPath.Text = appDir;

        bool autoEnabled = AutoStartService.IsEnabled();
        if (autoEnabled)
        {
            string regPath = AutoStartService.GetRegisteredPath();
            bool synced = string.Equals(regPath, currentExe, StringComparison.OrdinalIgnoreCase);
            TxtAutoStartInfo.Text = synced
                ? "已开启（已自动同步指向当前最新版本）"
                : $"已开启（当前注册表：{regPath}）";
            TxtAutoStartInfo.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(134, 239, 172));
        }
        else
        {
            TxtAutoStartInfo.Text = "未开启（可在右键菜单或设置中开启）";
            TxtAutoStartInfo.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(180, 170, 205));
        }

        ChangelogItems.ItemsSource = AppVersionInfo.Changelog;
        TxtReleaseCount.Text = $"共 {AppVersionInfo.Changelog.Count} 个版本记录";
    }

    private void BtnOpenAppDir_Click(object sender, RoutedEventArgs e)
    {
        string dir = TxtAppPath.Text;
        if (string.IsNullOrWhiteSpace(dir)) return;
        _ = Task.Run(() =>
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/n,\"{dir}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
            catch
            {
                // Ignore shell launch error
            }
        });
        TxtCopyToast.Text = "📂 已在后台打开程序目录";
    }

    private void BtnCopyDiag_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string summary =
                $"GeminiCatPet {AppVersionInfo.CurrentVersion}\n" +
                $"Build: {AppVersionInfo.BuildTimeText}\n" +
                $"Path: {AutoStartService.GetExecutablePath()}\n" +
                $"AutoStart: {AutoStartService.GetRegisteredPath()}\n" +
                $"Repo: {AppVersionInfo.RepoUrl}";
            System.Windows.Clipboard.SetText(summary);
            TxtCopyToast.Text = "✔ 已复制版本信息";
        }
        catch
        {
            TxtCopyToast.Text = "复制失败";
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
