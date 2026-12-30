using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace GeminiCatPet.Services;

public sealed class ChangelogEntry
{
    public string Version { get; init; } = string.Empty;
    public string Date { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public bool IsLatest { get; init; }
    public string[] Highlights { get; init; } = Array.Empty<string>();
}

public static class AppVersionInfo
{
    public const string RepoUrl = "https://github.com/benbizhongdan-creator/gemini-cat-pet";

    public static string CurrentVersion
    {
        get
        {
            var asm = Assembly.GetExecutingAssembly();
            string? infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoVer))
            {
                int plusIdx = infoVer.IndexOf('+');
                string clean = plusIdx > 0 ? infoVer[..plusIdx] : infoVer;
                return clean.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? clean : $"v{clean}";
            }
            var v = asm.GetName().Version;
            return v != null ? $"v{v.Major}.{v.Minor}.{v.Build}" : "v1.4.3";
        }
    }

    public static string BuildTimeText
    {
        get
        {
            try
            {
                string exe = AutoStartService.GetExecutablePath();
                if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe))
                {
                    return File.GetLastWriteTime(exe).ToString("yyyy-MM-dd HH:mm:ss");
                }
            }
            catch
            {
                // Ignore IO error
            }
            return DateTime.Now.ToString("yyyy-MM-dd");
        }
    }

    public static IReadOnlyList<ChangelogEntry> Changelog { get; } = new List<ChangelogEntry>
    {
        new()
        {
            Version = "v1.6.1",
            Date = "2026-12-30",
            Title = "Alt+E 极速计算器新增「常用快捷公式 / 自定义方程式模板」",
            IsLatest = true,
            Highlights = new[]
            {
                "🧮 内置 7 组高频快捷公式（含税价、倒算未税、折后价、涨跌幅%、时薪换算、勾股斜边、BMI 指数），在 Alt+E 右上角点「🧮 公式模板」（或按 Ctrl+M / 右键菜单直达）即可可视化填参 0ms 秒算并一键复制结果。",
                "⚡ 支持在 Alt+E 搜索框直接输入简写命令秒算（例如 =tax 1000 13、=含税价 1000 13、=disc 299 8.5），按 Enter 瞬间复制结果。",
                "📌 支持自定义新建/删除个人方程式模板（自动识别变量与语法校验，支持 min/max/pow/round(x,n)），并一键将当前算式「存为公式」，持久化保存至 formulas.json 且更新自动保留。"
            }
        },
        new()
        {
            Version = "v1.6.0",
            Date = "2026-12-30",
            Title = "效率全家桶：剪贴板历史管家 + 极速计算器 + 倒计时/护眼 + CPU/内存监控",
            IsLatest = false,
            Highlights = new[]
            {
                "📋 剪贴板历史管家（全局快捷键 Alt+V）：系统事件零耗电监听，保留最近 50 条复制文本/路径/代码，支持搜索、星标收藏置顶持久化、Enter/双击一键复制回贴。",
                "🧮 极速计算器（集成于 Alt+E 搜索窗）：直接输入 =128*36+50、sqrt(144)、1200*15% 或含中文括号/×÷ 算式，顶部卡片 0ms 秒出结果并支持按 Enter 一键复制。",
                "⏱️ 快速临时倒计时 + 💧 喝水/久坐护眼提醒：内置 5/10/15/25(番茄钟)/30(外卖)/45 分钟预设与自定义倒计时（运行中实时显示在桌宠底部栏），并默认每 45 分钟由柚恩/猫猫冒泡催你喝水护眼。",
                "💻 底部栏迷你 CPU / 内存占用：零延迟 Win32 原生监控、动态红黄绿变色与悬停 GB 详情，内存飙高 ≥88% 自动冒冷汗预警（可在右键或设置随时开关）。"
            }
        },
        new()
        {
            Version = "v1.5.0",
            Date = "2026-12-29",
            Title = "新增 18:00 半屏超大「下班钉钉打卡」提醒弹窗",
            IsLatest = false,
            Highlights = new[]
            {
                "每日 18:00（可自定义，默认工作日触发）自动弹出占半个屏幕的超高辨识度居中置顶打卡提醒大屏，同步当前形态角色（柚恩 / Gemini 猫娘）超大图 Q 弹立绘、实时大字时钟与专属催打卡台词。",
                "支持「✅ 我已打卡，准点开溜」「⏰ 5 分钟后再提醒我」「📱 打开电脑版钉钉」三项快捷按钮，并在右键菜单、系统托盘与设置页内置「🧪 立即预览半屏提醒」随时试看。"
            }
        },
        new()
        {
            Version = "v1.4.3",
            Date = "2026-12-29",
            Title = "版本信息与更新日志 + 修复一键原地更新启动脚本",
            IsLatest = false,
            Highlights = new[]
            {
                "新增「ℹ 版本信息 & 更新日志」窗口：右键菜单、系统托盘、设置页均可一键查看当前版本号、构建时间、程序路径与完整历史更新日志。",
                "彻底修复「启动Gemini猫娘桌宠.bat」因 UTF-8 中文注释与 LF 换行符在 cmd.exe 中解析失败的问题（改用纯 ASCII + Windows CRLF，自动关闭旧进程、原地覆盖更新并清理旧目录）。"
            }
        },
        new()
        {
            Version = "v1.4.2",
            Date = "2026-12-29",
            Title = "Everything 搜索窗自由调大小 + Token 查询全面加固",
            Highlights = new[]
            {
                "Everything 搜索浮窗默认扩大至 780×560，支持四边四角拖拽缩放、右下角手柄拖拉、双击标题栏或点「□」一键最大化/还原，并自动记住窗口尺寸。",
                "优化结果行排版：第一行完整展示长文件名，第二行展示目录与大小/修改时间。",
                "加固 Google Antigravity（agy usage --json）配额解析：修复 0% 配额 Proto3 字段省略导致的解析失败、新增 TSV 文本兜底、超时放宽至 25 秒、自动转发 Windows 系统代理、防并发冲突与自动重试，并在底部 Token 栏悬停提示完整报错原因。"
            }
        },
        new()
        {
            Version = "v1.4.1",
            Date = "2026-12-29",
            Title = "修复 Everything 异步回调 + 单目录原地更新",
            Highlights = new[]
            {
                "修复 Everything IPC 查询未等待异步 WM_COPYDATA 回调导致的误报超时问题，实现毫秒级实时检索与管理员权限 Error 5 精准诊断。",
                "清理历史积压的多个 Release-v* 版本文件夹，统一固定在唯一主目录 bin\\Release\\net7.0-windows\\ 原地替换更新，节省磁盘空间。"
            }
        },
        new()
        {
            Version = "v1.4.0",
            Date = "2026-12-29",
            Title = "集成 Everything 极速搜文件 & 全异步防卡死打开",
            Highlights = new[]
            {
                "原生直连本机 Everything（支持 1.4 / 1.5a），支持全局快捷键 Alt+E、悬停 🔍 按钮、右键与托盘呼出，内置分类筛选与排序。",
                "针对 Windows 打开路径易卡死痛点，提供全异步「📂 定位」「📁 仅开目录（跳过大目录高亮防卡死）」「📋 复制路径」「>_ 终端打开」四项一键操作。"
            }
        },
        new()
        {
            Version = "v1.3.1",
            Date = "2026-12-29",
            Title = "修复切换柚恩形态跳回猫娘的保存校验 Bug",
            Highlights = new[]
            {
                "修复 ConfigService.Sanitize 仍保留旧双形态白名单导致切到 youen 形态保存时被重置回 full 的问题。"
            }
        },
        new()
        {
            Version = "v1.3.0",
            Date = "2026-12-29",
            Title = "新增第三形态：🍊 柚恩不加糖（EOE）& 90+ 专属语录包",
            Highlights = new[]
            {
                "严格对照 1.0 官图重绘银白齐下巴短发 + 白/藏青/浅蓝露肩官服 Q 版全套 7 张高清透明贴图（待机、像素锁定眨眼、开心冰美式、CPU 烧干破防、连戳红温「出去！」及 2 帧拎领扑腾拖动动画）。",
                "内置 90+ 条实梗语录（严格称呼「柚恩蜜」、自称「柚恩」，马头梗保留「马头」），涵盖猜字游戏滋补大羊鞭、虚拟曹操、想了红温、2026 搞笑破防 TOP10、《柚恩圣经》全文金句与 2025 哽咽嗦面 TOP5，且支持 AI 联网同步柚恩人设。"
            }
        },
        new()
        {
            Version = "v1.2.3",
            Date = "2026-12-29",
            Title = "AI 台词原生适配 AQ./AIza 密钥 + 开机自启自动同步新版",
            Highlights = new[]
            {
                "AI 动态台词原生支持 Google AI Studio（AIza）与 Vertex AI Express（AQ.）密钥，自动走 :generateContent + x-goog-api-key 并新增一键「🧪 测试 AI 台词连接」按钮与 gemini-3.5-flash-lite 预设。",
                "修复升级新版本后开机自启仍指向旧版路径的 Bug，启动新版时自动同步更新 Windows 启动项。"
            }
        },
        new()
        {
            Version = "v1.2.2",
            Date = "2026-12-28",
            Title = "修复高 DPI 拖动漂移 + 被拎起悬空扑腾拖动动画",
            Highlights = new[]
            {
                "改用硬件光标物理像素除以窗口实时 DPI 缩放，彻底消除 125%/150%/200% 高分屏拖动漂移，并支持跨不同 DPI 多屏自动重锚定。",
                "新增被拎起后颈衣领 2 帧悬空扑腾动画与 60fps 顶部支点阻尼钟摆晃动物理。"
            }
        },
        new()
        {
            Version = "v1.2.1",
            Date = "2026-12-28",
            Title = "接入 Google Antigravity 实时订阅剩余百分比",
            Highlights = new[]
            {
                "默认支持免 API Key 静默调用本机官方 agy usage --json（0 Token 消耗），实时显示 Gemini 5h/周剩余百分比、Claude/GPT 剩余百分比及重置倒计时。"
            }
        },
        new()
        {
            Version = "v1.2.0",
            Date = "2026-12-28",
            Title = "3 套经典动漫待机演出动画",
            Highlights = new[]
            {
                "新增 JOJO 承太郎与白金猫之星欧拉连打、电锯人拉绳变身电锯猫恶魔、高达弹射轨道真实升空出击 3 套共 9 帧高清透明待机动画与右键点播。"
            }
        },
        new()
        {
            Version = "v1.1.0",
            Date = "2026-12-28",
            Title = "双形态切换 + 连戳炸毛哈气 + 底部常驻栏 + 开机自启",
            Highlights = new[]
            {
                "新增「👀 Gemini 趴桌 45° 仰望」第二形态、连续猛戳触发炸毛哈气动作与特效、桌宠下方可随时开关的实时下班倒计时与 Token 常驻栏，以及 Windows 开机自启。"
            }
        },
        new()
        {
            Version = "v1.0.0",
            Date = "2026-12-28",
            Title = "首个正式版本发布",
            Highlights = new[]
            {
                "Gemini 紫发红黄异瞳猫娘 Q 弹果冻弹簧物理桌面宠物，支持 18:00 下班倒计时、多平台 Token 查询、动漫五官变脸台词、低耗 AI 台词与系统托盘。"
            }
        }
    };
}
