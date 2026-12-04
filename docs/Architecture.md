# 纯 Trae 参赛版技术架构与工作流

## 1. 目录职责划分
```text
e:\游戏开发\
├── .trae\rules\project_rules.md        # Trae 自动加载的全局规则
├── docs\
│   ├── GDD.md                          # 游戏设计总纲
│   ├── Architecture.md                 # 技术架构与工作流（本文件）
│   ├── trae_agents.md                  # Trae 内置自定义智能体（Custom Agents）配置
│   ├── art\                            # 美术总监产出
│   │   └── PromptLibrary.md            # AI 生成 Prompt 库（Niji / ComfyUI / 混元3D / Tripo3D）
│   ├── audio\                          # 音频统筹产出
│   │   └── PromptLibrary.md            # 音频生成 Prompt 库（Suno BGM / ElevenLabs SFX + 短语音）
│   └── specs\                          # 逐阶段开发规格书
│       ├── 01_PaintGunMVP.md
│       ├── 02_PaintMechanicsAndRounds.md # 6 颜料机制 + 6 整活回合（策划→架构交接单）
│       ├── 03_ArtDirection.md          # 美术总监规范（色板 / 风格 / 产线 / 禁则 / 验收）
│       └── 04_AudioAndLocalization.md   # 音频管线 + Steam 三语本地化（音频统筹→Builder 交接单）
└── Assets\
    ├── Scripts\                        # Trae Builder / SOLO 实现的核心代码
    │   ├── Canvas\                     # 32x32 2D 绘制、连通域检查、序列化
    │   ├── Weapon\                     # 3D 挤出网格、属性计算、断裂物理
    │   ├── Combat\                     # 第一人称射击、后坐力反推、颜料贴花
    │   ├── Config\                     # 配置加载（LocalizationData / PaintsConfigData）
    │   └── Network\                    # Fish-Networking + Steam P2P 同步
    ├── ArtAI\                          # AI 生成资产落盘（Concepts/Decals/Icons/Expressions/Props3D/Textures）
    │   └── manifest.json               # seed 与产线登记
    ├── Audio\                          # 音频资产落盘（AI 生成 + 剪辑）
    │   ├── BGM\                        # PB_BGM_<scene>_<variant>_v01.ogg（Suno 产出）
    │   ├── SFX\                        # PB_SFX_<category>_<action>_v01.wav（ElevenLabs）
    │   ├── Voice\                      # PB_VO_<character>_<emotion>_<lang>_v01.wav（三语）
    │   ├── Mix\                        # PB_MIX_Master.mixer（Master/Music/SFX/Voice）
    │   └── manifest.json               # 工具、模型、原始 Prompt、时长、生成 ID 登记
    └── StreamingAssets\Configs\        # 数据驱动配置表（JSON）
        ├── PaintsConfig.json
        ├── RoundRulesConfig.json
        ├── CombatConfig.json
        ├── NetworkConfig.json
        ├── Localization.json            # 三语文案表（zh-Hans / en / ja）+ 搞笑颁奖称号
        └── ArtPalette.json             # 全局美术色板（唯一色板，6 颜料色与 PaintsConfig 对齐）
```

## 2. 纯 Trae 全流程闭环
1. **策划与规格阶段**：在 Trae 对话框切到【策划/架构智能体】，更新 `docs/GDD.md` 并产出 `docs/specs/XX_Feature.md` 与对应 JSON 配置。
2. **AI 资产生产阶段**：切到【美术与音频规范智能体】，按 `docs/art/PromptLibrary.md` 与 `docs/audio/PromptLibrary.md` 批量产出美术 / BGM / SFX / 三语短语音，并登记 `manifest.json`。
3. **代码落地阶段**：在 Trae 切换到 **Builder / SOLO 模式**，引用 `@docs/Architecture.md` 与 `@docs/specs/XX_Feature.md`，自动生成 C# 脚本。
4. **引擎实机验收**：在 Unity 中测试手感、物理断裂与后坐力；若有报错直接粘贴控制台日志给 Trae 修复。
5. **QA 复核阶段**：在 Trae 中切到【QA 审查智能体】审查本次修改的 Diff，排查联机边界漏洞后 `git commit`。

## 3. 核心网络同步契约（Steam P2P / Host 权威）
- **画作数据**：统一使用 `byte[1024]` 表示 32×32 画布（`0`=空，`1~6`=颜料 ID）。
- **确定性重建**：客户端上传 1KB 数组至 Host，Host 广播给全员，各客户端本地确定性挤出 3D Mesh 并算出一致属性。
- **可破坏地板**：地板由预制方块网格构成，橡皮擦破坏仅同步方块索引 `ushort tileId`，不做实时 CSG 布尔运算。
- **主播保护模式**：客户端本地支持一键将他人武器 Mesh 替换为纯色像素块或默认白模，零网络开销。

## 4. 音频与本地化契约
- **音频命名即契约**：资源名 `PB_SFX_<category>_<action>_v01.wav` / `PB_BGM_<scene>_<variant>_v01.ogg` / `PB_VO_<character>_<emotion>_<lang>_v01.wav`，运行时按语义键解析，**不新增逐条配置字段**；缺资源静默跳过（详见 `docs/specs/04_AudioAndLocalization.md` §1.1）。
- **三语文案单一真值**：所有 UI 文案只存在于 `Assets/StreamingAssets/Configs/Localization.json`（`zh-Hans` / `en` / `ja` 三语 + 搞笑颁奖称号），TMP 组件内禁止硬编码中文。
- **字形先行**：中日文必须内嵌 CJK 字体（Noto Sans CJK / Source Han Sans）并配置 TMP Fallback 链，否则运行时显示豆腐块且编译不报错。
- **`configVersion` 覆盖本地化表版本**：三语客户端版本不一致时 Host 拒绝开局。
- 生成清单与 Prompt 见 `docs/audio/PromptLibrary.md`；运行时契约见 `docs/specs/04_AudioAndLocalization.md`。
