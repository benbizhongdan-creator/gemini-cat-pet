using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GeminiCatPet.Models;

namespace GeminiCatPet.Services;

public class QuoteService
{
    private readonly HttpClient _http;
    private readonly Random _rng = new();
    private readonly List<PetQuote> _shuffleBag = new();
    private readonly ConcurrentQueue<PetQuote> _aiBuffer = new();
    private int _isFetchingAi = 0;

    private static readonly List<PetQuote> BuiltInQuotes = new()
    {
        // === JOJO · 岸边露伴 (但是，我拒绝！) ===
        new() { Category = "JOJO", Expression = PetExpression.JojoRohan, Effect = ComicEffectType.JojoMenacing,
            Text = "加班？但是，我拒绝！" },
        new() { Category = "JOJO", Expression = PetExpression.JojoRohan, Effect = ComicEffectType.JojoMenacing,
            Text = "临时加需求？但是，我拒绝！我最喜欢做的事之一，就是对下班前的加班说 NO！" },
        new() { Category = "JOJO", Expression = PetExpression.JojoRohan, Effect = ComicEffectType.JojoMenacing,
            Text = "想让我少摸两分钟鱼？但是，我拒绝！" },
        new() { Category = "JOJO", Expression = PetExpression.JojoRohan, Effect = ComicEffectType.JojoMenacing,
            Text = "天堂之门！让我翻翻你今天的摸鱼记录……嗯，六点准时开溜，很合理！" },
        new() { Category = "JOJO", Expression = PetExpression.JojoRohan, Effect = ComicEffectType.JojoMenacing,
            Text = "你以为戳我一下就会听话？但是，我拒绝！……不过再戳一下倒也不是不行。" },

        // === JOJO · DIO & 经典名台词 ===
        new() { Category = "JOJO", Expression = PetExpression.JojoDio, Effect = ComicEffectType.JojoMenacing,
            Text = "我不当打工猫啦，JOJO！下午六点一到我就直接光速开溜！" },
        new() { Category = "JOJO", Expression = PetExpression.JojoDio, Effect = ComicEffectType.JojoMenacing,
            Text = "THE WORLD！把距离 18:00 的时间……直接给我加速跳过吧！" },
        new() { Category = "JOJO", Expression = PetExpression.JojoDio, Effect = ComicEffectType.JojoMenacing,
            Text = "木大木大木大！靠硬卷是不可能让 Bug 自己消失的！" },
        new() { Category = "JOJO", Expression = PetExpression.JojoDio, Effect = ComicEffectType.JojoMenacing,
            Text = "你以为是普通小猫娘？KO NO Gemini DA！" },
        new() { Category = "JOJO", Expression = PetExpression.JojoDio, Effect = ComicEffectType.JojoMenacing,
            Text = "欧拉欧拉欧拉！把今天所有的烦心需求全部轰飞！" },
        new() { Category = "JOJO", Expression = PetExpression.JojoDio, Effect = ComicEffectType.JojoMenacing,
            Text = "你问戳了我多少下？你会记得自己至今消耗了多少 Token 吗？" },

        // === 高达 Gundam (夏亚 / 阿姆罗 / 新人类) ===
        new() { Category = "高达", Expression = PetExpression.GundamNewtype, Effect = ComicEffectType.GundamNewtype,
            Text = "只要戴上猫耳、涂成紫色，本猫的摸鱼速度就是普通人的三倍！" },
        new() { Category = "高达", Expression = PetExpression.GundamNewtype, Effect = ComicEffectType.GundamNewtype,
            Text = "连我爸爸都没让我加过这种班！" },
        new() { Category = "高达", Expression = PetExpression.GundamNewtype, Effect = ComicEffectType.GundamNewtype,
            Text = "（新人类闪光⚡）我感应到了……距离 18:00 下班的钟声正在逼近！" },
        new() { Category = "高达", Expression = PetExpression.GundamNewtype, Effect = ComicEffectType.GundamNewtype,
            Text = "这不是普通的 Token，和普通的杂鱼额度完全不一样！" },
        new() { Category = "高达", Expression = PetExpression.GundamNewtype, Effect = ComicEffectType.GundamNewtype,
            Text = "承认吧，拖延到五点半才写日报，这就是年轻犯下的错误……" },
        new() { Category = "高达", Expression = PetExpression.GundamNewtype, Effect = ComicEffectType.GundamNewtype,
            Text = "人类总是重复同样的加班错误……但今天的你，可以选择准点关机。" },
        new() { Category = "高达", Expression = PetExpression.GundamNewtype, Effect = ComicEffectType.GundamNewtype,
            Text = "Gemini 猫猫，出击！目标：平安抵达下午六点！" },

        // === 电锯人 · 玛奇玛 (支配之眼) ===
        new() { Category = "电锯人", Expression = PetExpression.CsmMakima, Effect = ComicEffectType.CsmAura,
            Text = "乖孩子，汪一声……哦不对，喵一声，就帮你看好下班倒计时哦。" },
        new() { Category = "电锯人", Expression = PetExpression.CsmMakima, Effect = ComicEffectType.CsmAura,
            Text = "回答只需要“是”或者“喵”。今天 18:00 准时下班，明白了吗？" },
        new() { Category = "电锯人", Expression = PetExpression.CsmMakima, Effect = ComicEffectType.CsmAura,
            Text = "偶尔摸一下鱼也是为了保持效率呢……你真是个听话的好打工人。" },
        new() { Category = "电锯人", Expression = PetExpression.CsmMakima, Effect = ComicEffectType.CsmAura,
            Text = "你的 Token 余量，我可一直都在乖乖帮你盯着哦。" },
        new() { Category = "电锯人", Expression = PetExpression.CsmMakima, Effect = ComicEffectType.CsmAura,
            Text = "如果加班恶魔敢靠近你的工位，就由我来解决掉吧。" },

        // === 电锯人 · 帕瓦 & 电次 (鲨鱼牙+十字眼) ===
        new() { Category = "电锯人", Expression = PetExpression.CsmDenjiPower, Effect = ComicEffectType.CsmAura,
            Text = "诺贝尔摸鱼奖是本大爷的！今天谁也别想让本猫加班！" },
        new() { Category = "电锯人", Expression = PetExpression.CsmDenjiPower, Effect = ComicEffectType.CsmAura,
            Text = "区区堆积如山的需求，看我拉动拉绳——电锯开路！" },
        new() { Category = "电锯人", Expression = PetExpression.CsmDenjiPower, Effect = ComicEffectType.CsmAura,
            Text = "本大爷可是高贵的 Gemini 猫猫大人！还不快献上小鱼干和 Token！" },
        new() { Category = "电锯人", Expression = PetExpression.CsmDenjiPower, Effect = ComicEffectType.CsmAura,
            Text = "好耶！只要熬到下午六点，就能回去痛痛快快吃果酱吐司了！" },
        new() { Category = "电锯人", Expression = PetExpression.CsmDenjiPower, Effect = ComicEffectType.CsmAura,
            Text = "呜哇哈哈！戳本大爷这么 Q 弹，快夸本大爷是天下第一桌宠！" },
        new() { Category = "电锯人", Expression = PetExpression.CsmDenjiPower, Effect = ComicEffectType.CsmAura,
            Text = "蔬菜不吃，加班不去！这就是本大爷的生存哲学！" },

        // === Gemini 元气猫猫日常 ===
        new() { Category = "猫猫日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "喵呜～别戳啦，再戳要变成紫色 Q 弹布丁啦！" },
        new() { Category = "猫猫日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "手感很 Q 弹吧？双击我或点旁边小星标，就能看 Token 余量和下班倒计时喵！" },
        new() { Category = "猫猫日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "呆毛天线哔哔接收中——距离下午六点下班又近了一丢丢喵！" },
        new() { Category = "猫猫日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "喝口水、活动下脖子，省着点烧 Token，稳稳熬到下班喵～" },
        new() { Category = "猫猫日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "呼噜呼噜～只要摸我头，今天写的代码就不会出诡异 Bug 喵！" },
        new() { Category = "猫猫日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "紫发异瞳四芒星，我可是宇宙最软糯的 Gemini 猫猫喵 ✦" },
    };

    public QuoteService()
    {
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
    }

    public sealed class AiQuoteTestResult
    {
        public bool Success { get; init; }
        public PetQuote? Quote { get; init; }
        public long TokensUsed { get; init; }
        public string ChannelName { get; init; } = string.Empty;
        public string Message { get; init; } = string.Empty;
    }

    public void PrefetchNow(PetConfig config, WorkCountdownInfo countdown, Action<long>? onAiTokensConsumed = null)
    {
        if (config.EnableAiQuotes)
        {
            TriggerBackgroundPrefetchIfNeeded(config, countdown, onAiTokensConsumed);
        }
    }

    public async Task<AiQuoteTestResult> TestAiQuoteAsync(PetConfig config, WorkCountdownInfo countdown)
    {
        string apiKey = !string.IsNullOrWhiteSpace(config.AiApiKey) ? config.AiApiKey.Trim() : config.TokenApiKey.Trim();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new AiQuoteTestResult
            {
                Success = false,
                Message = "请先填写 API Key（支持 Google AIza / AQ.、DeepSeek、OpenRouter 等）"
            };
        }

        try
        {
            var res = await FetchSingleLowTokenAiQuoteAsync(config, apiKey, countdown);
            if (res.Success && res.Quote != null)
            {
                _aiBuffer.Enqueue(res.Quote);
            }
            return res;
        }
        catch (TaskCanceledException)
        {
            return new AiQuoteTestResult
            {
                Success = false,
                Message = "请求超时（15 秒）。如使用 Google / OpenRouter 接口，请检查系统代理是否已开启"
            };
        }
        catch (HttpRequestException ex)
        {
            return new AiQuoteTestResult
            {
                Success = false,
                Message = $"网络连接失败：{ex.Message}（访问 Google 接口请确认系统代理已开启）"
            };
        }
        catch (Exception ex)
        {
            return new AiQuoteTestResult
            {
                Success = false,
                Message = $"请求异常：{ex.Message}"
            };
        }
    }

    public PetQuote GetNextQuote(PetConfig config, WorkCountdownInfo countdown, Action<long>? onAiTokensConsumed = null)
    {
        // 1. If AI dynamic quotes are enabled and we already prefetched one, serve it with 0ms lag!
        if (config.EnableAiQuotes && _aiBuffer.TryDequeue(out var aiQuote))
        {
            TriggerBackgroundPrefetchIfNeeded(config, countdown, onAiTokensConsumed);
            return aiQuote;
        }

        // Kick off background prefetch for next clicks if enabled
        if (config.EnableAiQuotes)
        {
            TriggerBackgroundPrefetchIfNeeded(config, countdown, onAiTokensConsumed);
        }

        // 2. Serve from smart non-repeating shuffle bag filtered by enabled anime packs
        return PopFromShuffleBag(config);
    }

    private static readonly string[] FullBodyWarningLines =
    {
        "喂！再一直戳的话，本猫可要炸毛哈气了喵！💢",
        "差不多得了啊喂！猫耳朵都要被你戳平啦！💢",
        "警告！再戳一下就要触发猫猫哈气防御模式了喵！💢",
    };

    private static readonly string[] DeskPeekWarningLines =
    {
        "喂！我都只剩一颗头趴桌子上了还要一直戳，本猫要哈气了喵！💢",
        "别一直按我头顶啦！猫耳和呆毛都要被按扁啦！💢",
        "警告！再戳一下，趴桌猫头也要原地炸毛哈气了喵！💢",
    };

    private static readonly string[] FullBodyAngryHissLines =
    {
        "哈——！！别戳啦！！再戳连你的 Token 一起咬碎喵！！💢",
        "哈——！！（全身炸毛）放开你的鼠标指针！本猫不伺候啦！！💢",
        "哈——！！戳戳戳，你是把本猫当解压捏捏乐了吗？！快停手！！💢",
        "哈——！！还戳？！小心本猫施法让你今晚加班两小时！！（才怪）💢",
    };

    private static readonly string[] DeskPeekAngryHissLines =
    {
        "哈——！！别再按我头顶啦！！再按要把本猫按扁成紫薯饼了喵！！💢",
        "哈——！！（原地炸毛仰头瞪你）快把鼠标挪开，我要咬你指针啦！！💢",
        "哈——！！就算趴在桌上动不了身子，本猫哈起气来也很凶的喵！！💢",
        "哈——！！停手停手！！再戳连你的下班倒计时一起啃掉喵！！💢",
    };

    public PetQuote GetWarningQuote(PetForm form)
    {
        var arr = form == PetForm.DeskPeek ? DeskPeekWarningLines : FullBodyWarningLines;
        return new PetQuote
        {
            Category = "Gemini · 警告",
            Expression = PetExpression.JojoRohan,
            Effect = ComicEffectType.AngryHiss,
            Text = arr[_rng.Next(arr.Length)]
        };
    }

    public PetQuote GetAngryHissQuote(PetForm form, bool escalated = false)
    {
        if (escalated)
        {
            return new PetQuote
            {
                Category = "炸毛哈气 MAX",
                Expression = PetExpression.AngryHiss,
                Effect = ComicEffectType.AngryHiss,
                Text = form == PetForm.DeskPeek
                    ? "哈——！！还敢按本猫脑袋？！信不信跳起来一口咬住你的鼠标喵！！💢"
                    : "哈——！！还敢戳？！信不信本猫一口咬住你的鼠标指针喵！！💢"
            };
        }

        var arr = form == PetForm.DeskPeek ? DeskPeekAngryHissLines : FullBodyAngryHissLines;
        return new PetQuote
        {
            Category = "炸毛哈气",
            Expression = PetExpression.AngryHiss,
            Effect = ComicEffectType.AngryHiss,
            Text = arr[_rng.Next(arr.Length)]
        };
    }

    public PetQuote GetQuoteForExpression(PetExpression expr, PetForm form = PetForm.FullBody)
    {
        if (expr == PetExpression.AngryHiss)
        {
            return GetAngryHissQuote(form, escalated: false);
        }
        var matches = BuiltInQuotes.Where(q => q.Expression == expr).ToList();
        if (matches.Count > 0)
        {
            return matches[_rng.Next(matches.Count)];
        }
        return BuiltInQuotes[0];
    }

    public void ClearAiCache()
    {
        while (_aiBuffer.TryDequeue(out _)) { }
    }

    private PetQuote PopFromShuffleBag(PetConfig config)
    {
        if (_shuffleBag.Count == 0)
        {
            var pool = BuiltInQuotes.Where(q => IsCategoryEnabled(q.Category, config)).ToList();
            if (pool.Count == 0) pool = new List<PetQuote>(BuiltInQuotes);

            // Fisher-Yates shuffle
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            _shuffleBag.AddRange(pool);
        }

        int lastIdx = _shuffleBag.Count - 1;
        var chosen = _shuffleBag[lastIdx];
        _shuffleBag.RemoveAt(lastIdx);
        return chosen;
    }

    private static bool IsCategoryEnabled(string category, PetConfig config) => category switch
    {
        "JOJO" => config.EnableJojoPack,
        "高达" => config.EnableGundamPack,
        "电锯人" => config.EnableChainsawManPack,
        "猫猫日常" => config.EnableCatDailyPack,
        _ => true
    };

    private void TriggerBackgroundPrefetchIfNeeded(PetConfig config, WorkCountdownInfo countdown, Action<long>? onAiTokensConsumed)
    {
        if (_aiBuffer.Count >= 2) return;
        string apiKey = !string.IsNullOrWhiteSpace(config.AiApiKey) ? config.AiApiKey.Trim() : config.TokenApiKey.Trim();
        if (string.IsNullOrWhiteSpace(apiKey))
            return;

        if (!ShouldUseNativeGoogleGemini(config.AiApiUrl, apiKey) && string.IsNullOrWhiteSpace(config.AiApiUrl))
            return;

        if (Interlocked.CompareExchange(ref _isFetchingAi, 1, 0) != 0)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                var res = await FetchSingleLowTokenAiQuoteAsync(config, apiKey, countdown);
                if (res.Success && res.Quote != null)
                {
                    _aiBuffer.Enqueue(res.Quote);
                }
                if (res.TokensUsed > 0)
                {
                    onAiTokensConsumed?.Invoke(res.TokensUsed);
                }
            }
            catch
            {
                // Silent fallback to built-in quotes; never disturb the user
            }
            finally
            {
                Interlocked.Exchange(ref _isFetchingAi, 0);
            }
        });
    }

    private static bool ShouldUseNativeGoogleGemini(string? apiUrl, string apiKey)
    {
        if (apiKey.StartsWith("AQ.", StringComparison.Ordinal)) return true;
        string u = (apiUrl ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(u)) return apiKey.StartsWith("AIza", StringComparison.Ordinal);
        return u.Contains("aiplatform.googleapis.com", StringComparison.OrdinalIgnoreCase)
            || u.Contains("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase)
            || u.Contains(":generateContent", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeGoogleModelId(string? rawModel)
    {
        string m = string.IsNullOrWhiteSpace(rawModel) ? "gemini-2.5-flash-lite" : rawModel.Trim();
        if (m.StartsWith("models/", StringComparison.OrdinalIgnoreCase)) m = m["models/".Length..];
        if (m.StartsWith("google/", StringComparison.OrdinalIgnoreCase)) m = m["google/".Length..];
        if (m.Equals("deepseek-chat", StringComparison.OrdinalIgnoreCase)) m = "gemini-2.5-flash-lite";
        return m;
    }

    private async Task<AiQuoteTestResult> FetchSingleLowTokenAiQuoteAsync(
        PetConfig config, string apiKey, WorkCountdownInfo countdown)
    {
        // Build ultra-compact enabled expression list to keep input tokens super low (~70 tokens!)
        var allowed = new List<string>();
        if (config.EnableJojoPack) { allowed.Add("rohan(岸边露伴/但是我拒绝)"); allowed.Add("dio(DIO/替身狂气)"); }
        if (config.EnableGundamPack) allowed.Add("gundam(高达夏亚/阿姆罗梗)");
        if (config.EnableChainsawManPack) { allowed.Add("makima(玛奇玛支配感)"); allowed.Add("power(帕瓦/电次嚣张)"); }
        if (config.EnableCatDailyPack) allowed.Add("happy(软萌猫娘)");
        if (allowed.Count == 0) allowed.Add("rohan(岸边露伴)");

        string picked = allowed[_rng.Next(allowed.Count)];
        string sysPrompt =
            "你是紫发猫娘桌宠Gemini。严格只输出一行JSON:{\"e\":\"标签\",\"t\":\"22字以内中文台词\"}。无其他文字。";
        string userPrompt =
            $"状态:{countdown.ShortSummaryForAi}。用[{picked}]的梗和口吻说一句陪伴打工人摸鱼或吐槽下班的俏皮话。";

        if (ShouldUseNativeGoogleGemini(config.AiApiUrl, apiKey))
        {
            return await FetchViaNativeGoogleGeminiAsync(config, apiKey, sysPrompt, userPrompt, picked);
        }

        return await FetchViaOpenAiCompatAsync(config, apiKey, sysPrompt, userPrompt, picked);
    }

    private async Task<AiQuoteTestResult> FetchViaNativeGoogleGeminiAsync(
        PetConfig config, string apiKey, string sysPrompt, string userPrompt, string picked)
    {
        string model = NormalizeGoogleModelId(config.AiModel);
        string rawUrl = (config.AiApiUrl ?? string.Empty).Trim();
        bool preferVertex = apiKey.StartsWith("AQ.", StringComparison.Ordinal)
            || rawUrl.Contains("aiplatform.googleapis.com", StringComparison.OrdinalIgnoreCase);

        string vertexUrl = $"https://aiplatform.googleapis.com/v1/publishers/google/models/{model}:generateContent";
        string studioUrl = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";

        var candidates = new List<(string url, string channel)>();
        if (rawUrl.Contains(":generateContent", StringComparison.OrdinalIgnoreCase))
        {
            string expanded = rawUrl.Replace("{model}", model, StringComparison.OrdinalIgnoreCase);
            string label = expanded.Contains("aiplatform.googleapis.com", StringComparison.OrdinalIgnoreCase)
                ? "Vertex AI Express"
                : "Google AI Studio";
            candidates.Add((expanded, label));
            if (preferVertex && !expanded.Contains("aiplatform.googleapis.com", StringComparison.OrdinalIgnoreCase))
                candidates.Add((vertexUrl, "Vertex AI Express"));
            else if (!expanded.Contains("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase))
                candidates.Add((studioUrl, "Google AI Studio"));
        }
        else if (preferVertex)
        {
            candidates.Add((vertexUrl, "Vertex AI Express"));
            candidates.Add((studioUrl, "Google AI Studio"));
        }
        else
        {
            candidates.Add((studioUrl, "Google AI Studio"));
            candidates.Add((vertexUrl, "Vertex AI Express"));
        }

        var genConfig = new Dictionary<string, object>
        {
            ["temperature"] = 0.95,
            ["maxOutputTokens"] = Math.Clamp(config.AiMaxTokens, 48, 256)
        };
        if (model.Contains("2.5", StringComparison.OrdinalIgnoreCase))
        {
            genConfig["thinkingConfig"] = new Dictionary<string, object> { ["thinkingBudget"] = 0 };
        }

        var payload = new Dictionary<string, object>
        {
            ["systemInstruction"] = new
            {
                parts = new[] { new { text = sysPrompt } }
            },
            ["contents"] = new[]
            {
                new
                {
                    role = "user",
                    parts = new[] { new { text = userPrompt } }
                }
            },
            ["generationConfig"] = genConfig
        };
        string jsonBody = JsonSerializer.Serialize(payload);

        AiQuoteTestResult? firstError = null;
        for (int i = 0; i < candidates.Count; i++)
        {
            var (endpointUrl, channel) = candidates[i];
            using var req = new HttpRequestMessage(HttpMethod.Post, endpointUrl);
            req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
            req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var resp = await _http.SendAsync(req);
            string respStr = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
            {
                int code = (int)resp.StatusCode;
                string errMsg = $"[{channel}] {ExtractApiErrorSummary(code, respStr)}";
                var errRes = new AiQuoteTestResult
                {
                    Success = false,
                    ChannelName = channel,
                    Message = errMsg
                };
                firstError ??= errRes;

                // If auth/route mismatch (400/401/403/404) and another Google endpoint exists, try fallback!
                if ((code == 400 || code == 401 || code == 403 || code == 404) && i + 1 < candidates.Count)
                {
                    continue;
                }
                return errRes;
            }

            using var doc = JsonDocument.Parse(respStr);
            long tokens = 0;
            if (doc.RootElement.TryGetProperty("usageMetadata", out var usage) &&
                usage.TryGetProperty("totalTokenCount", out var tt) &&
                tt.TryGetInt64(out long tVal))
            {
                tokens = tVal;
            }

            string? content = null;
            if (doc.RootElement.TryGetProperty("candidates", out var cands) && cands.GetArrayLength() > 0)
            {
                var first = cands[0];
                if (first.TryGetProperty("content", out var contentEl) &&
                    contentEl.TryGetProperty("parts", out var parts))
                {
                    var sb = new StringBuilder();
                    foreach (var part in parts.EnumerateArray())
                    {
                        if (part.TryGetProperty("thought", out var th) && th.ValueKind == JsonValueKind.True)
                            continue;
                        if (part.TryGetProperty("text", out var txt))
                            sb.Append(txt.GetString());
                    }
                    content = sb.ToString();
                }
            }

            var parsed = ParseGeneratedQuote(content, picked);
            if (parsed == null)
            {
                return new AiQuoteTestResult
                {
                    Success = false,
                    TokensUsed = tokens,
                    ChannelName = channel,
                    Message = $"[{channel}] 接口返回成功但内容为空（可适当调大单次最大输出 Token）"
                };
            }

            return new AiQuoteTestResult
            {
                Success = true,
                Quote = parsed,
                TokensUsed = tokens,
                ChannelName = channel,
                Message = $"连接成功（{channel} · {model}，本次耗 {tokens} Tokens）：「{parsed.Text}」"
            };
        }

        return firstError ?? new AiQuoteTestResult { Success = false, Message = "Google Gemini 接口调用失败" };
    }

    private async Task<AiQuoteTestResult> FetchViaOpenAiCompatAsync(
        PetConfig config, string apiKey, string sysPrompt, string userPrompt, string picked)
    {
        string url = config.AiApiUrl.Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            return new AiQuoteTestResult { Success = false, Message = "请先填写 Chat Completions 接口地址" };
        }

        string model = string.IsNullOrWhiteSpace(config.AiModel) ? "deepseek-chat" : config.AiModel.Trim();
        var payload = new
        {
            model,
            max_tokens = Math.Clamp(config.AiMaxTokens, 32, 256),
            temperature = 0.95,
            messages = new[]
            {
                new { role = "system", content = sysPrompt },
                new { role = "user", content = userPrompt }
            }
        };

        string jsonBody = JsonSerializer.Serialize(payload);
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

        using var resp = await _http.SendAsync(req);
        string respStr = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            return new AiQuoteTestResult
            {
                Success = false,
                ChannelName = "OpenAI 兼容接口",
                Message = ExtractApiErrorSummary((int)resp.StatusCode, respStr)
            };
        }

        using var doc = JsonDocument.Parse(respStr);
        long tokens = 0;
        if (doc.RootElement.TryGetProperty("usage", out var usage) &&
            usage.TryGetProperty("total_tokens", out var tt) &&
            tt.TryGetInt64(out long tVal))
        {
            tokens = tVal;
        }

        string? content = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        var parsed = ParseGeneratedQuote(content, picked);
        if (parsed == null)
        {
            return new AiQuoteTestResult
            {
                Success = false,
                TokensUsed = tokens,
                ChannelName = "OpenAI 兼容接口",
                Message = "接口返回成功但内容为空，请检查模型名称或调大最大输出 Token"
            };
        }

        return new AiQuoteTestResult
        {
            Success = true,
            Quote = parsed,
            TokensUsed = tokens,
            ChannelName = "OpenAI 兼容接口",
            Message = $"连接成功（{model}，本次耗 {tokens} Tokens）：「{parsed.Text}」"
        };
    }

    private static PetQuote? ParseGeneratedQuote(string? content, string picked)
    {
        if (string.IsNullOrWhiteSpace(content)) return null;

        int start = content.IndexOf('{');
        int end = content.LastIndexOf('}');
        if (start >= 0 && end > start)
        {
            try
            {
                string inner = content[start..(end + 1)];
                using var qDoc = JsonDocument.Parse(inner);
                string tag = qDoc.RootElement.TryGetProperty("e", out var eEl) ? (eEl.GetString() ?? "") : "";
                string text = qDoc.RootElement.TryGetProperty("t", out var tEl) ? (tEl.GetString() ?? "") : "";
                if (!string.IsNullOrWhiteSpace(text))
                {
                    var (expr, fx, cat) = MapTag(tag, picked);
                    return new PetQuote
                    {
                        Text = text.Trim(),
                        Expression = expr,
                        Effect = fx,
                        Category = cat,
                        IsAiGenerated = true
                    };
                }
            }
            catch
            {
                // Fall through to plain-text fallback
            }
        }

        string clean = content.Trim().Trim('"', '`', '\n', '\r');
        if (string.IsNullOrWhiteSpace(clean)) return null;
        if (clean.Length > 45) clean = clean[..45];
        var (fallbackExpr, fallbackFx, fallbackCat) = MapTag(picked, picked);
        return new PetQuote
        {
            Text = clean,
            Expression = fallbackExpr,
            Effect = fallbackFx,
            Category = fallbackCat,
            IsAiGenerated = true
        };
    }

    private static string ExtractApiErrorSummary(int statusCode, string rawBody)
    {
        string detail = string.Empty;
        try
        {
            if (!string.IsNullOrWhiteSpace(rawBody))
            {
                using var doc = JsonDocument.Parse(rawBody);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
                {
                    root = root[0];
                }
                if (root.TryGetProperty("error", out var err))
                {
                    if (err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var msg))
                        detail = msg.GetString() ?? string.Empty;
                    else if (err.ValueKind == JsonValueKind.String)
                        detail = err.GetString() ?? string.Empty;
                }
                else if (root.TryGetProperty("message", out var msg))
                {
                    detail = msg.GetString() ?? string.Empty;
                }
            }
        }
        catch
        {
            // Ignore non-JSON body
        }

        detail = detail.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (detail.Length > 130) detail = detail[..130] + "…";

        string hint = statusCode switch
        {
            401 or 403 => "（密钥无效、权限未开通或 IP 地区受限）",
            404 => "（模型名或接口路径不存在）",
            429 => "（免费额度/频率已达上限，稍后再试）",
            _ => string.Empty
        };

        return string.IsNullOrWhiteSpace(detail)
            ? $"HTTP {statusCode} 请求失败{hint}"
            : $"HTTP {statusCode}：{detail}{hint}";
    }

    private static (PetExpression expr, ComicEffectType fx, string cat) MapTag(string tag, string fallbackHint)
    {
        string s = (string.IsNullOrWhiteSpace(tag) ? fallbackHint : tag).ToLowerInvariant();
        if (s.Contains("rohan") || s.Contains("露伴"))
            return (PetExpression.JojoRohan, ComicEffectType.JojoMenacing, "JOJO");
        if (s.Contains("dio") || s.Contains("jojo"))
            return (PetExpression.JojoDio, ComicEffectType.JojoMenacing, "JOJO");
        if (s.Contains("gundam") || s.Contains("高达"))
            return (PetExpression.GundamNewtype, ComicEffectType.GundamNewtype, "高达");
        if (s.Contains("makima") || s.Contains("玛奇玛"))
            return (PetExpression.CsmMakima, ComicEffectType.CsmAura, "电锯人");
        if (s.Contains("power") || s.Contains("denji") || s.Contains("帕瓦") || s.Contains("电次"))
            return (PetExpression.CsmDenjiPower, ComicEffectType.CsmAura, "电锯人");
        return (PetExpression.HappySquish, ComicEffectType.Sparkles, "猫猫日常");
    }
}
