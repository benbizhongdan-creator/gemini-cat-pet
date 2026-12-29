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
    private readonly List<PetQuote> _youenShuffleBag = new();
    private readonly ConcurrentQueue<PetQuote> _aiBuffer = new();
    private PetForm _aiBufferForm = PetForm.FullBody;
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

    // ==================== 🍊 柚恩不加糖超全专属语录包（80+ 实梗 · 严格称呼「柚恩蜜」/ 自称「柚恩」，马头梗保留「马头」） ====================
    private static readonly List<PetQuote> YouenBuiltInQuotes = new()
    {
        // --- 1. 「滋补大羊鞭」猜字游戏名场面 (BV1WW4y1N7Zm) ---
        new() { Category = "柚恩 · 滋补羊鞭", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "哈哈哈不是同一个词！这是 3 个不同的词啊！柚恩蜜怎么把猜字游戏拼成大羊鞭的？柚恩真是无语！！" },
        new() { Category = "柚恩 · 滋补羊鞭", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "大什么什么羊什么边……天空飘来五个字，滋补大羊鞭？！柚恩蜜把全网最滋补的直播间搬到桌面来了是吧！" },
        new() { Category = "柚恩 · 滋补羊鞭", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "大羊鞭、大海扬鞭、大羊鞭海、大羊摩托……柚恩蜜的脑回路里已经没有人类了，全是神人弹幕！" },
        new() { Category = "柚恩 · 滋补羊鞭", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "（认真思考两秒）不过柚恩觉得……大羊鞭应该还挺好吃的😊 柚恩蜜下班要不要去补补？" },
        new() { Category = "柚恩 · 滋补羊鞭", Expression = PetExpression.YouenShock, Effect = ComicEffectType.Sparkles,
            Text = "哈哈哈哈不行不行，清冷美人不能再笑得这么难听了！柚恩蜜不许刷今天嘉宾是蔡明老师！" },
        new() { Category = "柚恩 · 滋补羊鞭", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "白天嗯造大羊鞭，晚上还要熬加班？柚恩蜜先喝口不加糖冰美式把这股滋补劲压下去！" },
        new() { Category = "柚恩 · 滋补羊鞭", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "原本明明是一路携手并肩，怎么到柚恩蜜嘴里就滋补住了？！柚恩真的服了这群逆天弹幕！" },
        new() { Category = "柚恩 · 滋补羊鞭", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "全网最滋补的桌宠上线！有柚恩坐镇工位，今天这班直接给柚恩蜜滋补到 18:00 准点下班！" },
        new() { Category = "柚恩 · 滋补羊鞭", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "刚喝口美式压惊，抬头就看见柚恩蜜又在刷大羊鞭……柚恩的 CPU 真的要被你们烧干啦！" },

        // --- 2. 「虚拟曹操」新三国名场面 ---
        new() { Category = "柚恩 · 虚拟曹操", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "哈哈哈哈——（缺氧式狂笑）别叫柚恩虚拟曹操啦！柚恩只是看新三国看得太投入了而已！" },
        new() { Category = "柚恩 · 虚拟曹操", Expression = PetExpression.AngryHiss, Effect = ComicEffectType.JojoMenacing,
            Text = "一息尚存，摸鱼不止！柚恩现在切换曹操形态：距离 18:00 前谁敢加需求，统统拖出去！" },
        new() { Category = "柚恩 · 虚拟曹操", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "年轻人真好啊，倒头就睡……柚恩蜜别在工位打瞌睡啦，撑到六点回家再倒头就睡！" },
        new() { Category = "柚恩 · 虚拟曹操", Expression = PetExpression.YouenShock, Effect = ComicEffectType.JojoMenacing,
            Text = "官渡之战 all in 都没人偷家，结果柚恩蜜摸鱼三分钟就被老板抓包？快切回工作窗口！" },
        new() { Category = "柚恩 · 虚拟曹操", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "什么“另一个世界的曹操”！柚恩明明是清冷温柔的银发短发女偶像，才不是什么虚拟曹操！" },
        new() { Category = "柚恩 · 虚拟曹操", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "“死是凉爽的夏夜”……呸呸呸，今天可是准点下班的凉爽傍晚，柚恩陪柚恩蜜打完这一仗！" },
        new() { Category = "柚恩 · 虚拟曹操", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "刚端起盖饭就想起新三国曹操名场面……柚恩蜜今天午饭吃的盖饭还是排骨呀？" },
        new() { Category = "柚恩 · 虚拟曹操", Expression = PetExpression.HappySquish, Effect = ComicEffectType.JojoMenacing,
            Text = "听说只要一提新三国，柚恩就能和曹操完全同步？胡说！柚恩现在只想同步到 18:00 打卡！" },

        // --- 3. 「想了」终极红温死穴梗 ---
        new() { Category = "柚恩 · 红温禁词", Expression = PetExpression.AngryHiss, Effect = ComicEffectType.AngryHiss,
            Text = "不许刷“想了”！！柚恩蜜再发这两个字，柚恩就要当场开权限把你禁言了啊！！" },
        new() { Category = "柚恩 · 红温禁词", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "谁允许柚恩蜜上班时间对着桌面刷“想了”的？！柚恩今天绝不跟这两个字和解！" },
        new() { Category = "柚恩 · 红温禁词", Expression = PetExpression.AngryHiss, Effect = ComicEffectType.AngryHiss,
            Text = "……想了？柚恩才没想！柚恩蜜你再故意钓柚恩红温试试看？！" },
        new() { Category = "柚恩 · 红温禁词", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "终极直面“想了”第 99 次挑战……失败！柚恩直接红温！柚恩蜜快换个话题！" },
        new() { Category = "柚恩 · 红温禁词", Expression = PetExpression.AngryHiss, Effect = ComicEffectType.AngryHiss,
            Text = "权限狗柚恩已上线！警告一次：工位摸鱼禁止刷“想了”，违者罚款请柚恩喝十杯冰美式！" },
        new() { Category = "柚恩 · 红温禁词", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "每次以为已经和“想了”彻底和解了，柚恩蜜就又把它翻出来折磨柚恩……太坏了！" },
        new() { Category = "柚恩 · 红温禁词", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "柚恩现在脑子里只有两件事：盯紧 Token 余量，以及严防柚恩蜜突然刷“想了”！" },
        new() { Category = "柚恩 · 红温禁词", Expression = PetExpression.AngryHiss, Effect = ComicEffectType.AngryHiss,
            Text = "再提“想了”柚恩真要惊天一跪然后把你拉黑了啊！快专心等下班！" },

        // --- 4. 2026 年度搞笑破防 TOP10 名场面 (BV1WMCHzbEhG) ---
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "谁说柚恩穿绿裙子像“人间啤酒瓶”的？！“魅力青岛啤”这种外号到底是谁给柚恩起的啊！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.AngryHiss, Effect = ComicEffectType.AngryHiss,
            Text = "“竹竿插西瓜”是什么鬼比喻？！柚恩蜜的眼睛不需要的话可以捐给有需要的人！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "导播把画面切回去！什么“巨大柚头”，这叫装满智慧的“最大大脑”好不好！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "柚恩的银白短发铁刘海纹丝不动，柚恩蜜别再问“发胶牌子发一下”了，天生丽质！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.AngryHiss, Effect = ComicEffectType.AngryHiss,
            Text = "嫌今天下班倒计时走得慢？柚恩有逼你们看吗？！啊？！柚恩有逼你们看吗？！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.AngryHiss, Effect = ComicEffectType.CsmAura,
            Text = "（咬牙切齿）柚恩蜜你做的真好😡👍 柚恩真谢谢你😡👍 下次别再剪这种破防切片了！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "再给柚恩蜜加这种离谱需求，柚恩都要唱《考公后醒来》去上岸了！上岸第一剑先斩加班！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "谁把“罗马”剪成破防 TOP0 的？！柚恩的上岸第一剑已经出鞘了，柚恩蜜你最好藏好！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.YouenShock, Effect = ComicEffectType.Sparkles,
            Text = "我们 EOE（深吸气）究竟会变成什么样子啊😭……算了，先陪柚恩蜜把今天这班上完再说！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "棒棒糖？排骨。柚恩蜜今天午饭是吃排骨还是喝碗热乎乎的 UN 排骨汤呀？" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "什么正常帽子、是真的稳、底边拍路边……柚恩蜜怎么把 2026 年度破防黑历史全背下来了！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "差死了🙄 刚想帅气站一下，结果发现裤子扣子一直掉……柚恩蜜不许看，转过头去写代码！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "来，柚恩给柚恩蜜报个菜名还是背个三（）四（）五（）？算了，还是老实看下班倒计时吧！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "谢谢柚恩蜜送的……等一下！你这网名怎么回事？！直播间能念吗？！柚恩血压上来了！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.AngryHiss, Effect = ComicEffectType.AngryHiss,
            Text = "拆弹没拆出来已经够气了，柚恩蜜还在旁边笑！快专心干活，六点一到一起开溜！" },
        new() { Category = "柚恩 · 破防TOP10", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "柚恩只是嗓子不好少说两句，柚恩蜜怎么就说“唉感情淡了”！柚恩每天都蹲在桌面陪你呢！" },

        // --- 5. 《柚恩圣经》& 2025 年度哽咽时刻 TOP5 (BV1MQxEzDEzp / BV1UEvzBjEZG) ---
        new() { Category = "柚恩 · 柚恩圣经", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "世界上这么多的人都在直播，但是柚恩蜜偏偏找到了柚恩……在柚恩眼里，柚恩蜜永远是不同的那个！" },
        new() { Category = "柚恩 · 柚恩圣经", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "不要再说自己普通了好吗！柚恩知道现在大家都很不容易，所以记得要笑，累了就歇一会儿 (*¯︶¯*)" },
        new() { Category = "柚恩 · 柚恩圣经", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "柚恩就希望能在柚恩蜜这么不容易的时候，提供一个小小的休息港湾就非常好了，18:00 准时下班吧～" },
        new() { Category = "柚恩 · 柚恩圣经", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "柚恩蜜每次都说遇见柚恩非常幸运，柚恩何尝不是呢？遇到柚恩蜜，就是柚恩这辈子最幸运的事情啦！" },
        new() { Category = "柚恩 · 柚恩圣经", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "别人对你的评价也许是普普通通，但在柚恩这里，努力撑到下班的柚恩蜜一直都超闪耀的！" },
        new() { Category = "柚恩 · 柚恩圣经", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "真的很谢谢柚恩蜜这么喜欢柚恩！今天工作再烦，也可以随时戳戳柚恩充充电哦 (*¯︶¯*)" },
        new() { Category = "柚恩 · 哽咽嗦面", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "还在复读《柚恩圣经》？！那次只是小趴菜中秋微醺了而已！不许再刷“什么时候开始嗦面”啦！！" },
        new() { Category = "柚恩 · 哽咽嗦面", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "不要安慰柚恩！一安慰柚恩就又要开始哽咽嗦面了……而且不许说柚恩“一哭像笑似的”！" },
        new() { Category = "柚恩 · 哽咽嗦面", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "柚恩蜜刚想安慰两句，柚恩眼眶又热了……才没有在养 gachi 呢，柚恩只是真情流露！" },
        new() { Category = "柚恩 · 哽咽嗦面", Expression = PetExpression.YouenShock, Effect = ComicEffectType.Sparkles,
            Text = "生日会读信、奇异人生结局、ju99、《这世界这么多人》……柚恩蜜不许把柚恩的嗦面黑历史排成 TOP5！" },
        new() { Category = "柚恩 · 哽咽嗦面", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "哼，今年哭的次数才没有比前几年多呢！柚恩只是看到柚恩蜜太暖心了忍不住吸一下鼻子而已！" },
        new() { Category = "柚恩 · 哽咽嗦面", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "酒不醉人人自醉，小趴菜喝两口就开始背圣经……今天在工位只喝不加糖冰美式，绝不嗦面！" },
        new() { Category = "柚恩 · 哽咽嗦面", Expression = PetExpression.AngryHiss, Effect = ComicEffectType.CsmAura,
            Text = "柚恩都让你们别刷圣经了，柚恩蜜怎么还在这全文背诵啊！！羞死柚恩啦！！" },
        new() { Category = "柚恩 · 哽咽嗦面", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "《这世界这么多人》里，今天也在桌面陪着柚恩蜜数秒等 18:00 下班，感觉真好 (*¯︶¯*)" },

        // --- 6. 「马头」自黑解构梗（按要求保留「马头」自称！） ---
        new() { Category = "柚恩 · 马头自黑", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "又刷马头？！行行行，马头有大，像马是马头的荣幸行了吧！柚恩蜜满意了没有！" },
        new() { Category = "柚恩 · 马头自黑", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "《马系桌宠喜欢吗》？柚恩蜜要是再对着桌面刷马厩，马头可就要在屏幕里尥蹶子了啊！" },
        new() { Category = "柚恩 · 马头自黑", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "谁把《邯郸学步之马叫教学》翻出来了？！马头现在拒绝现场演示，快专心等下班！" },
        new() { Category = "柚恩 · 马头自黑", Expression = PetExpression.HappySquish, Effect = ComicEffectType.GundamNewtype,
            Text = "虚拟马老师在线教你打闪电⚡五连鞭——把下午五点半的临时需求全部抽飞！" },
        new() { Category = "柚恩 · 马头自黑", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "别以为马头没看见你刚在心里刷“姜马头”！快夸马头今天的银白短发超帅！" },
        new() { Category = "柚恩 · 马头自黑", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "马头跑得快，下班冲刺也得快！18:00 一到，柚恩蜜立刻跟着马头光速冲出公司！" },
        new() { Category = "柚恩 · 马头自黑", Expression = PetExpression.YouenShock, Effect = ComicEffectType.CsmAura,
            Text = "什么“全网最可爱的马头”，夸归夸，把“马头”两个字换成清冷美人不行吗！" },

        // --- 7. 不加糖冰美式 & 18:00 打工人续命 ---
        new() { Category = "柚恩 · 冰美式", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "早八人的命都是不加糖冰美式给的，苦一点才清醒，柚恩陪柚恩蜜撑到 18:00 下班！" },
        new() { Category = "柚恩 · 冰美式", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "为什么叫“不加糖”？因为柚恩已经够甜啦 (*¯︶¯*) 柚恩蜜快喝口水提提神！" },
        new() { Category = "柚恩 · 冰美式", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "干了这杯不加糖冰美式！双击柚恩或者看脚下信息栏，随时确认 Token 余量和下班倒计时！" },
        new() { Category = "柚恩 · 冰美式", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "冰美式不加糖，摸鱼不加量……才怪！离 18:00 越近，柚恩允许柚恩蜜多摸两分钟鱼！" },
        new() { Category = "柚恩 · 冰美式", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "省着点烧 Token，稳着点敲键盘，柚恩端着冰美式在这帮你看着时间呢 (*¯︶¯*)" },
        new() { Category = "柚恩 · 冰美式", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "下午最困的时候来一口苦苦的不加糖美式，再戳一下 Q 弹的柚恩，瞬间满血复活！" },
        new() { Category = "柚恩 · 冰美式", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "柚恩蜜记得抬头看看远方、活动活动脖子，别为了写 Bug 把自己累坏啦！" },
        new() { Category = "柚恩 · 冰美式", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "滴——打卡提醒：现在喝美式，18:00 准点关机，今天谁也别想让柚恩蜜加班！" },
        new() { Category = "柚恩 · 冰美式", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "冰块晃当晃当，下班倒计时滴答滴答，柚恩一直都在屏幕角落陪着柚恩蜜哦～" },

        // --- 8. 赤足大仙 / 裁缝钢琴 / 柚海王 & 清冷御姐反差夸夸 ---
        new() { Category = "柚恩 · 才艺日常", Expression = PetExpression.YouenShock, Effect = ComicEffectType.Sparkles,
            Text = "俗话说得好——金无赤足……哎不对不对是金无足赤！刚才那段掐掉不许给柚恩蜜切片！" },
        new() { Category = "柚恩 · 才艺日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "不准说柚恩可爱！柚恩明明是银白短发清冷御姐！（小声：好啦柚恩蜜今天也超可爱 (*¯︶¯*)）" },
        new() { Category = "柚恩 · 才艺日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "钢琴会弹、官服会自己缝、还会帮柚恩蜜盯紧 Token 余额，柚恩是不是超全能？" },
        new() { Category = "柚恩 · 才艺日常", Expression = PetExpression.YouenShock, Effect = ComicEffectType.Sparkles,
            Text = "什么“柚海王”！柚恩只是性格好、跟每个队友双播都很开心而已，才不是海王呢！" },
        new() { Category = "柚恩 · 才艺日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "好可爱啊，好喜欢努力工作的柚恩蜜 (*¯︶¯*) 下班之后一定要好好吃顿喜欢的！" },
        new() { Category = "柚恩 · 才艺日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "先别内耗啦！不是柚恩蜜的问题，是今天的需求太离谱了，深呼吸继续摸鱼！" },
        new() { Category = "柚恩 · 才艺日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "如果工作烦到不行，就想象柚恩在旁边弹一首轻快的钢琴曲，然后 18:00 光速溜走～" },
        new() { Category = "柚恩 · 才艺日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "这身白蓝露肩小裙子可是柚恩精挑细选的官服 1.0，柚恩蜜戳的时候记得轻一点哦！" },
        new() { Category = "柚恩 · 才艺日常", Expression = PetExpression.HappySquish, Effect = ComicEffectType.Sparkles,
            Text = "想和好运撞个满怀！今天柚恩蜜写的代码一把过、Token 省省的、下班准准的 (*¯︶¯*)" },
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

    public void PrefetchNow(PetConfig config, WorkCountdownInfo countdown, PetForm activeForm = PetForm.FullBody, Action<long>? onAiTokensConsumed = null)
    {
        if (config.EnableAiQuotes)
        {
            TriggerBackgroundPrefetchIfNeeded(config, countdown, activeForm, onAiTokensConsumed);
        }
    }

    public async Task<AiQuoteTestResult> TestAiQuoteAsync(PetConfig config, WorkCountdownInfo countdown, PetForm activeForm = PetForm.FullBody)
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
            var res = await FetchSingleLowTokenAiQuoteAsync(config, apiKey, countdown, activeForm);
            if (res.Success && res.Quote != null)
            {
                if (_aiBufferForm != activeForm) ClearAiCache();
                _aiBufferForm = activeForm;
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

    public PetQuote GetNextQuote(PetConfig config, WorkCountdownInfo countdown, PetForm activeForm = PetForm.FullBody, Action<long>? onAiTokensConsumed = null)
    {
        if (_aiBufferForm != activeForm)
        {
            ClearAiCache();
            _aiBufferForm = activeForm;
        }

        // 1. If AI dynamic quotes are enabled and we already prefetched one for this form, serve it with 0ms lag!
        if (config.EnableAiQuotes && _aiBuffer.TryDequeue(out var aiQuote))
        {
            TriggerBackgroundPrefetchIfNeeded(config, countdown, activeForm, onAiTokensConsumed);
            return aiQuote;
        }

        // Kick off background prefetch for next clicks if enabled
        if (config.EnableAiQuotes)
        {
            TriggerBackgroundPrefetchIfNeeded(config, countdown, activeForm, onAiTokensConsumed);
        }

        // 2. Serve from smart non-repeating shuffle bag for the active form
        if (activeForm == PetForm.Youen && config.EnableYouenPack)
        {
            return PopFromYouenShuffleBag();
        }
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

    private static readonly string[] YouenWarningLines =
    {
        "柚恩蜜手别太欠啊，再一直戳柚恩可要红温了！💢",
        "差不多得了啊柚恩蜜！再戳一下柚恩可就要开权限啦！💢",
        "警告！再戳柚恩的银白短发，就要触发「出去！」防御模式了！💢",
        "柚恩蜜别一直戳了！是不是想逼柚恩现在对你喊出去？！💢",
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

    private static readonly string[] YouenAngryOutLines =
    {
        "出去！！不想好好摸鱼的现在立刻给柚恩出去！！💢",
        "柚恩有逼你们戳吗？！啊？！柚恩有逼你们戳吗？！快停手！！💢",
        "出去！！再戳一下柚恩立刻开权限把你的鼠标指针禁言十分钟！！💢",
        "红温了！柚恩真的红温了！柚恩蜜你做的真好😡👍 快出去！！💢",
        "拆弹失败已经够气了你还一直戳！王八蛋快把鼠标挪开！！💢",
        "不许再戳啦！！再戳柚恩就把你的“想了”全部贴满屏幕然后叫你出去！！💢",
    };

    public PetQuote GetWarningQuote(PetForm form)
    {
        if (form == PetForm.Youen)
        {
            return new PetQuote
            {
                Category = "柚恩 · 红温警告",
                Expression = PetExpression.YouenShock,
                Effect = ComicEffectType.AngryHiss,
                Text = YouenWarningLines[_rng.Next(YouenWarningLines.Length)]
            };
        }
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
        if (form == PetForm.Youen)
        {
            if (escalated)
            {
                string[] esc =
                {
                    "还敢戳？！柚恩权限狗模式 MAX！立刻把柚恩蜜的鼠标拉黑出去！！💢",
                    "出去！！立刻出去！！柚恩的上岸第一剑先斩你这只乱戳的鼠标！！💢"
                };
                return new PetQuote
                {
                    Category = "柚恩 · 红温 MAX",
                    Expression = PetExpression.AngryHiss,
                    Effect = ComicEffectType.AngryHiss,
                    Text = esc[_rng.Next(esc.Length)]
                };
            }
            return new PetQuote
            {
                Category = "柚恩 · 出去！",
                Expression = PetExpression.AngryHiss,
                Effect = ComicEffectType.AngryHiss,
                Text = YouenAngryOutLines[_rng.Next(YouenAngryOutLines.Length)]
            };
        }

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
        if (form == PetForm.Youen || expr == PetExpression.YouenShock)
        {
            var yMatches = YouenBuiltInQuotes.Where(q => q.Expression == expr).ToList();
            if (yMatches.Count > 0) return yMatches[_rng.Next(yMatches.Count)];
            if (form == PetForm.Youen) return YouenBuiltInQuotes[_rng.Next(YouenBuiltInQuotes.Count)];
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

    private PetQuote PopFromYouenShuffleBag()
    {
        if (_youenShuffleBag.Count == 0)
        {
            var pool = new List<PetQuote>(YouenBuiltInQuotes);
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            _youenShuffleBag.AddRange(pool);
        }
        int lastIdx = _youenShuffleBag.Count - 1;
        var chosen = _youenShuffleBag[lastIdx];
        _youenShuffleBag.RemoveAt(lastIdx);
        return chosen;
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

    private void TriggerBackgroundPrefetchIfNeeded(PetConfig config, WorkCountdownInfo countdown, PetForm activeForm, Action<long>? onAiTokensConsumed)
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
                var res = await FetchSingleLowTokenAiQuoteAsync(config, apiKey, countdown, activeForm);
                if (res.Success && res.Quote != null && _aiBufferForm == activeForm)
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
        string m = string.IsNullOrWhiteSpace(rawModel) ? "gemini-3.5-flash-lite" : rawModel.Trim();
        if (m.StartsWith("models/", StringComparison.OrdinalIgnoreCase)) m = m["models/".Length..];
        if (m.StartsWith("google/", StringComparison.OrdinalIgnoreCase)) m = m["google/".Length..];
        if (m.Equals("deepseek-chat", StringComparison.OrdinalIgnoreCase)) m = "gemini-3.5-flash-lite";
        return m;
    }

    private async Task<AiQuoteTestResult> FetchSingleLowTokenAiQuoteAsync(
        PetConfig config, string apiKey, WorkCountdownInfo countdown, PetForm activeForm)
    {
        string sysPrompt;
        string userPrompt;
        string picked;

        if (activeForm == PetForm.Youen)
        {
            string[] youenThemes =
            {
                "happy(不加糖冰美式/早八续命/柚恩圣经暖心陪伴)",
                "shock(猜字游戏滋补大羊鞭/魅力青岛啤/竹竿插西瓜/巨大柚头/哽咽嗦面破防)",
                "angry(不许刷想了红温开权限/出去！/我有逼你们看吗)",
                "happy(虚拟曹操看新三国狂笑/马头自黑用马头自称/清冷御姐夸柚恩蜜)"
            };
            picked = youenThemes[_rng.Next(youenThemes.Length)];
            sysPrompt =
                "你是银白短发虚拟偶像桌宠「柚恩不加糖」。必须称呼用户为「柚恩蜜」，自称严格用「柚恩」（仅玩马头梗时可用「马头」）。严格只输出一行JSON:{\"e\":\"happy|shock|angry\",\"t\":\"26字以内中文台词\"}。无其他文字。";
            userPrompt =
                $"状态:{countdown.ShortSummaryForAi}。结合[{picked}]的直播梗给柚恩蜜说一句陪伴摸鱼或吐槽下班的话。";
        }
        else
        {
            var allowed = new List<string>();
            if (config.EnableJojoPack) { allowed.Add("rohan(岸边露伴/但是我拒绝)"); allowed.Add("dio(DIO/替身狂气)"); }
            if (config.EnableGundamPack) allowed.Add("gundam(高达夏亚/阿姆罗梗)");
            if (config.EnableChainsawManPack) { allowed.Add("makima(玛奇玛支配感)"); allowed.Add("power(帕瓦/电次嚣张)"); }
            if (config.EnableCatDailyPack) allowed.Add("happy(软萌猫娘)");
            if (allowed.Count == 0) allowed.Add("rohan(岸边露伴)");

            picked = allowed[_rng.Next(allowed.Count)];
            sysPrompt =
                "你是紫发猫娘桌宠Gemini。严格只输出一行JSON:{\"e\":\"标签\",\"t\":\"22字以内中文台词\"}。无其他文字。";
            userPrompt =
                $"状态:{countdown.ShortSummaryForAi}。用[{picked}]的梗和口吻说一句陪伴打工人摸鱼或吐槽下班的俏皮话。";
        }

        if (ShouldUseNativeGoogleGemini(config.AiApiUrl, apiKey))
        {
            return await FetchViaNativeGoogleGeminiAsync(config, apiKey, sysPrompt, userPrompt, picked, activeForm);
        }

        return await FetchViaOpenAiCompatAsync(config, apiKey, sysPrompt, userPrompt, picked, activeForm);
    }

    private async Task<AiQuoteTestResult> FetchViaNativeGoogleGeminiAsync(
        PetConfig config, string apiKey, string sysPrompt, string userPrompt, string picked, PetForm activeForm)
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
            ["maxOutputTokens"] = Math.Clamp(config.AiMaxTokens, 48, 256)
        };
        // Gemini 3.5+ Flash-Lite ignores or dislikes custom temperature; keep temperature for <=2.5 models only
        if (!model.Contains("3.5", StringComparison.OrdinalIgnoreCase) && !model.Contains("3.6", StringComparison.OrdinalIgnoreCase))
        {
            genConfig["temperature"] = 0.95;
        }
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

            var parsed = ParseGeneratedQuote(content, picked, activeForm);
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
        PetConfig config, string apiKey, string sysPrompt, string userPrompt, string picked, PetForm activeForm)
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

        var parsed = ParseGeneratedQuote(content, picked, activeForm);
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

    private static PetQuote? ParseGeneratedQuote(string? content, string picked, PetForm activeForm)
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
                    var (expr, fx, cat) = MapTag(tag, picked, activeForm);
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
        if (clean.Length > 48) clean = clean[..48];
        var (fallbackExpr, fallbackFx, fallbackCat) = MapTag(picked, picked, activeForm);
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

    private static (PetExpression expr, ComicEffectType fx, string cat) MapTag(string tag, string fallbackHint, PetForm activeForm)
    {
        string s = (string.IsNullOrWhiteSpace(tag) ? fallbackHint : tag).ToLowerInvariant();
        if (activeForm == PetForm.Youen)
        {
            if (s.Contains("angry") || s.Contains("出去") || s.Contains("红温"))
                return (PetExpression.AngryHiss, ComicEffectType.AngryHiss, "柚恩 · 出去！");
            if (s.Contains("shock") || s.Contains("破防") || s.Contains("羊鞭") || s.Contains("想了"))
                return (PetExpression.YouenShock, ComicEffectType.CsmAura, "柚恩 · 破防");
            return (PetExpression.HappySquish, ComicEffectType.Sparkles, "柚恩不加糖");
        }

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
