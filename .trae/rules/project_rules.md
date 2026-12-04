# Trae 参赛项目全局规则（100% 纯 Trae 开发模式）

## 0. 铁律速查（最高优先级，任何任务先对照本节）
1. **技术栈锁定**：Unity **2022.3 LTS (URP)** + **Legacy Input**（`Input.GetKey` / `Input.GetMouseButton` / `Input.GetAxisRaw`，禁止引入 `UnityEngine.InputSystem`）+ **原生 `JsonUtility`**（禁止 Newtonsoft / LitJson）。物理速度用 `Rigidbody.velocity`（勿写 Unity 6 的 `linearVelocity`）。
2. **严禁手改 Unity 序列化资产**：不直接编辑 `.unity`、`.prefab`、`.meta` 的 YAML；改用 `Assets/Scripts/Editor/` 菜单脚本或给出 Inspector 连线清单。
3. **帧循环零 GC**：`Update()` / `FixedUpdate()` 内禁止 `new` 集合 / 数组、禁止 `GetComponent`、禁止 `GameObject.Find`、禁止 `Camera.main`（引用一律在 `Awake/Start` 缓存）。
4. **数值零硬编码**：所有颜料属性、武器系数、回合规则只存在于 `Assets/StreamingAssets/Configs/*.json`，C# 里不得出现魔数。

> 违反以上任一条视为不合格交付，无需等待评审即可退回。

## 1. 项目定位与参赛约束
- **项目名称**：《Paint & Blast》（暂定名）
- **核心玩法**：二次元美术生 × 15秒手绘颜料造枪 × 物理喜剧多人派对 FPS（Steam 好友联机）
- **参赛约束**：**100% 使用 Trae 完成全流程开发**（策划拆解、架构设计、数值配置、C# 编码、Shader、美术/音频规范、QA 审查均在 Trae 内闭环）。
- **引擎与技术栈**：
  - Unity **2022.3 LTS (URP)**（全项目唯一版本，不混用 Unity 6）
  - 二次元渲染：LilToon Shader（赛璐璐描边 + 颜料溅射遮罩）
  - 联机方案：Fish-Networking + FizzySteamworks（Steam P2P，Host 权威架构）
  - 语言：C# (.NET Standard 2.1)

## 2. Trae 内部多角色协作规范
1. 在 Trae 中按 `docs/trae_agents.md` 的角色分工工作，所有需求先沉淀为 `docs/specs/XX_Name.md`，再由 Builder / SOLO 模式编码落地。
2. 每次编码前必须先阅读 `docs/Architecture.md` 与当前 `docs/specs/*.md`。
3. **严禁直接手改 `.unity` 场景文件、`.prefab` 或 `.meta` 的序列化 YAML**；如需场景挂载或 Inspector 连线，必须输出清晰的步骤清单。
4. **数据与逻辑严格分离**：颜料属性、武器属性系数、整活回合规则全部存放在 `Assets/StreamingAssets/Configs/*.json`，禁止硬编码在 C# 脚本中。

## 2.5 美术资产铁律（美术总监口径，Auto Director 维护）
- **唯一色板**：所有贴图 / UI / 概念图 / 3D 道具的颜色一律取自 `Assets/StreamingAssets/Configs/ArtPalette.json`；禁止临时起意的新色（详见 `docs/specs/03_ArtDirection.md`）。
- **禁止 3D 生成 AI 产出角色**：混元3D / Tripo3D / 任何 text-to-3D **只允许生成静态美术室道具**（无骨骼、无蒙皮、无人形）。主角角色统一走 **VRoid / 外包素体 + 2D UV 颜艺表情贴图**（2×2 图集，UV Offset 切换）。任何"3D 生成主角骨骼模型"的需求一律驳回。
- **AI 资产必须登记 seed** 至 `Assets/ArtAI/manifest.json`，并按 `docs/art/PromptLibrary.md` 的标准 Prompt 生成，禁止临场改写风格关键词。
- 角色脸部**只允许** 2D 贴图，不得在模型上做 3D 雕刻面部细节。

## 2.6 音频资产铁律（音频统筹口径，Audio Director 维护）
- **工具分工**：BGM 一律走 **Suno**（日系青春涂鸦 Funk/摇滚）；音效与二次元短语音一律走 **ElevenLabs**。生成清单与 Prompt 只能从 `docs/audio/PromptLibrary.md` 复制，禁止临场改写风格关键词。
- **风格锚点**：**日系青春 × 涂鸦 × 派对喜剧**；每条 Suno 提示词必须带统一的 `Exclude Styles` 尾巴，禁止史诗 / 阴森 / 恐怖 / 写实交响。
- **命名即契约**：`PB_BGM_<scene>_<variant>_v01.ogg` / `PB_SFX_<category>_<action>_v01.wav` / `PB_VO_<character>_<emotion>_<lang>_v01.wav`；运行时按语义键解析，**禁止**为每条音效新增 JSON 字段或把资源硬链进场景。
- **AI 资产必须登记**：`Assets/Audio/manifest.json` 记录工具、模型、原始 Prompt、时长、生成 ID。
- **零硬编码**：缺资源时静默跳过，**绝不**抛 `NullReferenceException`、**绝不**刷错误日志。

## 2.7 本地化铁律（Steam 本地化口径）
- **单一真值**：所有 UI 文案只存在于 `Assets/StreamingAssets/Configs/Localization.json`（`zh-Hans` / `en` / `ja` 三语 + 搞笑颁奖称号）；TMP 组件内**禁止**手打中文。
- **结构约束**：顶层对象 + 平铺数组 + `id` 索引，**禁止** `Dictionary` / 多态 / 顶层数组；字段名固定 `zhHans` / `en` / `ja`（不得用带连字符的语言码）。
- **字形先行（阻塞级）**：中日文必须内嵌 CJK 字体（Noto Sans CJK / Source Han Sans）并配置 TMP Fallback 链；缺字体 → 中文日文显示豆腐块且**编译期不报错**。
- **三语齐备**：短语音必须 zh / en / ja 三条同时入库，缺任一语言不予入库。
- **`configVersion` 覆盖本地化表版本**：三语客户端版本不一致时 Host 拒绝开局。

## 3. 代码与联机性能铁律
- 画枪联机同步只传输 `byte[1024]`（32×32 像素网格），严禁同步 3D Mesh 顶点数组。
- `Update()` / `FixedUpdate()` 中严禁高频 GC（禁止帧循环内 `new` 集合或频繁 `GetComponent`）。
- 命名规范：类与公共方法 `PascalCase`，私有字段 `_camelCase`，命名空间统一为 `PaintBlast.<Module>`。
- 每完成一个模块，确保编译零报错，并在用户于 Unity 中实测通过后再推进下一个 Sprint。
