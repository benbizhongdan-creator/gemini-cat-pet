using System;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using GeminiCatPet.Models;

namespace GeminiCatPet.Services;

public class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public string ConfigPath { get; }

    public ConfigService()
    {
        string baseDir = AppContext.BaseDirectory;
        string candidate = Path.Combine(baseDir, "config.json");
        try
        {
            // Verify write permission in app directory, fallback to %AppData%
            string probe = Path.Combine(baseDir, ".write_probe");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            ConfigPath = candidate;
        }
        catch
        {
            string appData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "GeminiCatPet");
            Directory.CreateDirectory(appData);
            ConfigPath = Path.Combine(appData, "config.json");
        }
    }

    public PetConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                string json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<PetConfig>(json, JsonOptions);
                if (cfg != null)
                {
                    Sanitize(cfg);
                    return cfg;
                }
            }
        }
        catch
        {
            // Fall through to default config
        }

        var defaultCfg = new PetConfig();
        Save(defaultCfg);
        return defaultCfg;
    }

    public void Save(PetConfig config)
    {
        try
        {
            Sanitize(config);
            string json = JsonSerializer.Serialize(config, JsonOptions);
            File.WriteAllText(ConfigPath, json);
        }
        catch
        {
            // Ignore transient IO failures on exit
        }
    }

    private static void Sanitize(PetConfig cfg)
    {
        cfg.PetScale = Math.Clamp(cfg.PetScale, 0.55, 1.8);
        cfg.AiMaxTokens = Math.Clamp(cfg.AiMaxTokens, 32, 256);
        if (cfg.LocalTotalTokens < 1) cfg.LocalTotalTokens = 1_000_000;
        if (cfg.LocalRemainingTokens < 0) cfg.LocalRemainingTokens = 0;
        if (string.IsNullOrWhiteSpace(cfg.OffWorkTime)) cfg.OffWorkTime = "18:00";
        if (string.IsNullOrWhiteSpace(cfg.OffWorkReminderTime)) cfg.OffWorkReminderTime = cfg.OffWorkTime;
        if (string.IsNullOrWhiteSpace(cfg.WorkStartTime)) cfg.WorkStartTime = "09:00";
        if (string.IsNullOrWhiteSpace(cfg.TokenProvider)) cfg.TokenProvider = "antigravity";
        cfg.CurrentForm = (cfg.CurrentForm ?? "full").Trim().ToLowerInvariant() switch
        {
            "peek" => "peek",
            "youen" => "youen",
            _ => "full"
        };
        cfg.RagePokeThreshold = Math.Clamp(cfg.RagePokeThreshold, 3, 20);
        cfg.IdleAnimationIntervalSec = Math.Clamp(cfg.IdleAnimationIntervalSec, 15, 600);
        cfg.HealthReminderMinutes = Math.Clamp(cfg.HealthReminderMinutes, 10, 240);
        cfg.SearchWindowWidth = cfg.SearchWindowWidth > 100 ? Math.Clamp(cfg.SearchWindowWidth, 540, 2400) : 780;
        cfg.SearchWindowHeight = cfg.SearchWindowHeight > 100 ? Math.Clamp(cfg.SearchWindowHeight, 380, 1600) : 560;
    }
}
