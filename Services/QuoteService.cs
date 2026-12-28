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
            Timeout = TimeSpan.FromSeconds(10)
        };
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

    private static readonly string[] GeminiWarningLines =
    {
        "喂！再一直戳的话，本猫可要炸毛哈气了喵！💢",
        "差不多得了啊喂！猫耳朵都要被你戳平啦！💢",
        "警告！再戳一下就要触发猫猫哈气防御模式了喵！💢",
    };

    private static readonly string[] DeepSeekWarningLines =
    {
        "唔…再一直戳的话，鲸鱼女仆也要生气哈气了哦！💢",
        "停手停手！女仆发带都要被你戳歪啦！💢",
        "警告！冷静值即将归零，再戳就要炸毛了哦！💢",
    };

    private static readonly string[] GeminiAngryHissLines =
    {
        "哈——！！别戳啦！！再戳连你的 Token 一起咬碎喵！！💢",
        "哈——！！（全身炸毛）放开你的鼠标指针！本猫不伺候啦！！💢",
        "哈——！！戳戳戳，你是把本猫当解压捏捏乐了吗？！快停手！！💢",
        "哈——！！还戳？！小心本猫施法让你今晚加班两小时！！（才怪）💢",
    };

    private static readonly string[] DeepSeekAngryHissLines =
    {
        "哈——！！别再戳啦！！鲸鱼女仆也是会咬人的！！💢",
        "哈——！！（尾巴炸毛）服务器繁忙！请停止戳戳！！💢",
        "哈——！！就算脾气再好，连戳这么多下也要哈气反击啦！！💢",
        "哈——！！停手停手！！再戳就只输出“思考中…”不理你啦！！💢",
    };

    public PetQuote GetWarningQuote(PetForm form)
    {
        var arr = form == PetForm.DeepSeek ? DeepSeekWarningLines : GeminiWarningLines;
        return new PetQuote
        {
            Category = form == PetForm.DeepSeek ? "DeepSeek · 警告" : "Gemini · 警告",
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
                Text = form == PetForm.DeepSeek
                    ? "哈——！！还敢继续戳？！我要把你的鼠标指针吞掉啦！！💢"
                    : "哈——！！还敢戳？！信不信本猫一口咬住你的鼠标指针喵！！💢"
            };
        }

        var arr = form == PetForm.DeepSeek ? DeepSeekAngryHissLines : GeminiAngryHissLines;
        return new PetQuote
        {
            Category = "炸毛哈气",
            Expression = PetExpression.AngryHiss,
            Effect = ComicEffectType.AngryHiss,
            Text = arr[_rng.Next(arr.Length)]
        };
    }

    public PetQuote GetQuoteForExpression(PetExpression expr, PetForm form = PetForm.Gemini)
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
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(config.AiApiUrl))
            return;

        if (Interlocked.CompareExchange(ref _isFetchingAi, 1, 0) != 0)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                var (quote, usedTokens) = await FetchSingleLowTokenAiQuoteAsync(config, apiKey, countdown);
                if (quote != null)
                {
                    _aiBuffer.Enqueue(quote);
                }
                if (usedTokens > 0)
                {
                    onAiTokensConsumed?.Invoke(usedTokens);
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

    private async Task<(PetQuote? quote, long tokensUsed)> FetchSingleLowTokenAiQuoteAsync(
        PetConfig config, string apiKey, WorkCountdownInfo countdown)
    {
        // Build ultra-compact enabled expression list to keep input tokens super low (~70 tokens!)
        var allowed = new List<string>();
        if (config.EnableJojoPack) { allowed.Add("rohan(岸边露伴/但是我拒绝)"); allowed.Add("dio(DIO/替身狂气)"); }
        if (config.EnableGundamPack) allowed.Add("gundam(高达夏亚/阿姆罗梗)");
        if (config.EnableChainsawManPack) { allowed.Add("makima(玛奇玛支配感)"); allowed.Add("power(帕瓦/电次嚣张)"); }
        if (config.EnableCatDailyPack) allowed.Add("happy(软萌猫娘)");
        if (allowed.Count == 0) allowed.Add("rohan(岸边露伴)");

        // Pick one target style randomly so AI produces varied expressions
        string picked = allowed[_rng.Next(allowed.Count)];

        string sysPrompt =
            "你是紫发猫娘桌宠Gemini。严格只输出一行JSON:{\"e\":\"标签\",\"t\":\"22字以内中文台词\"}。无其他文字。";
        string userPrompt =
            $"状态:{countdown.ShortSummaryForAi}。用[{picked}]的梗和口吻说一句陪伴打工人摸鱼或吐槽下班的俏皮话。";

        var payload = new
        {
            model = string.IsNullOrWhiteSpace(config.AiModel) ? "deepseek-chat" : config.AiModel.Trim(),
            max_tokens = Math.Clamp(config.AiMaxTokens, 24, 120),
            temperature = 0.95,
            messages = new[]
            {
                new { role = "system", content = sysPrompt },
                new { role = "user", content = userPrompt }
            }
        };

        string jsonBody = JsonSerializer.Serialize(payload);
        using var req = new HttpRequestMessage(HttpMethod.Post, config.AiApiUrl.Trim());
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

        using var resp = await _http.SendAsync(req);
        if (!resp.IsSuccessStatusCode) return (null, 0);

        string respStr = await resp.Content.ReadAsStringAsync();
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

        if (string.IsNullOrWhiteSpace(content)) return (null, tokens);

        // Extract JSON object even if model wrapped it in markdown fences
        int start = content.IndexOf('{');
        int end = content.LastIndexOf('}');
        if (start >= 0 && end > start)
        {
            string inner = content[start..(end + 1)];
            using var qDoc = JsonDocument.Parse(inner);
            string tag = qDoc.RootElement.TryGetProperty("e", out var eEl) ? (eEl.GetString() ?? "") : "";
            string text = qDoc.RootElement.TryGetProperty("t", out var tEl) ? (tEl.GetString() ?? "") : "";
            if (!string.IsNullOrWhiteSpace(text))
            {
                var (expr, fx, cat) = MapTag(tag, picked);
                return (new PetQuote
                {
                    Text = text.Trim(),
                    Expression = expr,
                    Effect = fx,
                    Category = cat,
                    IsAiGenerated = true
                }, tokens);
            }
        }

        // Plain-text graceful fallback
        string clean = content.Trim().Trim('"', '`', '\n', '\r');
        if (clean.Length > 45) clean = clean[..45];
        var (fallbackExpr, fallbackFx, fallbackCat) = MapTag(picked, picked);
        return (new PetQuote
        {
            Text = clean,
            Expression = fallbackExpr,
            Effect = fallbackFx,
            Category = fallbackCat,
            IsAiGenerated = true
        }, tokens);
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
