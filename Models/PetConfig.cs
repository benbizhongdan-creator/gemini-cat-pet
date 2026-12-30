using System;
using System.Collections.Generic;

namespace GeminiCatPet.Models;

public enum PetForm
{
    FullBody,
    DeskPeek,
    Youen
}

public enum PetExpression
{
    Normal,
    Blink,
    HappySquish,
    YouenShock,
    AngryHiss,
    JojoRohan,
    JojoDio,
    GundamNewtype,
    CsmMakima,
    CsmDenjiPower
}

public enum IdleAnimationType
{
    None,
    JojoOra,
    ChainsawTransform,
    GundamLaunch
}

public enum ComicEffectType
{
    None,
    Sparkles,
    AngryHiss,
    JojoMenacing,
    GundamNewtype,
    CsmAura
}

public class PetQuote
{
    public string Text { get; set; } = string.Empty;
    public PetExpression Expression { get; set; } = PetExpression.HappySquish;
    public ComicEffectType Effect { get; set; } = ComicEffectType.Sparkles;
    public string Category { get; set; } = "猫猫日常";
    public bool IsAiGenerated { get; set; } = false;
}

public class TokenQuotaResult
{
    public bool Success { get; set; }
    public bool IsDemoMode { get; set; }
    public string ProviderDisplayName { get; set; } = "Google Antigravity";
    public string PrimaryValueText { get; set; } = "查询中...";
    public string? CompactHudText { get; set; }
    public string SecondaryDetailText { get; set; } = string.Empty;
    public double? RemainingRatio { get; set; } = null;
    public string? ErrorMessage { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

public class PetConfig
{
    // Appearance & Window
    public string CurrentForm { get; set; } = "full"; // "full" (全身猫娘) | "peek" (趴桌45°仰望大头) | "youen" (柚恩不加糖)
    public double PetScale { get; set; } = 1.0;
    public bool AlwaysOnTop { get; set; } = true;
    public bool ShowBottomHud { get; set; } = true;
    public bool ShowSystemStats { get; set; } = true;
    public bool EnableAutoStart { get; set; } = false;
    public bool EnableEverythingHotkey { get; set; } = true;
    public bool EnableClipboardHotkey { get; set; } = true;
    public double SearchWindowWidth { get; set; } = 780;
    public double SearchWindowHeight { get; set; } = 560;
    public double WindowLeft { get; set; } = -1;
    public double WindowTop { get; set; } = -1;
    public bool EnableIdleBreathing { get; set; } = true;
    public bool EnableAutoBlink { get; set; } = true;
    public bool EnableIdleAnimations { get; set; } = true;
    public int IdleAnimationIntervalSec { get; set; } = 50;
    public bool AllowIdleAnimInPeekForm { get; set; } = false;
    public int RagePokeThreshold { get; set; } = 6;
    public bool EnableHealthReminder { get; set; } = true;
    public int HealthReminderMinutes { get; set; } = 45;

    // Off-work Countdown & Half-Screen Clock-Out Reminder
    public string WorkStartTime { get; set; } = "09:00";
    public string OffWorkTime { get; set; } = "18:00";
    public bool WeekendRelaxMode { get; set; } = false;
    public bool EnableOffWorkReminder { get; set; } = true;
    public string OffWorkReminderTime { get; set; } = "18:00";
    public bool SkipReminderOnWeekend { get; set; } = true;

    // Token Balance / Quota API
    // Supported: "antigravity", "demo", "deepseek", "openrouter", "newapi", "siliconflow", "custom"
    public string TokenProvider { get; set; } = "antigravity";
    public string TokenApiBaseUrl { get; set; } = "https://api.deepseek.com";
    public string TokenApiKey { get; set; } = string.Empty;
    public string TokenUserId { get; set; } = string.Empty;
    public string CustomJsonPath { get; set; } = "data.balance";
    public string CustomUnitLabel { get; set; } = "Tokens";
    public string CustomDisplayName { get; set; } = "自定义 API";

    // Local / Demo Token Tracker
    public long LocalTotalTokens { get; set; } = 1_000_000;
    public long LocalRemainingTokens { get; set; } = 786_420;

    // Low-Token AI Dynamic Quip Generator
    public bool EnableAiQuotes { get; set; } = false;
    public string AiApiUrl { get; set; } = "https://api.deepseek.com/v1/chat/completions";
    public string AiApiKey { get; set; } = string.Empty;
    public string AiModel { get; set; } = "deepseek-chat";
    public int AiMaxTokens { get; set; } = 48;
    public long SessionAiTokensUsed { get; set; } = 0;

    // Enabled Anime & Character Packs
    public bool EnableJojoPack { get; set; } = true;
    public bool EnableGundamPack { get; set; } = true;
    public bool EnableChainsawManPack { get; set; } = true;
    public bool EnableCatDailyPack { get; set; } = true;
    public bool EnableYouenPack { get; set; } = true;
}
