using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GeminiCatPet.Services;

public sealed class FormulaPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Icon { get; set; } = "📐";
    public string Name { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public string Expression { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public Dictionary<string, string> ParamLabels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> DefaultValues { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string ChipLabel => string.IsNullOrWhiteSpace(Icon) ? Name : $"{Icon} {Name}";
    public string UsageHint
    {
        get
        {
            var vars = MathEvaluator.ExtractVariables(Expression);
            string argSample = vars.Count == 0
                ? string.Empty
                : " " + string.Join(" ", vars.Select(v => DefaultValues.TryGetValue(v, out var dv) && !string.IsNullOrWhiteSpace(dv) ? dv : "10"));
            string trigger = !string.IsNullOrWhiteSpace(Key) ? Key : Name;
            return $"={trigger}{argSample}";
        }
    }
}

/// <summary>
/// Manages built-in & user-defined reusable formula presets persisted to formulas.json.
/// Supports both interactive parameter cards and 0ms inline shorthand in Alt+E (e.g. "=tax 1000 13" or "=折后价 299 8.5").
/// </summary>
public sealed class FormulaPresetService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _storagePath;
    private readonly List<FormulaPreset> _presets = new();

    public event Action? PresetsChanged;

    public FormulaPresetService(string configFilePath)
    {
        string dir = Path.GetDirectoryName(configFilePath) ?? AppContext.BaseDirectory;
        _storagePath = Path.Combine(dir, "formulas.json");
        LoadFromDisk();
    }

    public IReadOnlyList<FormulaPreset> GetAll() => _presets.ToList();

    public static List<FormulaPreset> CreateDefaultPresets() => new()
    {
        new FormulaPreset
        {
            Id = "builtin_tax",
            Icon = "💰",
            Name = "含税价",
            Key = "tax",
            Expression = "x * (1 + r%)",
            Description = "未税金额 × (1 + 税率%)",
            ParamLabels = new(StringComparer.OrdinalIgnoreCase) { ["x"] = "未税金额", ["r"] = "税率(%)" },
            DefaultValues = new(StringComparer.OrdinalIgnoreCase) { ["x"] = "1000", ["r"] = "13" }
        },
        new FormulaPreset
        {
            Id = "builtin_notax",
            Icon = "🧾",
            Name = "倒算未税",
            Key = "notax",
            Expression = "x / (1 + r%)",
            Description = "含税总价 ÷ (1 + 税率%)",
            ParamLabels = new(StringComparer.OrdinalIgnoreCase) { ["x"] = "含税金额", ["r"] = "税率(%)" },
            DefaultValues = new(StringComparer.OrdinalIgnoreCase) { ["x"] = "1130", ["r"] = "13" }
        },
        new FormulaPreset
        {
            Id = "builtin_disc",
            Icon = "🏷️",
            Name = "折后价",
            Key = "disc",
            Expression = "x * d / 10",
            Description = "原价 × 折扣(如 8.5 折) ÷ 10",
            ParamLabels = new(StringComparer.OrdinalIgnoreCase) { ["x"] = "原价", ["d"] = "几折(0-10)" },
            DefaultValues = new(StringComparer.OrdinalIgnoreCase) { ["x"] = "299", ["d"] = "8.5" }
        },
        new FormulaPreset
        {
            Id = "builtin_chg",
            Icon = "📈",
            Name = "涨跌幅%",
            Key = "chg",
            Expression = "(b - a) / a * 100",
            Description = "(新值 - 旧值) ÷ 旧值 × 100",
            ParamLabels = new(StringComparer.OrdinalIgnoreCase) { ["a"] = "原值", ["b"] = "现值" },
            DefaultValues = new(StringComparer.OrdinalIgnoreCase) { ["a"] = "100", ["b"] = "125" }
        },
        new FormulaPreset
        {
            Id = "builtin_wage",
            Icon = "⏰",
            Name = "时薪换算",
            Key = "wage",
            Expression = "m / (d * h)",
            Description = "月薪 ÷ (月工作天数 × 日工时)",
            ParamLabels = new(StringComparer.OrdinalIgnoreCase) { ["m"] = "月薪", ["d"] = "工作天数", ["h"] = "日工时" },
            DefaultValues = new(StringComparer.OrdinalIgnoreCase) { ["m"] = "10000", ["d"] = "21.75", ["h"] = "8" }
        },
        new FormulaPreset
        {
            Id = "builtin_hyp",
            Icon = "📐",
            Name = "勾股斜边",
            Key = "hyp",
            Expression = "sqrt(a^2 + b^2)",
            Description = "直角三角形斜边 / 屏幕对角线",
            ParamLabels = new(StringComparer.OrdinalIgnoreCase) { ["a"] = "边长 a", ["b"] = "边长 b" },
            DefaultValues = new(StringComparer.OrdinalIgnoreCase) { ["a"] = "3", ["b"] = "4" }
        },
        new FormulaPreset
        {
            Id = "builtin_bmi",
            Icon = "⚖️",
            Name = "BMI指数",
            Key = "bmi",
            Expression = "w / (h / 100)^2",
            Description = "体重(kg) ÷ 身高(m)²",
            ParamLabels = new(StringComparer.OrdinalIgnoreCase) { ["w"] = "体重(kg)", ["h"] = "身高(cm)" },
            DefaultValues = new(StringComparer.OrdinalIgnoreCase) { ["w"] = "65", ["h"] = "175" }
        }
    };

    /// <summary>
    /// Evaluates inline shorthand typed in Alt+E, e.g. "=tax 1000 13", "=含税价 1000,13", or "=disc 299 8.5".
    /// </summary>
    public bool TryEvaluateInlineCommand(string? rawInput, out MathEvalResult result, out FormulaPreset? matchedPreset)
    {
        result = new MathEvalResult();
        matchedPreset = null;
        if (string.IsNullOrWhiteSpace(rawInput)) return false;

        string trimmed = rawInput.Trim();
        if (!trimmed.StartsWith("=") && !trimmed.StartsWith("＝")) return false;
        string body = trimmed[1..].Trim();
        if (string.IsNullOrWhiteSpace(body)) return false;

        string[] tokens = body.Split(new[] { ' ', '\t', ',', '，', '；', ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return false;

        string keyOrName = tokens[0].Trim();
        var preset = _presets.FirstOrDefault(p =>
            (!string.IsNullOrWhiteSpace(p.Key) && string.Equals(p.Key, keyOrName, StringComparison.OrdinalIgnoreCase)) ||
            string.Equals(p.Name, keyOrName, StringComparison.OrdinalIgnoreCase));
        if (preset == null) return false;

        matchedPreset = preset;
        var vars = MathEvaluator.ExtractVariables(preset.Expression);
        var bindings = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        if (vars.Count == 0)
        {
            return EvaluatePreset(preset, bindings, out result, out _);
        }

        // Require at least 1 explicit parameter if user typed "=tax 1000" (remaining params fall back to defaults if present)
        if (tokens.Length - 1 < 1) return false;

        for (int i = 0; i < vars.Count; i++)
        {
            string varName = vars[i];
            if (i + 1 < tokens.Length)
            {
                string rawVal = tokens[i + 1].Trim().TrimEnd('%', '％');
                if (!double.TryParse(rawVal, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                    return false;
                bindings[varName] = parsed;
            }
            else if (preset.DefaultValues.TryGetValue(varName, out string? defStr) &&
                     double.TryParse(defStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double defVal))
            {
                bindings[varName] = defVal;
            }
            else
            {
                return false;
            }
        }

        return EvaluatePreset(preset, bindings, out result, out _);
    }

    public static bool EvaluatePreset(
        FormulaPreset preset,
        IReadOnlyDictionary<string, double> values,
        out MathEvalResult result,
        out string substitutedExpr)
    {
        substitutedExpr = MathEvaluator.SubstitutePreview(preset.Expression, values);
        string title = $"{preset.ChipLabel}";
        if (MathEvaluator.TryEvaluate("=" + preset.Expression, values, out var eval, formulaTitle: title))
        {
            result = new MathEvalResult
            {
                Success = true,
                NormalizedExpr = substitutedExpr,
                DisplayValue = eval.DisplayValue,
                CopyValue = eval.CopyValue,
                FormulaTitle = title
            };
            return true;
        }
        result = new MathEvalResult();
        return false;
    }

    public (bool ok, string message, FormulaPreset? saved) AddCustomPreset(
        string name,
        string key,
        string expression,
        string description,
        string icon = "📐")
    {
        string cleanName = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanName))
            return (false, "请填写公式名称（例如：快递运费、毛利率）。", null);

        string cleanExpr = MathEvaluator.NormalizeSymbols(expression ?? string.Empty);
        if (cleanExpr.StartsWith("=")) cleanExpr = cleanExpr[1..].Trim();

        if (!MathEvaluator.ValidateFormula(cleanExpr, out var vars, out string err))
            return (false, err, null);

        string cleanKey = (key ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(cleanKey))
        {
            cleanKey = cleanKey.TrimStart('=', '＝').Replace(" ", "");
        }

        var preset = new FormulaPreset
        {
            Id = "custom_" + Guid.NewGuid().ToString("N")[..8],
            Icon = string.IsNullOrWhiteSpace(icon) ? "📐" : icon.Trim(),
            Name = cleanName,
            Key = cleanKey,
            Expression = cleanExpr,
            Description = string.IsNullOrWhiteSpace(description)
                ? (vars.Count > 0 ? $"参数：{string.Join(", ", vars)}" : "无参数固定算式")
                : description.Trim()
        };

        foreach (string v in vars)
        {
            preset.ParamLabels[v] = v;
            preset.DefaultValues[v] = "10";
        }

        _presets.Insert(0, preset);
        SaveToDisk();
        PresetsChanged?.Invoke();
        return (true, $"已保存快捷公式「{preset.ChipLabel}」", preset);
    }

    public bool DeletePreset(string id)
    {
        if (_presets.RemoveAll(p => p.Id == id) > 0)
        {
            SaveToDisk();
            PresetsChanged?.Invoke();
            return true;
        }
        return false;
    }

    public void RestoreMissingDefaults()
    {
        var defaults = CreateDefaultPresets();
        var existingIds = new HashSet<string>(_presets.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
        bool added = false;
        foreach (var d in defaults)
        {
            if (!existingIds.Contains(d.Id))
            {
                _presets.Add(d);
                added = true;
            }
        }
        if (added)
        {
            SaveToDisk();
            PresetsChanged?.Invoke();
        }
    }

    private void LoadFromDisk()
    {
        try
        {
            if (File.Exists(_storagePath))
            {
                string json = File.ReadAllText(_storagePath);
                var loaded = JsonSerializer.Deserialize<List<FormulaPreset>>(json, JsonOptions);
                if (loaded != null && loaded.Count > 0)
                {
                    _presets.Clear();
                    foreach (var p in loaded.Where(p => !string.IsNullOrWhiteSpace(p.Name) && !string.IsNullOrWhiteSpace(p.Expression)))
                    {
                        p.ParamLabels = p.ParamLabels != null
                            ? new Dictionary<string, string>(p.ParamLabels, StringComparer.OrdinalIgnoreCase)
                            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        p.DefaultValues = p.DefaultValues != null
                            ? new Dictionary<string, string>(p.DefaultValues, StringComparer.OrdinalIgnoreCase)
                            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        _presets.Add(p);
                    }
                    if (_presets.Count > 0) return;
                }
            }
        }
        catch
        {
            // Fall through to defaults
        }

        _presets.Clear();
        _presets.AddRange(CreateDefaultPresets());
        SaveToDisk();
    }

    private void SaveToDisk()
    {
        try
        {
            string json = JsonSerializer.Serialize(_presets, JsonOptions);
            File.WriteAllText(_storagePath, json);
        }
        catch
        {
            // Ignore transient IO failures
        }
    }
}
