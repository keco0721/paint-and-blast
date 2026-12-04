# Sprint 3/5 规格书：音频资产管线 + Steam 三语本地化（音频统筹 → Builder 交接单）

> **交件人**：音频统筹 / Steam 本地化负责人（Audio & Localization Director）
> **上游口径**：`docs/GDD.md` v2.0（唯一设计口径）、`docs/specs/02_PaintMechanicsAndRounds.md`（命中分发与回合规则）、`docs/specs/03_ArtDirection.md`（美术铁律，同级规范）
> **本文职责**：定义**音频资产清单与生成 Prompt**、**运行时播放契约**、**三语本地化表结构与读取契约**、**Steam 本地化落地要求**。
> **本单不产出**：`.unity` / `.prefab`、C# 实现代码（交 Builder 按 §8 步骤落地）、AI 生成素材本身（交执行者按 `docs/audio/PromptLibrary.md` 生成）。
> **关联文档**：`docs/audio/PromptLibrary.md`（**可直接复制的生成清单与 Prompt 库**）、`docs/Architecture.md`、`.trae/rules/project_rules.md`、`docs/skills/skill_03_physics_comedy.md`、`docs/skills/skill_06_qa_auditor.md`

---

## 0. 两条不可协商的铁律

### 0.1 音频铁律（A 线）

| # | 铁律 | 判定标准（可自检） |
|:--|:--|:--|
| **A1 喜剧优先** | 音频的第一职责是**放大物理喜剧反差**，不是写实。 | 每个音效必须能回答"玩家听到它时，画面上正在发生什么更好笑的事"；答不上来 = 不做 |
| **A2 零硬编码** | 音频资源与音频映射**禁止**写进 C# 字符串常量或场景引用硬链。 | 资源按 `PB_SFX_<category>_<action>` 命名，运行时按**语义键**解析；缺资源静默跳过不报错 |
| **A3 三语齐备** | 短语音必须 zh / en / ja **三条同时入库**。 | 缺任一语言 = 不予入库（Steam 审核与多语言完整性） |

> **A1 展开**：GDD T2 写明"笑点来自物理结果与创作意图相反，而不是文本梗"。因此**禁止**用旁白/台词制造笑点，台词只能做**点缀**（≤1.6 秒），大笑点必须由 SFX 承担（枪管断裂、滑稽击飞两类为主）。

### 0.2 本地化铁律（L 线）

| # | 铁律 | 判定标准（可自检） |
|:--|:--|:--|
| **L1 字形先行** | **中日文没有现成字形资源就会显示为空白/豆腐块**，字体资产是本地化的**第一道工序**，不是收尾工作。 | 缺 CJK 字体 → 判为阻塞级缺陷（不是"文案没翻"） |
| **L2 单一真值** | 所有 UI 文案只存在于 `Assets/StreamingAssets/Configs/Localization.json`，**禁止**在 TMP 组件上手打中文。 | 组件里出现硬编码中文字符串 = 返工 |
| **L3 三语等价** | 每个 key 的 zh / en / ja 三条必须**语义等价**，不是三份独立文案。 | 缺语 / 语气强度不一致 = 返工 |

---

## 1. 音频资产总览

| 类别 | 数量 | 生成工具 | 落盘 | 规格书 |
|:--|:--|:--|:--|:--|
| BGM | 17 首 | **Suno** | `Assets/Audio/BGM/PB_BGM_*.ogg` | `docs/audio/PromptLibrary.md` §1 |
| SFX | 50 条 | **ElevenLabs Sound Effects** | `Assets/Audio/SFX/PB_SFX_*.wav` | 同上 §2 |
| 短语音 | 22 条 × 3 语言 = 66 个 | **ElevenLabs Voice Design** | `Assets/Audio/Voice/PB_VO_*.wav` | 同上 §3 |
| 混音 | 1 Master + 3 子分组 | Unity AudioMixer | `Assets/Audio/Mix/PB_MIX_Master.mixer` | 本文 §2.3 |

### 1.1 命名即契约（A2 的落地）

```text
PB_BGM_<scene>_<variant>_v01.ogg      例：PB_BGM_combat_low_gravity_v01.ogg
PB_SFX_<category>_<action>_v01.wav    例：PB_SFX_barrel_break_voxel_v01.wav
PB_VO_<character>_<emotion>_<lang>_v01.wav  例：PB_VO_kill_win_zh_v01.wav
```

> `<variant>` 一律使用 `RoundRulesConfig.json → variants[].key` 的实值（`gift_exchange` / `blind_drawing` / `low_gravity` / `giant_horror` / `one_stroke`），**禁止**使用设计文档里的旧称（`gift_swap` / `blackout_draw` / `giant_gun`）。

- **运行时映射规则**：`AudioManager` 持有一个 `AudioClip[]`（在 Inspector 里整包拖入），播放时用 `clip.name` 去掉 `PB_SFX_` 前缀与 `_v01` 后缀，得到**语义键**，再查表。
- 因此**不需要**为每个音效新增配置文件字段（避免与 `project_rules.md` §4 的"数据驱动"精神冲突，也避免 48 个字段的手工同步）。
- **缺资源行为**：查不到键 → 静默跳过（**禁止** `NullReferenceException`、禁止打 `Debug.LogError` 刷屏）。这与 `Trae_Prompts_AllInOne.md` Step 5.3 的 `SimpleAudioManager` 约定一致。

### 1.2 响度标准

| 轨道 | 目标 | 峰值 |
|:--|:--|:--|
| BGM 母带 | −16 LUFS | ≤ −1 dBTP |
| SFX 常规 | −18 LUFS | ≤ −3 dBTP |
| SFX 关键（爆炸/断裂） | −14 LUFS | ≤ −2 dBTP |
| 人声 | −16 LUFS | ≤ −3 dBTP |

- **Ducking（侧链）**：开火/爆炸/断裂/击杀提示触发时 BGM 降 **4 dB**，升 120 ms，落 400 ms；同帧多次触发**不叠加**衰减。
- **同类限流**：同语义键 80 ms 内最多 2 个实例；超出按 30% 随机音量丢弃，防止 8 人混战糊成噪音墙。

---

## 2. BGM 编排规则

### 2.1 阶段 → 曲目映射（与 `RoundRulesConfig.json.phases` 对齐）

| 阶段 / 场景 | 曲目 ID | 切换方式 |
|:--|:--|:--|
| 主菜单 | BGM-01 | 淡入 1.5 s |
| 大厅 | BGM-02 | 交叉淡化 0.8 s |
| 规则抽取 RuleSelect | BGM-03（stinger） | 硬切进 |
| 灵魂画手 Drawing | BGM-04 | 交叉淡化 0.5 s |
| ↳ 熄灯盲画变体 `blind_drawing` | BGM-09 | 硬切（能量差要明显） |
| ↳ 一笔画变体 `one_stroke` | BGM-10 | 硬切 |
| ↳ 互赠礼物变体 `gift_exchange` | BGM-17 | 硬切 |
| 亮剑登场 Showcase | BGM-05（stinger） | 硬切进 |
| 颜料大乱斗 Combat | BGM-06 | 硬切（战斗需要瞬时起势） |
| ↳ 低重力变体 `low_gravity` | BGM-07 | 硬切 |
| ↳ 巨物变体 `giant_horror` | BGM-08 | 硬切 |
| ↳ 互赠礼物变体 `gift_exchange` | BGM-17 | 硬切 |
| 击杀特写 | BGM-11（stinger） | 叠加在 Combat 曲上，不打断 |
| 回合结算 RoundEnd | BGM-12 | 交叉淡化 0.5 s |
| 美术馆颁奖 GalleryEnd | BGM-13 | 交叉淡化 0.8 s |
| 对局胜利 / 失败 | BGM-14 / BGM-15 | 硬切 |
| 3 连击及以上 | BGM-16（stinger） | 叠加，不打断 |

> **变体曲辨识度验收**：BGM-07/08/09/10/17 必须与 BGM-06 一耳朵可分辨（不同律动 + 不同配器），否则玩家会以为没换歌。验收时盲听 3 秒判别。
> **变体覆盖检查**：`RoundRulesConfig.variants[]` 共 6 个 key，`standard` 无专属曲（复用 BGM-04/06），其余 5 个各有专属曲——`gift_exchange`→BGM-17、`blind_drawing`→BGM-09、`low_gravity`→BGM-07、`giant_horror`→BGM-08、`one_stroke`→BGM-10，**不缺项**。

### 2.2 战斗曲结构要求

- 战斗曲必须有 **一个完整 8 小节 riff 段落**作为循环核心；核心旋律 ≤ 4 个音（观众能跟哼 = 直播传播点，GDD T3）。
- BGM-06 建议作为**全局战斗底噪级存在**：音量基准 −6 dB 相对 UI 提示音，让 SFX 成为主角。

### 2.3 混音分组

```text
PB_MIX_Master.mixer
├── Master        （总线限幅 ≤ −1 dBTP）
├── Music         （BGM，Ducking 接收端）
├── SFX           （常规与关键音效分层，关键音效单独放 Ducking 旁路）
└── Voice         （短语音，播放时对 Music 再降 3 dB）
```

- **循环点验收**：每首 BGM 在 Unity 内循环 ≥ 3 圈听不出接缝（尤其底鼓是否跨接缝错位）。
- **禁止**把 Suno 3 分钟原始文件直接进包：必须按 `docs/audio/PromptLibrary.md` §5.2 剪辑为 6~40 秒循环段。

---

## 3. SFX 触发映射（事件 → 语义键）

> **语义键 = 文件名去掉 `PB_SFX_` 前缀与 `_v01` 后缀**。运行时用 §1.1 规则解析。

| 触发事件 | 语义键 | 备注 |
|:--|:--|:--|
| 画板落笔（1px/2px/3px） | `brush_small_detail` / `brush_wide_on_paper` | 按笔刷尺寸切换 |
| 右键擦除画布 | `brush_eraser_rub` | |
| 选中颜料（按压罐） | `paint_squeeze_tube_metal` | |
| 颜料耗尽（退化为裸管） | `paint_tube_empty_air` | 配合 `barrel_dry_click` |
| 画布清空 / 回合重置 | `brush_paper_rip` | |
| 确认作品 | `brush_tap_canvass` | |
| 开火 · 朱红 | `fire_crimson_pop` | |
| 开火 · 钴蓝 | `fire_cobalt_pew` | |
| 开火 · 明黄 | `fire_lemon_bloop` | |
| 开火 · 翠绿 | `fire_green_squelch` | |
| 开火 · 炭黑 | `fire_charcoal_clank` | |
| 开火 · 纯白 | `fire_white_puff` | |
| 开火 · 像素剥落 | `pixel_peel_shed` | 3 变体随机轮播，音量 −6 dB |
| 命中玩家 | `hit_body_splat` | |
| 命中墙面/地面 | `hit_wall_splat` | |
| 枪管断裂 | `barrel_break_voxel` | **音量 −6 dB**；配 `barrel_break_snap` 叠层 |
| 断节飞出 / 落地 | `barrel_fragment_flight` / `barrel_fragment_land` | |
| 朱红爆炸击退 | `knockback_whoomph_fly` + `knockback_boing_launch` | 爆炸音 + 击飞音叠层 |
| 炭黑重击击退 | `knockback_whoomph_fly` | |
| 明黄蹦床弹飞 | `bounce_pad_spring` + `knockback_bounce_hum` | |
| 钴蓝失控滑移 | `knockback_slide_squeak` | |
| 撞墙 | `knockback_wall_bonk` | |
| 落地 / 空中翻滚 | `knockback_land_fall` / `knockback_tumble_roll` | |
| 生成冰面 | `ice_form_crackle` | |
| 生成腐蚀区 | `corrosion_bubble` | 循环音，音量 −12 dB |
| 生成炭黑掩体 | `cover_block_form` | |
| 擦除地板 | `floor_tile_erase` | |
| 幽灵画笔投掷 | `ghost_paint_throw` | 音量 −6 dB |
| UI 点击 / 悬停 | `ui_click_soft` / `ui_hover_tick` | |
| 倒计时 | `countdown_tick` / `countdown_final_beep` | |
| 击杀提示 | `kill_confirm_chime` | |
| 回合开始 | `round_start_horn` | |
| 互赠分配（拿到别人的枪） | `gift_swap_handoff` | Drawing 结束、循环右移分配瞬间 |
| 互赠揭晓（亮剑） | `gift_swap_reveal` | Showcase 揭晓"这是谁的怪物" |

### 3.1 短路触发（开火即播，不等命中）

> **关键节奏决策**：开火音在**开火瞬间**播放（不等命中），命中音在**命中瞬间**播放。二者若合并，开火的爽感会被网络延迟拖掉。

### 3.2 备用 / 条件触发语义键（补足 50 条注册表）

> 上表是**主触发路径**；下列 8 条是**条件分支 / 随机变体**，同样属于 S5「命名即契约」的注册范围，**实现时必须一并接线**，否则会变成"生成了但永远不响"的死资源。

| 语义键 | 触发条件 | 说明 |
|:--|:--|:--|
| `paint_squeeze_tube_soft` | 选中颜料（塑料软管外观变体） | 与 `paint_squeeze_tube_metal` 二选一，按皮肤外观随机 |
| `paint_scoop_bucket` | 从颜料桶取料 | 补给 / 续画时的备选供给音 |
| `paint_drip_nib` | 笔尖挂色落滴 | 落笔时低概率随机播，音量 −6 dB |
| `paint_bucket_pour` | 朱红爆炸地面残留 | 爆炸落点的宽幅泼溅 |
| `brush_dip_and_flick` | 切换笔刷 / 蘸色 | 笔刷尺寸变更时播 |
| `brush_scrape_dry` | 干笔擦划 | 画布像素不足时的干涩笔感，替换正常笔触音 |
| `brush_stir_palette` | 调色 | 选择新颜料时的搅拌音 |
| `knockback_double_bounce` | 二次弹跳 | 击退落地后的第二次小弹，替代 `knockback_bounce_hum` |

> **注册表完整性自检**：`PromptLibrary.md` §2 共 50 条语义键 = §3 主触发表 42 条 + 本表 8 条，**无遗漏、无重复**。

---

## 4. 短语音规则

| 项 | 规则 |
|:--|:--|
| 时长 | ≤ 1.6 s（超长即视为旁白，不合格） |
| 触发 | 点缀层，**不承载规则信息**（规则信息一律走 UI 文本） |
| 同类限流 | 同语义键 1.5 s 内不重复；同类情绪 3 s 内不重复 |
| 音量 | −10 dB 相对主 SFX；播放时 BGM 降 3 dB |
| 语言 | 按当前游戏语言取对应 `PB_VO_*_<lang>.wav`；**缺失则静默跳过**（不回落成中文，避免语言混杂） |

---

## 5. 本地化运行时契约

### 5.1 配置表结构（已落地）

**文件**：`Assets/StreamingAssets/Configs/Localization.json`（`version 0.2.0`）
**规模**：`strings` **244 条**（id 1~244，连续）+ `awards` 7 条 + `voiceLines` 22 条 + `achievements` 10 条。

```jsonc
{
  "version": "0.2.0",
  "defaultLanguage": "zh-Hans",
  "languages": [ "zh-Hans", "en", "ja" ],
  "strings": [
    { "id": 1, "key": "app.title", "zhHans": "颜料大乱斗", "en": "Paint & Blast", "ja": "ペイント＆ブラスト" }
  ],
  "awards": [
    { "id": 0, "key": "most_abstract_artist",
      "zhHans": "最抽象画家", "en": "Abstract Art Purist", "ja": "抽象画の支配者",
      "descZhHans": "用最少的像素完成了一次击杀", "descEn": "...", "descJa": "..." }
  ],
  "voiceLines": [
    { "id": 1, "key": "vo_fire_kia", "trigger": "fire_generic", "emotion": "excited",
      "zhHans": "嘿！看招！", "en": "Hey, watch this!", "ja": "ほらよ、こっちだ！" }
  ],
  "achievements": [
    { "apiName": "ABSTRACT_ARTIST", "hidden": false,
      "nameZhHans": "最抽象画家", "nameEn": "Abstract Art Purist", "nameJa": "抽象画の支配者",
      "descZhHans": "...", "descEn": "...", "descJa": "..." }
  ]
}
```

**四张表的职责边界（互不重叠）**：

| 表 | 内容 | 真值归属 |
|:--|:--|:--|
| `strings[]` | 全部 UI 文案（按钮 / HUD / 提示 / 播报） | 本文件 |
| `awards[]` | 搞笑颁奖称号 + 副标题 | 本文件（**判定指标不在此**） |
| `voiceLines[]` | 二次元短语音台词（三语） | 本文件（与 `docs/audio/PromptLibrary.md` §3.2 逐字一致） |
| `achievements[]` | Steam 成就的显示名与描述 | 本文件（`apiName` 一旦提交 Steam 后**不可改**） |

> **`achievements[].apiName` 是不可变契约**：SteamWorks 侧按 `apiName` 索引成就，发布后改名等于换成就（玩家的成就进度会丢）。因此 `apiName` 一律用 **ASCII 大写 + 下划线**（≤ 64 字符），**显示名**才做本地化。

**结构约束（JsonUtility 兼容）**：

- 顶层必须是**对象**，不得是数组；**禁止** `Dictionary`、**禁止**多态/基类字段。
- 字符串表为**平铺数组 + `id` 索引**；`key` 是**唯一业务主键**，程序一律按 `key` 取值，`id` 仅用于稳定排序与增量更新。
- 字段名固定为 `zhHans` / `en` / `ja`（**不可用 `zh-CN` 等带连字符的字段名**，C# 标识符非法）。
- 占位符统一 `{0} {1}`（`string.Format` 风格），**禁止**用 `{}` 或 `$` 模板。

### 5.2 读取与取值（交 Builder）

**新增脚本**：`Assets/Scripts/Config/LocalizationData.cs`（命名空间 `PaintBlast.Config`）

```csharp
// 目标 API（签名不得在实现中擅改）
public static class LocalizationData
{
    public static void LoadFromStreamingAssets();
    public static string Get(string key);                                   // 当前语言
    public static string Get(string key, string language);                 // 指定语言
    public static string Format(string key, params object[] args);         // 占位符替换
    public static string GetAwardTitle(string awardKey, string language);   // awards[] 取值
    public static string GetAwardDescription(string awardKey, string language);
    public static string GetVoiceLine(string voiceKey, string language);   // voiceLines[] 取值
    public static string GetAchievementName(string apiName, string language);
    public static string GetAchievementDescription(string apiName, string language);
    public static SystemLanguage CurrentLanguage { get; }
}
```

**回退链（必须严格按此顺序）**：

```text
当前语言 → defaultLanguage(zh-Hans) → 返回 key 本身（界面上直接显示 key，便于 QA 发现漏翻）
```

> **禁止**回退到"英文"作为第二级（玩家看英文 = 中文玩家看不懂）；回退到默认语言是对的，因为默认语言是本项目母语。

### 5.3 语言检测

```text
1. 玩家在设置里手动选择的语言（最高优先级，持久化到 PlayerPrefs）
2. Steam 客户端语言（SteamAPI.GetAvailableLanguages() / GetCurrentUILanguage()）
3. 系统语言 Application.systemLanguage（ChineseSimplified→zh-Hans, English→en, Japanese→ja）
4. defaultLanguage = zh-Hans
```

- Steam 环境下**优先用 Steam 的语言**而非系统语言（玩家装了中文 Steam 但系统是英文的情况很常见）。
- 切语言**必须即时生效**（不重启）：所有 TMP 组件监听语言变更事件重新取值。

### 5.4 字体资产铁律（L1，阻塞级）

| 项 | 要求 |
|:--|:--|
| 字体 | 引入 **Noto Sans SC**（简）+ **Noto Sans JP**（日）两套，或直接用 **Source Han Sans / Noto Sans CJK** 一套覆盖简日（推荐，体积更省） |
| TMP Font Asset | 以 Noto Sans CJK 为**主** Font Asset（Dynamic 模式，Atlas 2048，Material Atlas Populate Dynamic） |
| Fallback | 把另一套 CJK 字体加入 `Fallback Font Asset List`；再把 **Latin（默认 Arial）** 置于最后作为兜底 |
| 默认 Arial | **不覆盖**：Arial 作为 Fallback 保留，专门渲染 ASCII 与昵称里的拉丁字符，避免为了西文而额外打包一套字体 |
| 字重 | UI 统一 Bold/Heavy（对应 `ArtPalette.json.fontStyle` 的 rounded bold comic 方向），日文注意**字重不要过细**，小字号假名会糊 |

> **不做这一步的后果**：TMP 默认字体不含中日文字形 → 中文/日文在游戏里显示为**空白或豆腐块 □**，且**编译期不报错**（QA 必须专门检查，见 §8）。

### 5.5 排版与溢出

| 风险 | 处理 |
|:--|:--|
| 英文比中文长 40~60% | 所有 TMP 组件用 `Overflow`（Overflow / Ellipsis 按场景选），**禁止**固定宽度硬截 |
| 日文长句 | 日文文本框宽度按 **1.15 倍**中文预留；按钮文案优先用短词 |
| 日文禁则 | TMP 开启日文自动换行（Text 语言设为 Japanese），避免行首出现 `。」「、」` |
| 数字与单位 | 秒数直接写数字不写单位（`剩余 12` 比 `剩余 12 秒` 省空间，且三语通用）；单位词条已备（`common.second`）供需要处使用 |
| 玩家昵称 | Steam 昵称可能含任意 Unicode → 必须走 Fallback 字体链 + 超长截断（末尾省略号） |

### 5.6 IME 输入（中文/日文玩家名）

- 若玩家名可输入，TMP InputField 需启用 **Windows IME 支持**（Input System 包的 `Windows IME Support` 组件，或在 Input Manager 模式下确认系统 IME 兼容）。
- 日文输入需支持 **かな→漢字 转换**，Unity 原生 TMP 对 IME 的支持在 Windows 上可用，**macOS/Linux 走 Steam Deck/桌面端需实测**。
- **首版可规避**：玩家名直接取 Steam 昵称，**不做自定义输入**，即可跳过 IME 风险（建议首版采用此方案，v1.1 再开自定义输入）。

---

## 6. 三语覆盖范围与键映射

### 6.1 键命名空间

> 条数与 `Localization.json → strings[]` 的实际分布一一对应（合计 **244** 条，id 1~244 连续）。**改键即改条数**，改完必须回写本表。

| 前缀 | 内容 | 条数 |
|:--|:--|:--|
| `app.` / `common.` | 标题、通用按钮、通用词条 | 32（5 + 27） |
| `menu.` / `lobby.` | 主菜单、大厅、连接状态 | 25（8 + 17） |
| `match.` / `phase.` | 赛程、阶段名与说明 | 25（13 + 12） |
| `paint.` | 6 颜料名 / 效果 / 一句提示 | 18 |
| `variant.` | 6 整活回合名 / 播报 / 说明 | 19 |
| `draw.` / `combat.` / `killcam.` / `roundend.` / `gallery.` | 阶段内 UI | 67（20 + 24 + 4 + 10 + 9） |
| `award.` / `countdown.` / `hud.` / `toast.` / `settings.` / `controls.` / `steam.` | 通用 HUD 与系统 | 58（4 + 5 + 7 + 11 + 13 + 12 + 6） |

### 6.2 与配置表的键映射（**代码 join 依据**）

| 配置来源 | 配置中的 `key` | 本地化键 |
|:--|:--|:--|
| `PaintsConfig.json` → `paints[].key` | `crimson_blast` … `eraser_white` | `paint.<key>.name` / `.effect` / `.tip` |
| `RoundRulesConfig.json` → `variants[].key` | `standard` / `gift_exchange` / `blind_drawing` / `low_gravity` / `giant_horror` / `one_stroke` | `variant.<key>.name` / `.announce` / `.desc` |
| `RoundRulesConfig.json` → `phases[].key` | `RuleSelect` / `Drawing` / `Showcase` / `Combat` / `RoundEnd` / `GalleryEnd` | `phase.rule_select.name` …（**注意：本表用 snake_case，配置用 PascalCase，需按下表硬映射**） |
| `RoundRulesConfig.json` → `awards[].key` | `most_abstract_artist` … `paint_flood` | `awards[]` 数组中同 `key` 的条目（另有 2 条 GDD 专属项尚未在 RoundRules 中立项，见 §9 Q1） |

**阶段键硬映射表**（写进 `LocalizationData` 的静态映射，不要靠字符串转换）：

| 配置 key | 本地化前缀 |
|:--|:--|
| `RuleSelect` | `phase.rule_select.` |
| `Drawing` | `phase.drawing.` |
| `Showcase` | `phase.showcase.` |
| `Combat` | `phase.combat.` |
| `RoundEnd` | `phase.round_end.` |
| `GalleryEnd` | `phase.gallery_end.` |

### 6.3 搞笑颁奖称号（`awards[]`，7 条）

| id | key | 中文 | English | 日本語 |
|:--|:--|:--|:--|:--|
| 0 | `most_abstract_artist` | 最抽象画家 | Abstract Art Purist | 抽象画の支配者 |
| 1 | `newtons_nemesis` | 牛顿宿敌 | Newton's Nemesis | ニュートンの天敵 |
| 2 | `tofu_architecture_master` | 豆腐渣工程大师 | Master of Tofu Architecture | 豆腐建築マスター |
| 3 | `fragile_master` | 细长枪王 | Needle Gun Sovereign | 細身銃の王 |
| 4 | `paint_flood` | 颜料洪水 | Paint Flood | ペンキ大洪水 |
| 5 | `floor_cleaner` | 地板清道夫 | Floor Metic | 床掃除マスター |
| 6 | `paint_bucket` | 行走的颜料桶 | Walking Paint Bucket | 歩く絵の具缶 |

- **每条附 1 句解释文案**（`descZhHans` / `descEn` / `descJa`），用于颁奖卡片的副标题，解释"这个奖是按什么数据评的"（避免玩家看不懂自己在被嘲笑什么）。
- **判定指标不写在本表**：奖项的 `metric` / `compare` 仍以 `RoundRulesConfig.json → awards[]` 为**唯一真值**，本表只负责展示文本，运行时按 `key` join。
- **id 5 / 6 暂不可颁发**：`floor_cleaner` / `paint_bucket` 出自 GDD §5.2，但 `RoundRulesConfig.json` 未立项（无 `metric`），运行时**按 RoundRules 的 5 条遍历**，本表这 2 条只作文案储备。

### 6.4 Steam 成就（`achievements[]`，10 条）

| apiName | 中文 | English | 日本語 | hidden |
|:--|:--|:--|:--|:--|
| `FIRST_ELIMINATION` | 首次淘汰 | First Elimination | 初撃破 | 否 |
| `ABSTRACT_ARTIST` | 最抽象画家 | Abstract Art Purist | 抽象画の支配者 | 否 |
| `NEWTONS_NEMESIS` | 牛顿宿敌 | Newton's Nemesis | ニュートンの天敵 | 否 |
| `TOFU_ARCHITECT` | 豆腐渣工程大师 | Master of Tofu Architecture | 豆腐建築マスター | 否 |
| `NEEDLE_GUN_SOVEREIGN` | 细长枪王 | Needle Gun Sovereign | 細身銃の王 | 否 |
| `PAINT_FLOOD` | 颜料洪水 | Paint Flood | ペンキ大洪水 | 否 |
| `FLOOR_METER` | 地板清道夫 | Floor Metic | 床掃除マスター | **是** |
| `WALKING_PAINT_BUCKET` | 行走的颜料桶 | Walking Paint Bucket | 歩く絵の具缶 | **是** |
| `SELF_DESTRUCT` | 自爆艺术家 | Self-Destruct Artist | 自爆アーティスト | 否 |
| `IRON_CANVAS` | 九局全勤 | Iron Canvas | 鉄の画板 | 否 |

- **与 `awards[]` 的关系**：前 5 条直接对应 `awards[]` 的 5 个可颁发项（称号天然适合当成就名）；`FLOOR_METER` / `WALKING_PAINT_BUCKET` 对应尚未立项的 id 5/6，故 `hidden = true`（未达成前不在成就列表显示），立项后改为 `false`。
- **`apiName` 一经提交 Steam 不可改**（改名 = 换成就 = 玩家进度清零），因此只允许 ASCII 大写 + 下划线；**中文/英文/日文只改显示名**。
- **三语显示名长度**：Steam 成就显示名上限 **128 字节**（UTF-8），描述上限 **512 字节**。当前 10 条均在限内（日文最长 `Master of Tofu Architecture` 对应日文 `豆腐建築マスター`，余量充足）。
- **落地时机**：成就解锁用 `SteamUserStats.SetAchievement(apiName)`，**按当前语言上报本地化显示名**（Steam 客户端按其自身语言拉取；游戏内展示则用 `Localization.json` 的当前语言）。

---

## 7. Steam 本地化专项

| # | 项 | 要求 |
|:--|:--|:--|
| **S-1** | 客户端语言检测 | 用 Steam 提供的 UI 语言覆盖系统语言（§5.3） |
| **S-2** | 大厅语言标记 | 用 `SteamMatchmaking.SetLobbyData` 写入 `language` 键（值为 Steam 语言码），供好友按语言筛选房间 |
| **S-3** | 好友邀请 | `SteamFriends` 邀请 + 大厅 `InviteRequested` 回调，文案走本地化（`steam.invite_friend`） |
| **S-4** | 商店页 | 至少准备**简中 / 英文 / 日文**三套商店页文案（标题、副标题、简介、FAQ）；Steam 支持"商店页语言"与"游戏内语言"分离 |
| **S-5** | 成就 | 成就名称与描述**同样三语**，已随 `awards[]` 一起落在 `Localization.json → achievements[]`（10 条，见 §6.4）；`apiName` 为 ASCII 不可变契约 |
| **S-6** | Steam Deck | 三语字体包在 Steam Deck（Linux）上必须可用；**禁止**依赖系统字体，必须内嵌 |
| **S-7** | 昵称与聊天 | 昵称走 Fallback 字体链（§5.5）；聊天若开放，需长度限制与敏感词过滤（低优先级） |
| **S-8** | 配置版本 | 多语言表纳入 `configVersion` 校验串（见 `02` 规格 §6），**三语客户端版本不一致时拒绝开局**，避免一端显示 key 一端显示文案 |

> **S-8 特别说明**：`Localization.json` 的 `version` 必须并入 Host 广播的 `configVersion` 拼接串（与 `PaintsConfig` / `MatchTuning` / `RoundVariantsConfig` 同级），否则会出现"客户端漏了某个 key → 界面显示 key 字符串"的脏档。
> **当前 `version = 0.2.0`**：本表已从 231 条扩到 244 条并新增 `voiceLines` / `achievements`，**版本号已递增**，宿主与客户端必须同步升级。

---

## 8. 交付验收清单

**音频层**
- [ ] 17 首 BGM 齐备，已剪辑为循环段，循环 3 圈无接缝，母带 −16 LUFS
- [ ] 5 个变体曲（07/08/09/10/17）各自对应一个 `RoundRulesConfig.variants[].key`，不缺项
- [ ] 50 条 SFX 齐备，单条 ≤ 3 s，无音乐/旋律/人声（A1/S1）
- [ ] 22 条短语音 × 3 语言 = 66 个文件齐备，每条 ≤ 1.6 s
- [ ] `Assets/Audio/manifest.json` 已登记全部条目（工具、模型、原始 Prompt、时长、生成时间、ID）
- [ ] 音效语义键与 §3 触发映射表逐字一致
- [ ] 缺资源时静默跳过，不抛异常、不刷错误日志

**本地化层**
- [ ] `Localization.json` 可被 `JsonUtility` 解析（平铺数组 + id 索引 + 三语字段）
- [ ] `strings` 244 条 id 连续、三语条数一致、无空字段、无重复 key
- [ ] `voiceLines` 22 条与 `docs/audio/PromptLibrary.md` §3.2 语义键逐字一致
- [ ] `achievements` 10 条 `apiName` 全为 ASCII 且唯一；三语显示名/描述无空字段
- [ ] 所有 UI 文案来自本地化表，**TMP 组件内无硬编码中文**
- [ ] CJK 字体资产已导入并配置 Fallback 链（中/日/拉丁三层）
- [ ] 切语言即时生效，无需重启
- [ ] 英文/日文长文案不溢出（全部 TMP 用 Overflow）
- [ ] 大厅语言标记、商店页三语文案、配置版本校验含本地化版本（当前 `0.2.0`）

---

## 9. 开放问题（需架构 / 策划回写）

| # | 问题 | 背景 | 建议 |
|:--|:--|:--|:--|
| **Q1** | `RoundRulesConfig.json → awards[]` 只有 5 条，GDD §5.2 还有 **地板清道夫**（擦除地板最多）与 **行走的颜料桶**（受击溅射颜色最多） | 两处口径不一致 | 本地化表已按 **7 条**全量准备；请架构 Agent 在 `RoundRulesConfig.json` 补齐 id 5/6 并确认 metric（建议 `MaxFloorTilesErased` / `DistinctPaintSplatterCount`） |
| **Q2** | 回合变体的 `key` 在 `02` 规格与 `RoundRulesConfig.json` 中不一致（`normal/gift_swap/blackout_draw/low_gravity/giant_gun/one_stroke` vs `standard/gift_exchange/blind_drawing/low_gravity/giant_horror/one_stroke`） | 两份文档沿革不同 | 本地化表以 **`RoundRulesConfig.json` 实际文件**为准；建议 `02` 规格回写对齐 |
| **Q3** | 短语音是否做成**玩家可见字幕** | 影响工作量与 UI | 建议 v1 只做**听觉点缀 + 可选字幕开关**（`settings.subtitles` 已备好文案）；三语台词已落 `Localization.json → voiceLines[]`（22 条），字幕功能随时可开 |
| **Q4** | 音乐/音效/语音各自独立音量是否进设置页 | 影响 `PB_MIX_Master.mixer` 分组 | 已按 Music / SFX / Voice 三分组预留（§2.3），可直接做 |

> **回写要求**：结论确定后同步更新 `docs/GDD.md`（§5.2 颁奖称号）与 `docs/specs/02_PaintMechanicsAndRounds.md`，保持"设计口径单一来源"。

---

## 10. 交付顺序建议（交 Builder 按原子步执行）

| 步 | 产出 | 前置 |
|:--|:--|:--|
| 1 | `Assets/Scripts/Config/LocalizationData.cs`（纯 C#，`JsonUtility` 加载 + `Get`/`Format` + 回退链） | 无 |
| 2 | 语言检测与切换（设置项 + `PlayerPrefs` + 变更事件） | 步 1 |
| 3 | CJK 字体资产导入 + TMP Font Asset / Fallback 配置（**Editor 步骤清单**，不手改 `.unity`） | 无（可与步 1 并行） |
| 4 | `Assets/Scripts/Combat/SimpleAudioManager.cs` 扩展：语义键解析 + Ducking + 限流 + 缺资源静默跳过 | 无 |
| 5 | 阶段 → BGM 编排（`MatchStateMachine` 切阶段时切曲） | 步 4 |
| 6 | SFX 触发点接入（开火/命中/断裂/击退/地面效果/UI） | 步 4 |

> 每步结束按 `Trae_Master_Playbook.md` §五 的黄金公式执行，**每次只生成 1~2 个脚本**，Unity 编译零报错后再推进下一步。
