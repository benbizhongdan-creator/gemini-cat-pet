using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GeminiCatPet.Models;

namespace GeminiCatPet.Services;

public class TokenQuotaService
{
    private readonly HttpClient _http;

    public TokenQuotaService()
    {
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("GeminiCatPet/1.0");
    }

    public async Task<TokenQuotaResult> QueryAsync(PetConfig config)
    {
        string provider = (config.TokenProvider ?? "antigravity").Trim().ToLowerInvariant();
        if (provider == "antigravity")
        {
            return await QueryAntigravityCliAsync();
        }
        if (provider == "demo" || (string.IsNullOrWhiteSpace(config.TokenApiKey) && provider != "custom"))
        {
            return BuildLocalDemoResult(config, missingKeyHint: provider != "demo");
        }

        try
        {
            return provider switch
            {
                "deepseek" => await QueryDeepSeekAsync(config),
                "openrouter" => await QueryOpenRouterAsync(config),
                "newapi" => await QueryNewApiAsync(config),
                "siliconflow" => await QuerySiliconFlowAsync(config),
                "custom" => await QueryCustomAsync(config),
                _ => BuildLocalDemoResult(config, missingKeyHint: false)
            };
        }
        catch (TaskCanceledException)
        {
            return ErrorResult(GetProviderLabel(provider), "请求超时（8秒），请检查网络或代理设置");
        }
        catch (HttpRequestException ex)
        {
            return ErrorResult(GetProviderLabel(provider), $"网络连接失败：{ex.Message}");
        }
        catch (Exception ex)
        {
            return ErrorResult(GetProviderLabel(provider), $"解析失败：{ex.Message}");
        }
    }

    private static string? ResolveAgyExecutable()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] candidates =
        {
            Path.Combine(localAppData, "agy", "bin", "agy.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agy", "bin", "agy.exe"),
        };
        foreach (string c in candidates)
        {
            if (File.Exists(c)) return c;
        }
        return "agy";
    }

    private async Task<TokenQuotaResult> QueryAntigravityCliAsync()
    {
        string? agyExe = ResolveAgyExecutable();
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = agyExe ?? "agy",
                Arguments = "usage --json",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null)
            {
                return ErrorResult("Google Antigravity", "无法启动 agy.exe，请确认已安装官方 agy CLI");
            }

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            Task<string> outTask = proc.StandardOutput.ReadToEndAsync(cts.Token);
            Task<string> errTask = proc.StandardError.ReadToEndAsync(cts.Token);
            await proc.WaitForExitAsync(cts.Token);

            string stdout = (await outTask).Trim();
            string stderr = (await errTask).Trim();

            if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(stdout))
            {
                string hint = !string.IsNullOrWhiteSpace(stderr)
                    ? Truncate(stderr, 90)
                    : "请先在 PowerShell 运行 agy 登录 Google 账号";
                return ErrorResult("Google Antigravity", $"agy 返回异常：{hint}");
            }

            // Locate JSON object in stdout (skip any non-JSON prefix lines if present)
            int jStart = stdout.IndexOf('{');
            int jEnd = stdout.LastIndexOf('}');
            if (jStart < 0 || jEnd <= jStart)
            {
                return ErrorResult("Google Antigravity", "agy 输出中未找到 JSON 数据");
            }

            return ParseAntigravityUsageJson(stdout[jStart..(jEnd + 1)]);
        }
        catch (OperationCanceledException)
        {
            return ErrorResult("Google Antigravity", "调用 agy usage 超时（12秒），请检查网络或代理");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return ErrorResult("Google Antigravity", "未找到 agy.exe，请先安装 Antigravity CLI 并登录");
        }
        catch (Exception ex)
        {
            return ErrorResult("Google Antigravity", $"查询失败：{ex.Message}");
        }
    }

    public static TokenQuotaResult ParseAntigravityUsageJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("status", out var stEl) &&
            !string.Equals(stEl.GetString(), "SUCCESS", StringComparison.OrdinalIgnoreCase))
        {
            string err = root.TryGetProperty("error", out var eEl) ? (eEl.ToString() ?? "未知错误") : "状态非 SUCCESS";
            return ErrorResult("Google Antigravity", err);
        }

        double? gem5h = null, gemWeekly = null, tp5h = null, tpWeekly = null;
        string? gem5hReset = null, gemWeeklyReset = null, tp5hReset = null, tpWeeklyReset = null;

        if (root.TryGetProperty("command", out var cmd) &&
            cmd.TryGetProperty("data", out var data) &&
            data.TryGetProperty("groups", out var groups) &&
            groups.ValueKind == JsonValueKind.Array)
        {
            foreach (var grp in groups.EnumerateArray())
            {
                string gName = grp.TryGetProperty("name", out var gn) ? (gn.GetString() ?? "") : "";
                bool isGemini = gName.Contains("Gemini", StringComparison.OrdinalIgnoreCase);

                if (!grp.TryGetProperty("buckets", out var buckets) || buckets.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var b in buckets.EnumerateArray())
                {
                    string id = b.TryGetProperty("id", out var idEl) ? (idEl.GetString() ?? "") : "";
                    string win = b.TryGetProperty("window", out var wEl) ? (wEl.GetString() ?? "") : "";
                    double? frac = TryGetDouble(b, "remaining_fraction");
                    string? resetIso = b.TryGetProperty("reset_time", out var rEl) ? rEl.GetString() : null;
                    if (!frac.HasValue) continue;

                    bool is5h = win.Equals("5h", StringComparison.OrdinalIgnoreCase) || id.Contains("5h", StringComparison.OrdinalIgnoreCase);
                    bool isWeekly = win.Equals("weekly", StringComparison.OrdinalIgnoreCase) || id.Contains("weekly", StringComparison.OrdinalIgnoreCase);

                    if (isGemini || id.StartsWith("gemini", StringComparison.OrdinalIgnoreCase))
                    {
                        if (is5h) { gem5h = frac; gem5hReset = resetIso; }
                        else if (isWeekly) { gemWeekly = frac; gemWeeklyReset = resetIso; }
                    }
                    else
                    {
                        if (is5h) { tp5h = frac; tp5hReset = resetIso; }
                        else if (isWeekly) { tpWeekly = frac; tpWeeklyReset = resetIso; }
                    }
                }
            }
        }

        // Format crisp primary & compact HUD readouts!
        string primary;
        string compactHud;
        double? ratio;

        if (gem5h.HasValue && gemWeekly.HasValue)
        {
            int p5 = (int)Math.Round(gem5h.Value * 100);
            int pw = (int)Math.Round(gemWeekly.Value * 100);
            primary = $"5h 剩余 {p5}% · 周 {pw}%";
            compactHud = $"5h {p5}% · 周 {pw}%";
            ratio = Math.Clamp(gem5h.Value, 0, 1);
        }
        else if (gem5h.HasValue)
        {
            int p5 = (int)Math.Round(gem5h.Value * 100);
            primary = $"Gemini 5h 剩余 {p5}%";
            compactHud = $"5h {p5}%";
            ratio = Math.Clamp(gem5h.Value, 0, 1);
        }
        else if (gemWeekly.HasValue)
        {
            int pw = (int)Math.Round(gemWeekly.Value * 100);
            primary = $"Gemini 周剩余 {pw}%";
            compactHud = $"周 {pw}%";
            ratio = Math.Clamp(gemWeekly.Value, 0, 1);
        }
        else
        {
            return ErrorResult("Google Antigravity", "未能从 agy usage 中解析到 Gemini 配额数据");
        }

        var lines = new List<string>();
        if (gem5h.HasValue)
            lines.Add($"Gemini 5h：{(int)Math.Round(gem5h.Value * 100)}%{FormatResetSuffix(gem5hReset)}");
        if (gemWeekly.HasValue)
            lines.Add($"Gemini 周额度：{(int)Math.Round(gemWeekly.Value * 100)}%{FormatResetSuffix(gemWeeklyReset)}");
        if (tp5h.HasValue || tpWeekly.HasValue)
        {
            string s5 = tp5h.HasValue ? $"5h {(int)Math.Round(tp5h.Value * 100)}%" : "";
            string sw = tpWeekly.HasValue ? $"周 {(int)Math.Round(tpWeekly.Value * 100)}%{FormatResetSuffix(tpWeeklyReset)}" : "";
            string joined = string.Join(" · ", new[] { s5, sw }.Where(x => !string.IsNullOrEmpty(x)));
            lines.Add($"Claude/GPT：{joined}");
        }

        return new TokenQuotaResult
        {
            Success = true,
            IsDemoMode = false,
            ProviderDisplayName = "Google Antigravity",
            PrimaryValueText = primary,
            CompactHudText = compactHud,
            SecondaryDetailText = string.Join("\n", lines),
            RemainingRatio = ratio,
            UpdatedAt = DateTime.Now
        };
    }

    private static string FormatResetSuffix(string? isoUtc)
    {
        if (string.IsNullOrWhiteSpace(isoUtc)) return "";
        if (!DateTimeOffset.TryParse(isoUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var resetAt))
            return "";
        TimeSpan diff = resetAt - DateTimeOffset.UtcNow;
        if (diff <= TimeSpan.Zero) return "（即将重置）";
        if (diff.TotalDays >= 1)
            return $"（{(int)diff.TotalDays}天{diff.Hours}h后重置）";
        if (diff.TotalHours >= 1)
            return $"（{(int)diff.TotalHours}h{diff.Minutes}m后重置）";
        return $"（{Math.Max(1, diff.Minutes)}m后重置）";
    }

    public static TokenQuotaResult BuildLocalDemoResult(PetConfig config, bool missingKeyHint = false)
    {
        long total = Math.Max(1, config.LocalTotalTokens);
        long rem = Math.Clamp(config.LocalRemainingTokens, 0, total);
        long used = total - rem;
        double ratio = (double)rem / total;

        string note = missingKeyHint
            ? "未填写 API Key · 暂以本地演示额度展示（点「配置」填入 Key）"
            : $"总额 {total:N0} · 已用 {used:N0}（演示/本地模式）";

        return new TokenQuotaResult
        {
            Success = true,
            IsDemoMode = true,
            ProviderDisplayName = missingKeyHint ? $"{GetProviderLabel(config.TokenProvider)} (未配置Key)" : "本地 / 演示额度",
            PrimaryValueText = $"{rem:N0} Tokens",
            SecondaryDetailText = note,
            RemainingRatio = ratio,
            UpdatedAt = DateTime.Now
        };
    }

    private async Task<TokenQuotaResult> QueryDeepSeekAsync(PetConfig config)
    {
        string baseUrl = string.IsNullOrWhiteSpace(config.TokenApiBaseUrl)
            ? "https://api.deepseek.com"
            : config.TokenApiBaseUrl.TrimEnd('/');
        string url = baseUrl.EndsWith("/user/balance", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/user/balance";

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.TokenApiKey.Trim());
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var resp = await _http.SendAsync(req);
        string body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            return ErrorResult("DeepSeek", $"HTTP {(int)resp.StatusCode}：{Truncate(body, 90)}");
        }

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        if (root.TryGetProperty("balance_infos", out var infos) &&
            infos.ValueKind == JsonValueKind.Array &&
            infos.GetArrayLength() > 0)
        {
            var info = infos[0];
            string currency = info.TryGetProperty("currency", out var cur) ? (cur.GetString() ?? "CNY") : "CNY";
            string totalBal = info.TryGetProperty("total_balance", out var tb) ? (tb.ToString() ?? "0") : "0";
            string granted = info.TryGetProperty("granted_balance", out var gb) ? (gb.ToString() ?? "0") : "0";
            string topped = info.TryGetProperty("topped_up_balance", out var top) ? (top.ToString() ?? "0") : "0";
            string sym = currency == "CNY" ? "¥" : (currency == "USD" ? "$" : "");
            bool avail = !root.TryGetProperty("is_available", out var av) || av.GetBoolean();

            return new TokenQuotaResult
            {
                Success = true,
                ProviderDisplayName = "DeepSeek API",
                PrimaryValueText = $"{sym}{totalBal} {currency}",
                SecondaryDetailText = $"{(avail ? "状态正常" : "余额不足")} · 充值 {sym}{topped} · 赠送 {sym}{granted}",
                RemainingRatio = null,
                UpdatedAt = DateTime.Now
            };
        }

        return ErrorResult("DeepSeek", "返回数据中未找到 balance_infos 字段");
    }

    private async Task<TokenQuotaResult> QueryOpenRouterAsync(PetConfig config)
    {
        string baseUrl = string.IsNullOrWhiteSpace(config.TokenApiBaseUrl)
            ? "https://openrouter.ai/api/v1"
            : config.TokenApiBaseUrl.TrimEnd('/');

        string creditsUrl = baseUrl.EndsWith("/credits", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/credits";

        using var req = new HttpRequestMessage(HttpMethod.Get, creditsUrl);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.TokenApiKey.Trim());
        using var resp = await _http.SendAsync(req);
        string body = await resp.Content.ReadAsStringAsync();

        if (resp.IsSuccessStatusCode)
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("data", out var data))
            {
                double total = TryGetDouble(data, "total_credits") ?? 0;
                double usage = TryGetDouble(data, "total_usage") ?? 0;
                double remain = Math.Max(0, total - usage);
                double? ratio = total > 0 ? Math.Clamp(remain / total, 0, 1) : null;

                return new TokenQuotaResult
                {
                    Success = true,
                    ProviderDisplayName = "OpenRouter",
                    PrimaryValueText = $"${remain:F4} USD",
                    SecondaryDetailText = $"总充值 ${total:F2} · 已消耗 ${usage:F4}",
                    RemainingRatio = ratio,
                    UpdatedAt = DateTime.Now
                };
            }
        }

        // Fallback to /auth/key for API keys restricted from /credits
        string keyUrl = $"{baseUrl}/auth/key";
        using var req2 = new HttpRequestMessage(HttpMethod.Get, keyUrl);
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.TokenApiKey.Trim());
        using var resp2 = await _http.SendAsync(req2);
        string body2 = await resp2.Content.ReadAsStringAsync();
        if (!resp2.IsSuccessStatusCode)
        {
            return ErrorResult("OpenRouter", $"HTTP {(int)resp2.StatusCode}：{Truncate(body2, 90)}");
        }

        using var doc2 = JsonDocument.Parse(body2);
        if (doc2.RootElement.TryGetProperty("data", out var d2))
        {
            double? limit = TryGetDouble(d2, "limit");
            double? remaining = TryGetDouble(d2, "limit_remaining");
            double usage = TryGetDouble(d2, "usage") ?? 0;
            if (limit.HasValue && remaining.HasValue)
            {
                return new TokenQuotaResult
                {
                    Success = true,
                    ProviderDisplayName = "OpenRouter Key",
                    PrimaryValueText = $"${remaining.Value:F4} USD",
                    SecondaryDetailText = $"Key限额 ${limit.Value:F2} · 已用 ${usage:F4}",
                    RemainingRatio = limit.Value > 0 ? Math.Clamp(remaining.Value / limit.Value, 0, 1) : null,
                    UpdatedAt = DateTime.Now
                };
            }
            return new TokenQuotaResult
            {
                Success = true,
                ProviderDisplayName = "OpenRouter Key",
                PrimaryValueText = $"已用 ${usage:F4}",
                SecondaryDetailText = "此 Key 未设置限额上限",
                RemainingRatio = null,
                UpdatedAt = DateTime.Now
            };
        }

        return ErrorResult("OpenRouter", "未能解析 OpenRouter 额度字段");
    }

    private async Task<TokenQuotaResult> QueryNewApiAsync(PetConfig config)
    {
        string baseUrl = string.IsNullOrWhiteSpace(config.TokenApiBaseUrl)
            ? "https://api.example.com"
            : config.TokenApiBaseUrl.TrimEnd('/');
        if (baseUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            baseUrl = baseUrl[..^3];
        }

        // Mode 1: System Access Token + New-Api-User header (/api/user/self)
        if (!string.IsNullOrWhiteSpace(config.TokenUserId))
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/api/user/self");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.TokenApiKey.Trim());
            req.Headers.Add("New-Api-User", config.TokenUserId.Trim());
            using var resp = await _http.SendAsync(req);
            string body = await resp.Content.ReadAsStringAsync();
            if (resp.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("data", out var data))
                {
                    double quota = TryGetDouble(data, "quota") ?? 0;
                    double used = TryGetDouble(data, "used_quota") ?? 0;
                    double total = quota + used;
                    double usd = quota / 500_000.0;
                    double usedUsd = used / 500_000.0;
                    return new TokenQuotaResult
                    {
                        Success = true,
                        ProviderDisplayName = "OneAPI / NewAPI",
                        PrimaryValueText = $"${usd:F2} ({quota:N0} 额度)",
                        SecondaryDetailText = $"已用 ${usedUsd:F2} · 剩余占比 {(total > 0 ? quota / total * 100 : 100):F1}%",
                        RemainingRatio = total > 0 ? Math.Clamp(quota / total, 0, 1) : 1.0,
                        UpdatedAt = DateTime.Now
                    };
                }
            }
        }

        // Mode 2: Standard API Key (/v1/dashboard/billing/subscription + usage)
        using var subReq = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/v1/dashboard/billing/subscription");
        subReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.TokenApiKey.Trim());
        using var subResp = await _http.SendAsync(subReq);
        string subBody = await subResp.Content.ReadAsStringAsync();
        if (!subResp.IsSuccessStatusCode)
        {
            return ErrorResult("OneAPI / NewAPI", $"HTTP {(int)subResp.StatusCode}：请确认中转站地址或填写 User ID");
        }

        using var subDoc = JsonDocument.Parse(subBody);
        double hardLimit = TryGetDouble(subDoc.RootElement, "hard_limit_usd")
            ?? TryGetDouble(subDoc.RootElement, "soft_limit_usd")
            ?? 0;

        string startDate = DateTime.Now.AddDays(-99).ToString("yyyy-MM-dd");
        string endDate = DateTime.Now.AddDays(1).ToString("yyyy-MM-dd");
        double usedUsdBilling = 0;
        using var useReq = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/v1/dashboard/billing/usage?start_date={startDate}&end_date={endDate}");
        useReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.TokenApiKey.Trim());
        using var useResp = await _http.SendAsync(useReq);
        if (useResp.IsSuccessStatusCode)
        {
            string useBody = await useResp.Content.ReadAsStringAsync();
            using var useDoc = JsonDocument.Parse(useBody);
            double? totalUsageCents = TryGetDouble(useDoc.RootElement, "total_usage");
            if (totalUsageCents.HasValue)
            {
                usedUsdBilling = totalUsageCents.Value / 100.0;
            }
        }

        double remainUsd = Math.Max(0, hardLimit - usedUsdBilling);
        double? remainRatio = hardLimit > 0 ? Math.Clamp(remainUsd / hardLimit, 0, 1) : null;
        return new TokenQuotaResult
        {
            Success = true,
            ProviderDisplayName = "OneAPI / NewAPI",
            PrimaryValueText = $"${remainUsd:F3} USD",
            SecondaryDetailText = $"总额度 ${hardLimit:F2} · 近百日已用 ${usedUsdBilling:F3}",
            RemainingRatio = remainRatio,
            UpdatedAt = DateTime.Now
        };
    }

    private async Task<TokenQuotaResult> QuerySiliconFlowAsync(PetConfig config)
    {
        string baseUrl = string.IsNullOrWhiteSpace(config.TokenApiBaseUrl)
            ? "https://api.siliconflow.cn"
            : config.TokenApiBaseUrl.TrimEnd('/');
        string url = baseUrl.EndsWith("/user/info", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/v1/user/info";

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.TokenApiKey.Trim());
        using var resp = await _http.SendAsync(req);
        string body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            return ErrorResult("SiliconFlow", $"HTTP {(int)resp.StatusCode}：{Truncate(body, 90)}");
        }

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("data", out var data))
        {
            string total = data.TryGetProperty("totalBalance", out var tb) ? tb.ToString() : "0";
            string charge = data.TryGetProperty("chargeBalance", out var cb) ? cb.ToString() : "0";
            string gift = data.TryGetProperty("balance", out var gb) ? gb.ToString() : "0";
            return new TokenQuotaResult
            {
                Success = true,
                ProviderDisplayName = "SiliconFlow",
                PrimaryValueText = $"¥{total} CNY",
                SecondaryDetailText = $"充值 ¥{charge} · 赠送 ¥{gift}",
                RemainingRatio = null,
                UpdatedAt = DateTime.Now
            };
        }

        return ErrorResult("SiliconFlow", "返回数据中未找到 data.totalBalance");
    }

    private async Task<TokenQuotaResult> QueryCustomAsync(PetConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.TokenApiBaseUrl))
        {
            return ErrorResult(config.CustomDisplayName, "请先在设置中填写自定义接口 URL");
        }

        using var req = new HttpRequestMessage(HttpMethod.Get, config.TokenApiBaseUrl.Trim());
        if (!string.IsNullOrWhiteSpace(config.TokenApiKey))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.TokenApiKey.Trim());
        }

        using var resp = await _http.SendAsync(req);
        string body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            return ErrorResult(config.CustomDisplayName, $"HTTP {(int)resp.StatusCode}：{Truncate(body, 90)}");
        }

        using var doc = JsonDocument.Parse(body);
        if (TryExtractJsonPath(doc.RootElement, config.CustomJsonPath, out var val))
        {
            string unit = string.IsNullOrWhiteSpace(config.CustomUnitLabel) ? "" : $" {config.CustomUnitLabel.Trim()}";
            string formatted = val.ValueKind == JsonValueKind.Number && val.TryGetDouble(out double num)
                ? (Math.Abs(num - Math.Round(num)) < 0.0001 ? $"{num:N0}" : $"{num:N2}")
                : val.ToString();

            return new TokenQuotaResult
            {
                Success = true,
                ProviderDisplayName = string.IsNullOrWhiteSpace(config.CustomDisplayName) ? "自定义接口" : config.CustomDisplayName,
                PrimaryValueText = $"{formatted}{unit}",
                SecondaryDetailText = $"提取路径：{config.CustomJsonPath}",
                RemainingRatio = null,
                UpdatedAt = DateTime.Now
            };
        }

        return ErrorResult(config.CustomDisplayName, $"未找到 JSON 路径：{config.CustomJsonPath}");
    }

    private static bool TryExtractJsonPath(JsonElement root, string path, out JsonElement result)
    {
        result = root;
        if (string.IsNullOrWhiteSpace(path)) return true;

        string[] parts = path.Split('.', StringSplitOptions.RemoveEmptyEntries);
        JsonElement cur = root;
        foreach (string rawPart in parts)
        {
            string part = rawPart.Trim();
            int bracket = part.IndexOf('[');
            if (bracket >= 0)
            {
                string prop = part[..bracket];
                if (!string.IsNullOrEmpty(prop))
                {
                    if (cur.ValueKind != JsonValueKind.Object || !cur.TryGetProperty(prop, out cur))
                        return false;
                }
                int close = part.IndexOf(']', bracket);
                if (close < 0 || !int.TryParse(part[(bracket + 1)..close], out int index))
                    return false;
                if (cur.ValueKind != JsonValueKind.Array || index < 0 || index >= cur.GetArrayLength())
                    return false;
                cur = cur[index];
            }
            else
            {
                if (cur.ValueKind != JsonValueKind.Object || !cur.TryGetProperty(part, out cur))
                    return false;
            }
        }
        result = cur;
        return true;
    }

    private static double? TryGetDouble(JsonElement elem, string prop)
    {
        if (elem.ValueKind != JsonValueKind.Object || !elem.TryGetProperty(prop, out var v))
            return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d))
            return d;
        if (v.ValueKind == JsonValueKind.String &&
            double.TryParse(v.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out double ds))
            return ds;
        return null;
    }

    private static TokenQuotaResult ErrorResult(string providerName, string msg) => new()
    {
        Success = false,
        IsDemoMode = false,
        ProviderDisplayName = providerName,
        PrimaryValueText = "查询失败",
        SecondaryDetailText = msg,
        ErrorMessage = msg,
        RemainingRatio = null,
        UpdatedAt = DateTime.Now
    };

    private static string GetProviderLabel(string provider) => provider.ToLowerInvariant() switch
    {
        "antigravity" => "Google Antigravity",
        "deepseek" => "DeepSeek API",
        "openrouter" => "OpenRouter",
        "newapi" => "OneAPI / NewAPI",
        "siliconflow" => "SiliconFlow",
        "custom" => "自定义 API",
        _ => "本地 / 演示额度"
    };

    private static string Truncate(string s, int max) =>
        string.IsNullOrEmpty(s) ? "" : (s.Length <= max ? s : s[..max] + "...");
}
