using System;
using GeminiCatPet.Models;

namespace GeminiCatPet.Services;

public class WorkCountdownInfo
{
    public bool IsOffWork { get; set; }
    public bool IsWeekend { get; set; }
    public string HeadlineText { get; set; } = string.Empty;
    public string CountdownClock { get; set; } = "00:00:00";
    public string SubStatusText { get; set; } = string.Empty;
    public double ProgressRatio { get; set; }
    public string ShortSummaryForAi { get; set; } = string.Empty;
}

public static class WorkCountdownService
{
    public static TimeSpan ParseTimeOrDefault(string text, TimeSpan fallback)
    {
        if (TimeSpan.TryParse(text?.Trim(), out var parsed) &&
            parsed >= TimeSpan.Zero && parsed < TimeSpan.FromHours(24))
        {
            return parsed;
        }
        return fallback;
    }

    public static WorkCountdownInfo Compute(PetConfig config, DateTime? nowOverride = null)
    {
        DateTime now = nowOverride ?? DateTime.Now;
        TimeSpan startSpan = ParseTimeOrDefault(config.WorkStartTime, new TimeSpan(9, 0, 0));
        TimeSpan offSpan = ParseTimeOrDefault(config.OffWorkTime, new TimeSpan(18, 0, 0));

        DateTime todayStart = now.Date.Add(startSpan);
        DateTime todayOff = now.Date.Add(offSpan);
        if (todayOff <= todayStart)
        {
            todayOff = todayOff.AddDays(1);
        }

        string offLabel = $"{offSpan.Hours:D2}:{offSpan.Minutes:D2}";

        if (config.WeekendRelaxMode &&
            (now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday))
        {
            return new WorkCountdownInfo
            {
                IsOffWork = true,
                IsWeekend = true,
                HeadlineText = "今天是周末！不用上班喵",
                CountdownClock = "FREE DAY",
                SubStatusText = "尽情补番、摸鱼、吸猫吧 ✦",
                ProgressRatio = 1.0,
                ShortSummaryForAi = "今天周末不用上班"
            };
        }

        if (now >= todayOff)
        {
            TimeSpan overtime = now - todayOff;
            return new WorkCountdownInfo
            {
                IsOffWork = true,
                IsWeekend = false,
                HeadlineText = $"已到 {offLabel} 下班时间！",
                CountdownClock = $"+{FormatSpan(overtime)}",
                SubStatusText = overtime.TotalMinutes < 5
                    ? "打卡冲刺！快拎包开溜喵 🐾"
                    : $"已过下班点 {(int)overtime.TotalMinutes} 分钟，拒绝加班快回家！",
                ProgressRatio = 1.0,
                ShortSummaryForAi = $"已经过了{offLabel}下班时间{(int)overtime.TotalMinutes}分钟"
            };
        }

        TimeSpan remaining = todayOff - now;
        double totalSeconds = Math.Max(1, (todayOff - todayStart).TotalSeconds);
        double elapsedSeconds = Math.Clamp((now - todayStart).TotalSeconds, 0, totalSeconds);
        double ratio = elapsedSeconds / totalSeconds;

        string mood;
        if (now < todayStart)
        {
            mood = $"还没到 {startSpan.Hours:D2}:{startSpan.Minutes:D2} 上班点，先慢悠悠伸个懒腰喵";
        }
        else if (remaining.TotalMinutes <= 15)
        {
            mood = "最后冲刺！准备关机，三倍速撤离！";
        }
        else if (remaining.TotalMinutes <= 60)
        {
            mood = "胜利就在眼前，再坚持不到一小时喵 ✨";
        }
        else if (now.Hour is >= 11 and < 14)
        {
            mood = "午饭与午休能量补给时段，干饭第一 🍙";
        }
        else if (ratio < 0.45)
        {
            mood = "上午打工进行中，记得多喝水顺便摸鱼 💧";
        }
        else
        {
            mood = $"今日进度已完成 {ratio * 100:F0}%，下午稳住别慌 🐾";
        }

        return new WorkCountdownInfo
        {
            IsOffWork = false,
            IsWeekend = false,
            HeadlineText = $"距离 {offLabel} 下班还有",
            CountdownClock = FormatSpan(remaining),
            SubStatusText = mood,
            ProgressRatio = ratio,
            ShortSummaryForAi = $"距离{offLabel}下班还有{(int)remaining.TotalHours}小时{remaining.Minutes}分钟"
        };
    }

    private static string FormatSpan(TimeSpan span)
    {
        int totalHours = (int)span.TotalHours;
        return $"{totalHours:D2}:{span.Minutes:D2}:{span.Seconds:D2}";
    }
}
