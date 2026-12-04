# 《Paint & Blast》音频生成 Prompt 库 v1.0（Audio Prompt Library）

> **文档定位**：音频统筹（Audio Director）维护的**可直接复制粘贴的标准化生成清单**。BGM 一律走 **Suno**，音效/语音一律走 **ElevenLabs**。
> **上游口径**：`docs/GDD.md` v2.0（玩法与 6 颜料 / 6 回合变体）、`docs/specs/02_PaintMechanicsAndRounds.md`（数值与命中分发）、`docs/specs/03_ArtDirection.md`（色板与风格铁律）、`Assets/StreamingAssets/Configs/*.json`（配置真值）。
> **配套规格**：`docs/specs/04_AudioAndLocalization.md`（运行时契约、响度标准、触发映射、本地化规范）。
> **风格铁律**：**日系青春 × 涂鸦 × 派对喜剧**。基调 = 明亮、躁、弹跳感、不严肃；**禁止**阴森、史诗、写实交响、恐怖、忧郁。
> **使用方式**：复制 `<PROMPT>` 区块 → 替换 `{{}}` 占位符 → 执行 → 登记 `Assets/Audio/manifest.json` → 按 §5 验收。

---

## 0. 全局规范（三段式 + 命名 + 落盘）

### 0.1 落盘目录与命名

```text
Assets/Audio/
├── BGM/       PB_BGM_<scene>_<variant>_v01.ogg      # Suno 产出，剪辑后落盘
├── SFX/       PB_SFX_<category>_<action>_v01.wav     # ElevenLabs Sound Effects
├── Voice/     PB_VO_<character>_<emotion>_<lang>_v01.wav  # ElevenLabs TTS / Voice Design
├── Mix/       PB_MIX_Master. mixer / 子分组 .mixer
└── manifest.json   # 逐条登记：工具、模型、原始 Prompt、生成时间、时长、seed/ID
```

- 前缀：`PB_BGM` / `PB_SFX` / `PB_VO`；**资产名一律小写下划线**，禁止空格与中文（跨平台打包与 Steam Deck 文件系统安全）。
- **版本号后缀 `_v01`**：改版不覆盖旧文件，旧文件进 `Assets/Audio/_Archive/`。
- **BGM 落 `.ogg`**（体积约为 wav 的 1/4，解码开销可接受）；**SFX / Voice 落 `.wav`**（需要极低延迟与随机化处理）。

### 0.2 响度与混音标准（硬性）

| 轨道 | 目标响度 | 峰值 | 说明 |
|:--|:--|:--|:--|
| BGM 母带 | **−16 LUFS** 积分响度 | ≤ −1 dBTP | 统一母带处理，避免每首音量跳变 |
| SFX 常规 | −18 LUFS | ≤ −3 dBTP | 峰值控制，避免多声源叠加削波 |
| SFX 关键（爆炸/断裂） | −14 LUFS | ≤ −2 dBTP | 关键事件允许"跳"出来 |
| 人声（短语音） | −16 LUFS | ≤ −3 dBTP | 需穿透 BGM，短促清晰 |
| 混音总线 | 峰值 ≤ −1 dBTP | | 由 `PB_MIX_Master.mixer` 统一限制 |

- **侧链 Duck 规则**：开火 / 爆炸 / 断裂 / 击杀提示触发时，**BGM 降 4 dB、升 120 ms、落 400 ms**；连续触发不叠加衰减（取最深一次）。
- **同类音效限流**：同一 SFX 在 **80 ms** 内最多叠 2 个实例，超出按 30% 随机音量丢弃，防止多玩家混战时糊成噪音墙。
- **禁止**把 BGM 直接做成带大量混响的成品；**所有空间混响留给 SFX**，BGM 保持"贴在耳边"的干声，便于长对局不疲劳。

### 0.3 Suno 通用参数（每次生成都带）

```text
Style of Music: <风格描述，见 §1>
Exclude Styles: metal, orchestral, cinematic, epIc, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: <歌词模板或 [Instrumental]>
```

- **Exclude Styles 是固定尾巴**：任何一条曲目都必须带，防止 Suno 往"史诗/阴郁/金属"方向漂。
- **默认无人声**（`[Instrumental]`）：游戏内 80% 时间有战斗音效与人声短句，人声 BGM 会打架。
- 仅 **BGM-02（主菜单）** 与 **BGM-13（颁奖）** 允许有 vocal（英文或日语），且必须是"哼唱/啦啦啦"型无实义人声，**禁止有歌词叙事**（避免不可控的语义与多语言版本不匹配）。

### 0.4 ElevenLabs Sound Effects 通用参数

| 项 | 值 | 说明 |
|:--|:--|:--|
| 模型 | `eleven_text_to_sound_v2` | 音效专用模型 |
| 时长 | 0.5 ~ 22 s | 短音效一律 ≤ 3 s，禁止生成长尾 |
| 输出 | 44.1 kHz / Stereo WAV | 落盘前转 48 kHz 或统一保留 44.1 kB（Unity 导入时再统一设置） |
| Prompt 结构 | `动作 + 材质细节 + 空间/录制方式 + 负面要求` | 例：`Squeezing thick acrylic paint out of a metal tube, wet viscous squelch, small bubble pop, close-mic single action, no music, no reverb` |

> **负面尾巴（每条都带）**：`no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack`。

### 0.5 音频铁律（与 `03_ArtDirection.md` 同级，评审直接打回）

| # | 铁律 | 判定 |
|:--|:--|:--|
| **S1 零音乐化音效** | 所有 SFX 不得含音乐性旋律或节奏 bed | 人声/旋律出现 = 返工 |
| **S2 单次动作** | 一个 clip 只描述一次动作，不做"连续/重复/循环" | 循环音效改为引擎侧拼接或双层交叠 |
| **S3 干燥近录** | 全部 SFX 按"贴近麦克风、单次动作"生成 | 混响、空间感由 Unity 混音室提供，不在源文件里 |
| **S4 三语齐备** | 短语音必须 zh-Hans / en / ja 三条同时入库 | 缺任一语言 = 不予入库（Steam 审核与本地化完整性） |
| **S5 命名即契约** | 文件名 = `PB_` 前缀 + 语义键，与 `04_AudioAndLocalization.md` **§3 触发映射表**逐字一致 | 键名对不上 = 音频总监退回 |
| **S6 不做恐怖音** | 禁止尖叫、惊悚、恐怖音效；滑稽靠"轻 + 短 + 卡通化"实现 | 违反 GDD T2（喜剧优先） |

---

## 1. Suno BGM 批量生成清单（17 首）

> **Suno 输出天然是 2~4 分钟成品**，本作每条 BGM 实际只需要 20~40 秒的循环段。**每首生成后必须走 §5.2 剪辑流程**（截取循环段 → 淡入淡出 → 响度归一），禁止把 3 分钟原始文件直接进包。

### 1.0 曲目总表

| ID | 场景 | 触发点 | 目标时长 | BPM | 调式 | 人声 |
|:--|:--|:--|:--|:--|:--|:--|
| BGM-01 | 主菜单 | 停留主菜单 | 32s 循环 | 112 | A 大调 | 无 |
| BGM-02 | 大厅 | 联机大厅等待 | 40s 循环 | 100 | G 大调 | 哼唱（可选） |
| BGM-03 | 规则抽取 | RuleSelect 5s | 8s stinger | 124 | E 大调 | 无 |
| BGM-04 | 灵魂画手 | Drawing 15~20s | 40s 循环 | 92 | D 大调 | 无 |
| BGM-05 | 亮剑登场 | Showcase 3s | 6s stinger | 132 | A 大调 | 无 |
| BGM-06 | 颜料大乱斗 | Combat 35~40s | 40s 循环 | 146 | E 小调 | 无 |
| BGM-07 | 低重力变体 | Combat（`low_gravity`） | 40s 循环 | 88 | F# 大调 | 无 |
| BGM-08 | 巨物变体 | Combat（`giant_horror`） | 40s 循环 | 138 | D 小调 | 无 |
| BGM-09 | 熄灯盲画 | Drawing（`blind_drawing`） | 40s 循环 | 80 | C 小调 | 无 |
| BGM-10 | 一笔画变体 | Drawing/Combat（`one_stroke`） | 40s 循环 | 150 | A 大调 | 无 |
| BGM-11 | 击杀特写 | 淘汰瞬间 2s | 3s stinger | 156 | E 大调 | 无 |
| BGM-12 | 回合结算 | RoundEnd 5s | 10s 循环 | 108 | G 大调 | 无 |
| BGM-13 | 美术馆颁奖 | GalleryEnd 20s | 40s 循环 | 104 | C 大调 | 哼唱（可选） |
| BGM-14 | 胜利 | 拿下对局 | 12s | 116 | G 大调 | 无 |
| BGM-15 | 惜败 | 输掉对局 | 12s | 100 | A 小调 | 无 |
| BGM-16 | 连击广播 | 3 连击及以上 | 6s stinger | 160 | D 大调 | 无 |
| BGM-17 | 互赠礼物变体 | Drawing/Combat（`gift_exchange`） | 40s 循环 | 120 | G 大调 | 无 |

---

### BGM-01 主菜单 · 涂鸦放克青春

```text
Style of Music: upbeat Japanese youth pop-funk, slap bass groove, tight drum machine, bright electric guitar chops, handclaps, glockenspiel accents, playful brass stabs, 112 BPM, A major, sunny art-school energy, cheeky and catchy, 90s anime opening vibe, energetic but clean mix
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

> **剪辑要点**：取 32s，**不要鼓机 fill 收尾**，便于无缝循环。

### BGM-02 大厅 · 轻松摇摆等人

```text
Style of Music: relaxed Japanese city-pop funk, muted electric bass, rimshot and brush drums, wah-wah guitar, vibraphone, soft female humming vocal (no lyrics, la-la only), 100 BPM, G major, friendly waiting-for-friends mood, warm and breezy
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Intro]
[Verse]
La la la la la la
[Chorus]
La la la la la la la la
[Outro]
La la la
```

> **人声红线**：仅 "La la"，禁止生成任何可辨识单词（多语言版本会产生乱语义）。
> **第二版**：把 `soft female humming vocal` 改成 `male humming vocal`，出两版备选。

### BGM-03 规则抽取 · 转场小号

```text
Style of Music: short anime variety-show transition sting, bright brass fanfare, toy piano melody, rimshot, riser, 124 BPM, E major, playful suspense, like a game show reveal, 8 seconds
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

### BGM-04 灵魂画手 · 画布上的午后

```text
Style of Music: chill Japanese anime art-room groove, muted slap bass, brush-kit drums, soft rhodes chords, light shaker, tape-saturated lo-fi warmth, 92 BPM, D major, relaxed focus while sketching, cozy creative mood, gentle and loop-friendly
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, sad piano, electric guitar solo, EDM drop
Lyrics: [Instrumental]
```

### BGM-05 亮剑登场 · 全场同屏亮相

```text
Style of Music: heroic anime model-showcase sting, big brass hits, timpani roll, cymbal crash, choir-like synth stab, 132 BPM, A major, proud dramatic reveal, exaggerated confidence, 6 seconds
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

> **红线**：这是"搞笑颁奖"不是"史诗大片"，`choir-like synth stab` 是**电子合成齐唱垫**，不得用真实人声合唱团。

### BGM-06 颜料大乱斗 · 主战斗曲（最高优先级）

```text
Style of Music: high-energy Japanese anime funk rock, driving distorted electric guitar riff, slap bass, breakbeat drums, big crashing cymbal, cowbell, brass stab, 146 BPM, E minor, explosive party brawl, relentless and catchy, meme-friendly energy
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

> **剪辑要点**：必须保留**一个完整 8 小节 riff 段落**作为战斗循环核心；主旋律记忆点 ≤ 4 个音，方便观众跟哼。

### BGM-07 低重力变体 · 漂浮

```text
Style of Music: weightless Japanese shakuhachi-flavored chill funk, marimba, soft synth pads, brushed drums, sub bass, 88 BPM, F-sharp major, floating dreamlike drift, slow-motion underwater feeling, still playful not sad
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

> **红线**：必须 **无小调**、无阴郁感。漂浮靠**稀疏律动 + 高音域打击乐**实现，**不是**靠慢和黑暗。

### BGM-08 巨物变体 · 笨重摇滚

```text
Style of Music: heavy clumsy Japanese garage rock, distorted power-chord guitar, marching snare, stomping bass, clanking metallic percussion, 138 BPM, D minor, comically heavy lumbering weight, cartoonish and fun not aggressive
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

> **红线**：**必须保留卡通笨重感**（走音吉他 + 硬脚步），禁止做成真正的重型摇滚（会从"巨物恐惧症"滑向"恐怖"）。

### BGM-09 熄灯盲画 · 摸黑作画

```text
Style of Music: playful mysterious Japanese funk, muted vibraphone, walking bass, woodblock percussion, detuned electric piano, 80 BPM, C minor, playful suspense not scary, mischievous curiosity, like drawing with the lights off
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

> **红线**：**小调可以，但禁止恐怖片配乐**（禁 `dark ambient / horror / drone`）；基调是"偷着画"不是"鬼屋"。

### BGM-10 一笔画变体 · 心跳加速

```text
Style of Music: nervous playful Japanese funk, staccato bass, ticking percussion, record scratch, accordion stab, 150 BPM, A major, panicking deadline energy, comical urgency, twitching fingers
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

### BGM-11 击杀特写 · 滑稽一击

```text
Style of Music: comic anime kill-cam sting, descending glissando, kazoo-like brass slide, woodblock, big cymbal, record scratch stop, 156 BPM, E major, exaggerated cartoon defeat, punchy 3-second hit
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

### BGM-12 回合结算 · 数据时间

```text
Style of Music: upbeat Japanese funk breakdown, percussive marimba, tambourine, elastic bass, light horns, 108 BPM, G major, cheerful results-screen groove, playful and readable under UI text
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

> **验收重点**：这段要**垫在人声播报与结算 UI 下面**，中频不得拥挤（Suno 出品后必要时做 EQ 挖 800Hz~2kHz）。

### BGM-13 美术馆颁奖 · 颁奖进行曲（喜剧版）

```text
Style of Music: comically pompous Japanese award-show funk, brass fanfare, marching bass, glockenspiel, snare march, light disco strings, 104 BPM, C major, mock-grand ceremony, silly and warm, cartoon trophy ceremony
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

> **第二版**（可选 vocal）：把 `brass fanfare` 后加 `soft humming vocal (no lyrics, la-la only)`，出 2 版备选。
> **红线**：**搞笑优先**——禁止真正的颁奖季管弦乐（`orchestral` 已列入 Exclude）。

### BGM-14 胜利 · 收下这局

```text
Style of Music: triumphant Japanese pop-funk victory theme, big brass hit, slap bass run, drum fill, handclaps, 116 BPM, G major, celebratory and goofy, instant readable win jingle, 12 seconds
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

### BGM-15 惜败 · 下把再画

```text
Style of Music: playful mock-sad Japanese funk, descending trombone wah, muted guitar, soft synth stab, brushed drums, 100 BPM, A minor, comedic disappointment not depressing, friendly encouragement, 12 seconds
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

> **红线**：**必须"假难过"**——不许真悲伤（禁 `sad piano`，禁降到大调悲伤终止式）。

### BGM-16 连击广播 · 3 连击以上

```text
Style of Music: rapid Japanese funk combo sting, rapid-fire drum fill, cowbell riff, brass stab, siren-like synth, 160 BPM, D major, escalating hype, 6 seconds, used as a combo notification
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

### BGM-17 互赠礼物变体 · 甩锅进行曲

```text
Style of Music: cheeky Japanese anime funk with a guilty-laugh groove, walking slap bass, off-kilter rimshot, rubbery bass synth, muted clavinet stabs, light tambourine, 120 BPM, G major, feeling like your homework just got swapped with someone else's, playful and slightly sneaky, loop-friendly
Exclude Styles: metal, orchestral, cinematic, epic, dark ambient, horror, drone, trap 808, lo-fi hip hop, sad piano, electric guitar solo, autotune female vocal, EDM drop
Lyrics: [Instrumental]
```

> **红线**：必须带"交接 / 甩锅"的诙谐感（轻微恶作剧节奏感），**禁止**做成阴险悬疑（禁 `dark ambient / horror / drone`）；基调是"要完蛋了但还挺嗨"。
> **覆盖范围**：本曲同时用于 `gift_exchange` 的 Drawing 阶段（把枪发出去）与 Combat 阶段（用别人的枪挨打）。

---

### 1.1 Suno 批次执行建议

| 批次 | 内容 | 生成次数 | 选优标准 |
|:--|:--|:--|:--|
| A | BGM-01/04/06/12（主菜单/作画/战斗/结算） | 每首 3 版（9 次） | 旋律记忆点最强的那版 |
| B | BGM-07/08/09/10/17（5 个变体曲） | 每首 2 版（10 次） | 变体特色最明显那版 |
| C | BGM-03/05/11/16（4 个 stinger） | 每首 3 版（12 次） | 3 秒内完成"情绪转折" |
| D | BGM-02/13/14/15 | 每首 2 版（8 次） | 人声不出戏的那版 |

> **总生成量 ≈ 39 次**。Suno 每个账号按订阅额度消耗，**先出 A 批再定稿**，避免在 stinger 上浪费额度。
> **同批次共用同一 `--style` 参照**（Suno 的 style reference / 音频上传参考），保证 17 首听起来像同一张原声带。
> **变体曲覆盖检查**：6 个整活变体中，`standard` 无专属曲（复用 BGM-04/06），其余 5 个（`gift_exchange` / `blind_drawing` / `low_gravity` / `giant_horror` / `one_stroke`）各有专属曲 BGM-17 / 09 / 07 / 08 / 10，**不缺项**。

---

## 2. ElevenLabs SFX 批量生成清单

> **总量：50 条音效 + 22 条短语音（×3 语言 = 66 个语音文件）。**
> 每条 Prompt 均已带 §0.4 负面尾巴，**生成时不要删**。

### 2.1 挤颜料（6 条）—— 核心类别，Drawing 阶段最高频

| ID | 语义键（= 文件名） | Prompt |
|:--|:--|:--|
| SFX-01 | `paint_squeeze_tube_metal` | `Squeezing thick acrylic paint out of a small metal tube, slow wet squelch, paint strand stretching then dropping, tiny air bubble pop at the end, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-02 | `paint_squeeze_tube_soft` | `Squishing a soft plastic paint tube like a toothpaste tube, plastic crinkle mixed with wet paint squelch, quick squeeze and release, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-03 | `paint_scoop_bucket` | `Scooping thick paint out of a metal bucket with a palette knife, heavy wet slop, scraping metal rim, paint dropping back, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-04 | `paint_drip_nib` | `A single drop of thick paint falling from a metal nib onto a ceramic palette, wet plop with tiny bubbling tail, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-05 | `paint_bucket_pour` | `Pouring a bucket of thick paint onto a hard floor, heavy glug then a wide splat, viscous slow spread, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-06 | `paint_tube_empty_air` | `Squeezing the last paint out of an empty tube, thin air hiss, tube collapsing flat with a crinkle, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |

> **游戏映射**：`SFX-01/02` = 选颜料时按压罐；`SFX-03` = 扣扳机发射（颜料供给）；`SFX-04` = 画板落笔滴落；`SFX-05` = 朱红爆炸地面残留；`SFX-06` = 像素耗尽退化为裸管。

### 2.2 笔刷（8 条）—— 画板手感的最重要一环

| ID | 语义键 | Prompt |
|:--|:--|:--|
| SFX-07 | `brush_wide_on_paper` | `A wide flat paintbrush sweeping across sketch paper, soft bristles dragging, gentle paper friction, short 0.5 second stroke, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-08 | `brush_small_detail` | `A small round detail paintbrush making a short precise stroke on paper, fine bristle whisper, tiny crisp end, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-09 | `brush_dip_and_flick` | `A brush dipping into a paint pot then flicking off excess paint, wet squelch then a sharp flick spray, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-10 | `brush_scrape_dry` | `A dry stiff brush scraping across rough sketch paper, raspy bristle catch, short rough stroke, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-11 | `brush_eraser_rub` | `A chunky white eraser rubbed back and forth on paper, soft crumbling rub, paper fuzz, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-12 | `brush_tap_canvass` | `Tapping the end of a paintbrush on a metal ferrule, small metallic tick with a hollow knock, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-13 | `brush_stir_palette` | `A brush swirling in a palette well of mixed paint, wet circular stirring, viscous swirl, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-14 | `brush_paper_rip` | `A sheet of sketch paper being torn, crisp fibrous rip, short, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |

> **游戏映射**：`SFX-07/08` = 落笔（按笔刷尺寸切换）；`SFX-11` = 右键擦除；`SFX-10` = 纯白橡皮擦擦地板；`SFX-14` = 画布清空/回合重置；`SFX-12` = 确认画作"敲定"。

### 2.3 枪管断裂（6 条）—— 招牌记忆点，必须夸张

| ID | 语义键 | Prompt |
|:--|:--|:--|
| SFX-15 | `barrel_break_snap` | `A thin hollow plastic tube snapping cleanly in the middle, sharp crack with a hollow ring-out, small plastic shard tinkle, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-16 | `barrel_break_voxel` | `A chunky toy voxel-model gun barrel cracking apart, hollow plastic clack and separation, two pieces rattling, cartoonish but physical, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-17 | `barrel_fragment_flight` | `A small hollow plastic tube fragment spinning through the air and tumbling, airy whoosh with plastic flutter, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-18 | `barrel_fragment_land` | `A small hollow plastic tube fragment landing on a hard floor, two bouncing hollow clacks, short scuff, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-19 | `pixel_peel_shed` | `A tiny painted plastic block chipping off a flat surface, light plastic tick with a small paint flaking flick, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-20 | `barrel_dry_click` | `A dry-fire mechanical click from a toy plastic gun with nothing coming out, hollow click and spring rattle, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |

> **游戏映射**：`SFX-16` = 武器断裂主音（**播放时机：断裂瞬间，音量 −6 dB**）；`SFX-19` = 每次开火像素剥落（**随机 3 变体轮播**）；`SFX-20` = 退化为裸管后的空枪；`SFX-17/18` = 断节飞出 / 落地。

### 2.4 滑稽击飞（8 条）—— 物理喜剧的听觉签名

| ID | 语义键 | Prompt |
|:--|:--|:--|
| SFX-21 | `knockback_boing_launch` | `A cartoon spring-loaded launch, deep comedic boing with a rising pitchy stretch, like a squeaky toy, playful and silly, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-22 | `knockback_whoomph_fly` | `A heavy cartoon whoomph as a body is pushed back by a blast, big airy whoosh with a body-flutter, exaggerated and weightless, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-23 | `knockback_wall_bonk` | `A soft cartoon bonk against a wall, hollow body thud with a rubbery squeak wobble, harmless and funny, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-24 | `knockback_slide_squeak` | `A cartoon foot sliding on polished ice, long squeaky slide that ends in a wobble, playful, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-25 | `knockback_bounce_hum` | `A cartoon body bouncing on a trampoline, springy double boing with rubber wobble, percussive and fun, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-26 | `knockback_land_fall` | `A cartoon character landing flat on their back, soft comedic whump with a rubber stretch, silly and gentle, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-27 | `knockback_tumble_roll` | `A cartoon body tumbling end over end through the air, whooshing cloth and light knocking, playful rolling, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-28 | `knockback_double_bounce` | `A cartoon body bouncing twice in quick succession on the ground, two hollow rubber boings, escalating comedic rhythm, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |

> **游戏映射**：`SFX-21` = 明黄蹦床弹飞；`SFX-22` = 朱红爆炸击退 / 炭黑重击击退；`SFX-23` = 撞墙；`SFX-24` = 钴蓝滑冰失控；`SFX-25/28` = 蹦床；`SFX-26/27` = 落地与空中翻滚。

### 2.5 核心战斗音效（补充 14 条）—— 覆盖 6 颜料的命中反馈

| ID | 语义键 | Prompt |
|:--|:--|:--|
| SFX-29 | `fire_crimson_pop` | `A toy plastic launcher firing a glob of thick red paint, rubbery pop launch with a wet slap, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-30 | `fire_cobalt_pew` | `A toy plastic launcher firing a blob of blue paint, light springy pew with a wet droplet tail, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-31 | `fire_lemon_bloop` | `A toy plastic launcher firing a yellow paint blob, bouncy bloop with a rubbery pop, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-32 | `fire_green_squelch` | `A toy plastic launcher firing a glob of thick green slime, squelching launch with a sticky gulp, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-33 | `fire_charcoal_clank` | `A heavy toy plastic launcher firing a dense black paint slug, deep clank with a short thud, weighty but comical, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-34 | `fire_white_puff` | `A toy plastic launcher firing a soft white eraser chunk, soft airy puff with a small chalky pat, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-35 | `hit_body_splat` | `A wet glob of paint splattering against a soft fabric surface, squishy splat with a short drip, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-36 | `hit_wall_splat` | `A wet glob of paint splattering against a hard wall, sharp splat with a crisp edge, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-37 | `ice_form_crackle` | `A thin layer of ice forming across a hard floor, crystalline crackle and freeze shimmer, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-38 | `bounce_pad_spring` | `A cartoon trampoline coil spring compressing and releasing, bright metallic spring boing, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-39 | `corrosion_bubble` | `Thick corrosive slime bubbling slowly, wet blips and a small gurgle, slightly sticky, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-40 | `cover_block_form` | `A block of thick black paint hardening into a solid chunky shape, dense wet slap turning into a firm thud, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-41 | `floor_tile_erase` | `A floor tile being erased away, paper-like tearing rub with a soft crumble and a hollow gap, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-42 | `ghost_paint_throw` | `A weak blob of paint tossed and landing softly, damp splat landing with a light toss whoosh, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |

### 2.6 UI / 系统音效（补充 6 条）

| ID | 语义键 | Prompt |
|:--|:--|:--|
| SFX-43 | `ui_click_soft` | `A soft rounded cartoon UI button click, light wooden tap, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-44 | `ui_hover_tick` | `A tiny high cartoon UI hover tick, short blip, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-45 | `countdown_tick` | `A crisp cartoon countdown clock tick, wooden metronome click, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-46 | `countdown_final_beep` | `A cartoon countdown final beep, playful wooden alarm blip that rises slightly, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-47 | `kill_confirm_chime` | `A bright short cartoon confirmation chime for a successful hit, two-note marimba-like ping with a sparkle, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-48 | `round_start_horn` | `A cartoon school-bugle style round start fanfare, short brass blast, playful and brassy, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |

### 2.7 互赠礼物（补充 2 条）—— 互赠回合的交接喜剧

| ID | 语义键 | Prompt |
|:--|:--|:--|
| SFX-49 | `gift_swap_handoff` | `A paper-wrapped artwork being shoved into someone's hands, quick paper rustle with a small slap, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |
| SFX-50 | `gift_swap_reveal` | `A comic surprise reveal, a quick playful pop with a silly spring twang, close-mic single action, no music, no ambient pad, no reverb tail, no voice, no human speech, no soundtrack` |

> **游戏映射**：`SFX-49` = Drawing 阶段结束、枪被循环右移分配到手上；`SFX-50` = Showcase 亮剑揭晓"你拿到的是谁的怪物"那一刻。

---

## 3. ElevenLabs 二次元短语音清单（22 条 × 3 语言）

### 3.1 语音生成规范

| 项 | 设定 |
|:--|:--|
| 生成入口 | **ElevenLabs Voice Design**（非 Sound Effects），逐语言各生成一条 |
| 声音原型 | `young female anime voice, bright, clear, slightly husky, fast-paced Japanese idol tone, energetic comedic timing`（另出一条 `young male anime voice, cheeky, smug, punchy` 备用） |
| 关键参数 | `stability 0.30 / similarity_boost 0.80 / style_exaggeration 0.90 / speed 1.10`（**低音效稳定性要低**，否则听起来像播音腔） |
| 长度 | 每条 **≤ 1.6 秒**，超过即重生成（游戏内语音必须短促） |
| 落地 | 命名 `PB_VO_<character>_<emotion>_<lang>_v01.wav`，lang ∈ `zh` / `en` / `ja` |
| 播放规则 | 语音为**点缀层**：同屏同类语音 1.5 秒内不重复；语音播放时 BGM duck 3 dB |

### 3.2 语音条目表

> 「中文 / English / 日本語」三列分别是 `zh` / `en` / `ja` 三个文件的台词内容。

| ID | 语义键 | 触发点 | 情绪 | 中文 | English | 日本語 |
|:--|:--|:--|:--|:--|:--|:--|
| VO-01 | `vo_fire_kia` | 开火（通用） | 兴奋 | 嘿！看招！ | Hey, watch this! | ほらよ、こっちだ！ |
| VO-02 | `vo_fire_big` | 开火（重武器） | 得意 | 这发够响吧！ | That one had punch! | 今の一発、効いた！ |
| VO-03 | `vo_reload_short` | 画板重开 | 干脆 | 换一把！ | New one! | 入れ替え！ |
| VO-04 | `vo_kill_win` | 击杀成功 | 欢呼 | 命中！漂亮！ | Direct hit! Nice! | 的中！クリーンシュート！ |
| VO-05 | `vo_kill_combo` | 3 连击 | 亢奋 | 连起来了！ | Streak! | ノリに乗った！ |
| VO-06 | `vo_self_blown` | 自己炸飞 | 惊慌 | 我自己把自己炸飞了！ | I blew myself up! | 自分で自分を吹き飛ばした！ |
| VO-07 | `vo_death` | 被淘汰 | 懊恼 | 可恶…！ | Nooo! | くそー！ |
| VO-08 | `vo_ghost_mode` | 变幽灵画笔 | 阴险 | 看我的，无敌涂鸦！ | Time to be a ghost brush! | 幽霊筆登場だ！ |
| VO-09 | `vo_slide` | 脚下打滑 | 慌乱 | 啊啊啊滑了！ | Whoa, slippery! | 滑ったー！ |
| VO-10 | `vo_bounce` | 被弹飞 | 惊叫 | 弹射起步！ | Boing! | びよーん！ |
| VO-11 | `vo_break_weapon` | 枪管断裂 | 崩溃 | 我的枪！断…断了！ | My gun! It broke! | 銃が！折れた！ |
| VO-12 | `vo_bare_pipe` | 退化为裸管 | 尴尬 | 就剩个管子了… | All I have left is a pipe… | もう筒だけ… |
| VO-13 | `vo_floor_erased` | 地板被擦掉 | 惊讶 | 地板呢？！ | Where's the floor?! | 床は！？ |
| VO-14 | `vo_corroded` | 被腐蚀 | 难受 | 黏住了…好恶心… | I'm stuck… so gross… | くっつく…気持ち悪い… |
| VO-15 | `vo_ice` | 踩到冰 | 惊喜 | 滑起来了！ | Let it slide! | すーっ滑る！ |
| VO-16 | `vo_countdown_ready` | 倒计时读秒 | 干劲 | 三、二、一！ | Three, two, one! | さん、に、いち！ |
| VO-17 | `vo_round_start` | 回合开始 | 兴奋 | 开画开画！ | Draw! Draw! | 描け描け！ |
| VO-18 | `vo_win` | 拿下对局 | 得意 | 这局稳了！ | That's a wrap! | 今回の勝ち！ |
| VO-19 | `vo_lose` | 输掉对局 | 不服 | 下把再画！ | Next round! | もう一回！ |
| VO-20 | `vo_award` | 获得搞笑称号 | 惊喜 | 什么鬼称号！ | What is that title?! | なにその称号！？ |
| VO-21 | `vo_gift_swap` | 拿到别人的枪 | 崩溃 | 这是谁画的！？ | Who drew this?! | 誰これ！？ |
| VO-22 | `vo_bare_min` | 画布像素不足 | 无语 | 我画了个啥… | What did I even draw… | なにこれ描いちゃった… |

> **已终审（2026-12-01，本地化负责人）**：三语台词已定稿。**机器可读真值 = `Assets/StreamingAssets/Configs/Localization.json` → `voiceLines[]`**（语义键与本表逐字一致）；本表与 `voiceLines[]` 任一方改动都必须同步另一方。
> 终审要点：① 三语气强度对齐（同一个吐槽点，中/英/日落在同一处）；② **保留语气词**（"呗 / 了 / ね / よ / ー"），短语音要有"人味"；③ 去重——VO-09（脚下打滑）与 VO-15（踩到冰）原日文同为「滑ったー！」，已把 VO-15 改为「すーっ滑る！」以区分触发点。

### 3.3 二次元短语音的"沙雕"语气补充规则

1. **不要标准播音腔**：十一labs 参数里 `stability` 必须压到 0.30 以下，否则出来是新闻播报。
2. **夸张优先于清晰**：允许轻微破音与尾音上扬，宁可"吵"不要"平"。
3. **禁止英文夹中文以外的外语**：三语各生成各的，**禁止**用翻译软件式的中英夹杂（"さようなら" 接在中文后）。
4. **禁止血腥/惨叫/脏话**：受击台词以"滑稽"为目标（S6 铁律）。
5. **每条语音至少出 2 版**（不同 `style_exaggeration` 0.7 / 0.95），由音频统筹选更夸张的那版。

---

## 4. 快速索引

| 我要做… | 去哪找 |
|:--|:--|
| 主菜单/大厅/战斗/颁奖 BGM | §1（BGM-01 ~ BGM-17） |
| 5 个整活变体的专属 BGM（`standard` 复用基础曲） | §1（BGM-07/08/09/10/17） |
| 挤颜料 | §2.1（SFX-01 ~ SFX-06） |
| 笔刷 | §2.2（SFX-07 ~ SFX-14） |
| 枪管断裂 | §2.3（SFX-15 ~ SFX-20） |
| 滑稽击飞 | §2.4（SFX-21 ~ SFX-28） |
| 6 颜料开火与命中 | §2.5（SFX-29 ~ SFX-42） |
| UI / 倒计时 / 击杀提示 | §2.6（SFX-43 ~ SFX-48） |
| 互赠礼物 | §2.7（SFX-49 ~ SFX-50） |
| 二次元短语音（含三语台词） | §3（VO-01 ~ VO-22）；台词真值另见 `Localization.json` → `voiceLines[]` |
| 响度/命名/落盘/铁律 | §0 |
| 剪辑与验收 | §5 |

---

## 5. 后期处理与验收

### 5.1 通用后期链（SFX / Voice）

```text
原始导出 → 裁剪到目标时长 → 去除首尾静音（保留 5 ms）→ 单轨归一化到 -3 dBTP
→ 轻度降噪（仅 SFX，Voice 禁用）→ 高通 60 Hz（Voice 80 Hz）→ 导出 44.1k/16bit WAV
```

- **不做**：混响、母带压缩、响度统一（LUFS 归一化在 Unity 导入时用 `AudioImporter` 策略统一处理，不在源文件里做）。
- **不做**：降 Bitrate（SFX 保持无损，Voice 可 96 kbps MP3）。

### 5.2 BGM 剪辑链

```text
Suno 原曲 → 选定 16~40s 片段 → 检查循环点（节拍对齐、尾部无 fill）
→ 头尾 1.5s 交叉淡化 → 归一化到 -16 LUFS → 峰值 ≤ -1 dBTP → 导出 .ogg（Vorbis q5）
→ 在 Unity 导入设为 Loop（导入时勾 loop）→ 标记为 BGM 分组，输出到 Master/Music 子总线
```

- **循环验收**：在 Unity 里循环播放 ≥ 3 圈，听不出接缝（尤其检查底鼓是否跨接缝错位）。
- **变体曲验收**：BGM-07/08/09/10 必须与 BGM-06 有明显辨识度（否则玩家以为没换歌）。

### 5.3 验收清单（音频统筹自检 / QA 复核）

**BGM**
- [ ] 17 首齐备，命名符合 `PB_BGM_<scene>_<variant>_v01.ogg`
- [ ] 每首已裁剪为循环段，循环 3 圈无接缝
- [ ] 全部母带 −16 LUFS，峰值 ≤ −1 dBTP
- [ ] 无史诗/恐怖/忧郁倾向（S6）
- [ ] 战斗曲有明确 8 小节记忆点，≤ 4 个核心音
- [ ] 变体曲彼此可分辨；5 个变体曲（07/08/09/10/17）各自对应一个 `RoundRulesConfig.variants[].key`

**SFX**
- [ ] 50 条齐备，命名符合 `PB_SFX_<category>_<action>_v01.wav`
- [ ] 单条 ≤ 3 s，无音乐/旋律/人声（S1/S2）
- [ ] 7 大类（挤颜料/笔刷/断裂/击飞/战斗/UI/互赠）全覆盖
- [ ] 断裂与击飞两条主线"夸张度"通过评审（GDD T2 物理喜剧反差）
- [ ] 响度符合 §0.2 表格

**Voice**
- [ ] 22 条 × 3 语言 = 66 个文件齐备（S4）
- [ ] 每条 ≤ 1.6 秒，无播音腔
- [ ] 三语语气强度一致（同样的吐槽点）
- [ ] 无血腥/脏话/外语夹生（S6）

**管线**
- [ ] `Assets/Audio/manifest.json` 已登记全部条目（工具、模型、原始 Prompt、时长、生成时间、seed/ID）
- [ ] BGM 与 SFX 已分组进 `PB_MIX_Master.mixer`（Music / SFX / Voice 三个子分组 + Ducking）
- [ ] 引擎侧 `SimpleAudioManager` 能播全部语义键，缺失资源静默跳过不报错

---

## 6. 禁止事项（音频层）

- ❌ 禁止任何 **人声旁白 / 剧情解说 / 多语混唱**（与 GDD "笑点来自物理结果" 冲突）。
- ❌ 禁止在 SFX 里出现**旋律性**内容（哪怕是单个音）——会与 BGM 抢频段。
- ❌ 禁止 **恐怖/惊悚/惨叫**类音效（违反 S6 与 GDD T2）。
- ❌ 禁止用**同一素材变调**充当 6 种颜料开火音（必须逐条生成，靠音色区分）。
- ❌ 禁止把 Suno 原始 3 分钟文件直接进包（体积与循环都不合格）。
- ❌ 禁止在语音里加入**完整句子旁白**（超过 1.6 秒即为旁白，不合格）。
- ❌ 禁止**跨语种混用**同一语音文件（zh 文件只念中文）。

---

## 7. 变更记录

| 版本 | 日期 | 变更 |
|:--|:--|:--|
| v1.0 | 2026-12-01 | 首版：Suno BGM 16 首 + ElevenLabs SFX 48 条 + 二次元短语音 22 条（三语）；建立响度标准、命名规范与 6 条音频铁律 |
| v1.1 | 2026-12-01 | ① 补 **BGM-17 互赠礼物变体**（`gift_exchange` 此前无专属曲，6 变体覆盖补齐）；② 补 **SFX-49/50 互赠交接音效**（音效总数 48 → 50）；③ 修正 S5 铁律交叉引用（`04` §4 → **§3 触发映射表**）；④ 变体 key 统一为 `RoundRulesConfig.variants[].key` 实值（`blind_drawing` / `low_gravity` / `giant_horror` / `gift_exchange`）；⑤ 按 §0.3「Exclude Styles 固定尾巴」统一 BGM-02/03/16 三条漏项；⑥ 三语 VO 台词**终审定稿**，机器可读真值迁至 `Localization.json` → `voiceLines[]`，并修正 VO-09/VO-15 日文重复 |
