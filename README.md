# Gemini 猫娘桌面宠物 (`GeminiCatPet`)

一只融合了 **Gemini 紫发红黄异瞳猫娘 + 圆滚滚二头身粗描边软萌卫衣画风** 的 Windows 透明桌面宠物，具备 **60fps 果冻 Q 弹弹簧物理、动漫名台词五官变脸、Token 余量查询、18:00 下班实时倒计时** 功能。

![Gemini 猫娘 8 套表情贴图预览](docs/preview.png)

## 快速启动

直接双击运行：
- `启动Gemini猫娘桌宠.bat`
- 或直接运行编译好的可执行文件：`bin\Release\net7.0-windows\GeminiCatPet.exe`

## 交互玩法

| 操作 | 效果 |
| --- | --- |
| **单击猫娘** | Q 弹果冻形变回弹 + 随机冒出动漫小台词 + **仅替换脸部五官轮廓**变脸 + 漫画特效（如 JOJO「ゴゴゴゴ」、高达新人类闪电⚡） |
| **双击猫娘 / 点击悬停时的 `✦` 按钮** | 弹出「Gemini 猫猫工作台」悬浮卡片，实时显示 **距离 18:00 下班倒计时** 与 **当前 Token 余量** |
| **按住左键拖动** | 带着软糯惯性倾斜，自由拖放到桌面任意位置（自动记忆坐标） |
| **右键菜单** | 可随时点播任意动漫五官变脸（岸边露伴 / DIO / 高达 / 玛奇玛 / 帕瓦电次 / 开心猫猫）、切换置顶、打开设置 |
| **系统托盘小猫图标** | 双击快速呼出工作台卡片，右键可重置桌宠到桌面右下角或退出 |

## 8 套像素级锁定表情贴图（仅换五官，不换本体）

- `normal.png`：默认元气红黄异瞳 Gemini 猫猫
- `blink.png`：待机自然眨眼
- `happy_squish.png`：被戳 Q 弹开心眯眼猫猫 (`^ω^`)
- `jojo_rohan.png`：JOJO 岸边露伴五官（「但是，我拒绝！」）
- `jojo_dio.png`：JOJO DIO 狂气五官（「我不当打工猫啦，JOJO！」）
- `gundam_newtype.png`：高达 80 年代经典新人类严肃五官（「三倍速！」「连我爸爸都没打过我！」）
- `csm_makima.png`：电锯人玛奇玛金色同心圆支配之眼
- `csm_denji_power.png`：电锯人帕瓦十字瞳 + 电次鲨鱼牙大笑

## Token 余量接口与低耗 AI 台词配置

右键桌宠 → **⚙ 设置**（或点悬停时的 `⚙` 按钮）：
1. **Token 余量接口**：支持 **DeepSeek 官方 API**、**OpenRouter**、**OneAPI / NewAPI 中转站**、**SiliconFlow**、**自定义 JSON 接口**（任意点路径提取，如 `data.remaining_tokens`）；未填 Key 时默认提供本地/演示额度模式。
2. **低耗 AI 动态台词**：可选开启，内置 DeepSeek / Gemini Flash-Lite / OpenRouter / SiliconFlow 一键预设；采用超精简 Prompt + 默认 `max_tokens=48` + 后台静默预取（单击 0 延迟），AI 会自动返回对应动漫标签并联动切换五官表情。
3. **下班时间**：默认 `18:00`，可在设置页随时修改。
