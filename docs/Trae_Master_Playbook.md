# 《Paint & Blast》纯 Trae 参赛低积分高效开发总控手册（铺路指南）

> **编写目的**：针对 Trae 积分有限、单次复杂生成容易编译报错或陷入死循环的痛点，本手册将《Paint & Blast》全流程拆解为**可防呆、低消耗、高确定性**的工程路径，明确每一步所需的**插件、MCP、Skill 规则、技术标准答案与直接可复制的 Prompt 模板**。

---

## 一、 省积分与防翻车 6 条核心铁律

弱模型/有限积分环境下，**80% 的积分都浪费在“一次性生成太多文件 → 编译报错 → 来回修 Bug 越改越乱”**。严格遵守以下 6 条可节省 60% 以上积分：

1. **原子化拆步（1 次对话 = 1~2 个脚本）**
   - 绝对不要把整个 `01_PaintGunMVP.md` 一次性丢给 Trae 让它写完。
   - 按“数据/配置类 → 纯算法 C# 类（不继承 MonoBehaviour）→ MonoBehaviour 表现层”的顺序逐个生成，每步在 Unity 确认编译零报错再进入下一步。
2. **锁死引擎版本与最稳 API**
   - **Unity 版本**：强烈锁定 **Unity 2022.3 LTS (URP)**（AI 训练语料最全、报错最少、LilToon 与 Fish-Networking 兼容性最稳；若已装 Unity 6，则必须在规则中禁止 `rb.velocity` 改用 `rb.linearVelocity`）。
   - **输入系统**：原型与参赛阶段直接用 Unity 原生 **Legacy Input**（`Input.GetKey` / `Input.GetMouseButton`），不要启用 New Input System（省去 `.inputactions` 配置和一堆绑定报错）。
   - **JSON 解析**：直接使用 Unity 内置 **`JsonUtility`**（现有 `PaintsConfig.json` 结构 100% 兼容 `JsonUtility`，零第三方包依赖）。
3. **禁止 Trae 碰 `.unity` / `.prefab`，改用“一键建场景 Editor 脚本”**
   - 不要让你自己在 Unity Inspector 里手动拖几十个引用（极易漏连报 `NullReferenceException`）。
   - 让 Trae 在 `Assets/Scripts/Editor/` 下写一个 `[MenuItem("PaintBlast/Build MVP Scene")]` 脚本，点一下菜单自动创建 Canvas、按钮、摄像机、地板、玩家并挂好全部脚本和序列化引用。
4. **核心方案“降维打击”，不做炫技高危功能**
   - 玩家移动：用 `CharacterController` + 自定义 `_externalVelocity`（外力速度向量），轻松实现**后坐力推飞、钴蓝滑冰、明黄蹦床**，绝不出现 `Rigidbody` 卡墙/翻车抖动。
   - 颜料溅身：不写复杂 RenderTexture 实时烘烤，直接用 Shader 的 **Mask 遮罩叠加参数**。
   - 橡皮擦地形破坏：不做实时 Mesh 布尔切割，直接用 **16×16 预制体方块地板 + `tileId` 开关**。
5. **上下文定期清零**
   - 每完成一个小步骤并编译通过，**新开一个 Trae 对话**，只 `@` 当前步骤需要的 1~2 个文件，避免长上下文吃光积分并导致注意力退化。
6. **报错单轮止血模板**
   - 遇到 Unity 红字，只贴前 3 条报错 + 文件名行号，附带指令：`仅修复这几处编译错误，禁止重构其他正常代码，禁止改动公开方法签名`。

---

## 二、 必备插件、MCP 与 Unity 依赖包清单

### 1. Trae IDE 侧扩展插件（扩展市场安装，不消耗模型积分）
| 插件名称 | 作用 | 必需程度 |
| :--- | :--- | :--- |
| **C#** / **C# Dev Kit** | 实时语法检查、命名空间提示、类型跳转 | 必备 |
| **Error Lens** | 把 C# 语法/缺引用的红线直接显示在代码行尾，写完一眼发现低级错误，不用切回 Unity 等编译 | 强烈推荐 |
| **ShaderLabVSCode** / **HLSL Tools** | 写 URP 顶点色 Shader 时提供语法高亮与防拼写错 | 推荐 |

### 2. Trae MCP 工具（精准防幻觉）
| MCP 名称 | 作用 | 哪一步最需要 |
| :--- | :--- | :--- |
| **Context7 MCP** | 实时查询 Fish-Networking v4、Unity URP 最新官方文档，**彻底根治 Trae 瞎编过时 API（如把 FishNet v3 语法写进 v4）** | Sprint 1（URP Shader）、Sprint 4（Fish-Networking 联机） |
| **Unity MCP**（如 `CoplayDev/unity-mcp`） | 让 Trae 直接读取 Unity Console 日志与场景层级 | 可选（若安装调试耗时则跳过，手动贴 Console 前 3 条红字同样高效） |

### 3. Unity 侧第三方包（Package Manager / GitHub）
| 包名 / 插件 | 用途 | 接入阶段 |
| :--- | :--- | :--- |
| **Universal RP (URP)** | 核心渲染管线 | Phase 0（建工程时选 3D URP 模板） |
| **TextMeshPro** | 画板 UI、倒计时、击杀提示文字 | Phase 0（首次建 TMP 文本自动导入） |
| **lilToon** | 二次元赛璐璐描边 + 角色颜料溅射渲染 | Phase 3（二次元表现层） |
| **Fish-Networking (FishNet v4)** | Host 权威联机框架 | Phase 4（联机阶段） |
| **FizzySteamworks + Steamworks.NET** | Steam P2P 传输层（测试阶段直接用免费 AppID `480` Spacewar） | Phase 4（联机阶段） |
| **ParrelSync**（免费 GitHub Unity 插件） | 本机一键克隆双开 Unity 编辑器测 2 人联机，免去反复打包 | Phase 4（联机测试神技） |

---

## 三、 分阶段 Trae Skill（规则卡片）使用矩阵

Trae 面对超长全局规则容易遗忘。建议在 `.trae/rules/` 下按阶段启用或按需 `@` 以下 **6 张精简 Skill 卡片**（每张控制在 20 行内，精准喂给模型）：

| Skill 卡片名称 | 核心约束内容（写给 Trae 看的护栏） | 适用阶段 |
| :--- | :--- | :--- |
| **Skill-01: Unity-URP-SafeCoder** | 锁定 Unity 2022.3 LTS + Legacy Input + `JsonUtility`；命名空间 `PaintBlast.<Module>`；`Update` 内零 `new` 集合、零 `GetComponent`；所有序列化字段加 `[SerializeField]` 并做空值保护 | 全阶段（Sprint 1~5） |
| **Skill-02: VoxelMesh-Math-Guard** | 32×32 画布索引 `y * 32 + x`；Unity 左手坐标系三角形**顺时针绕序为正面**；每个面独立 4 顶点以便法线锐利（Flat Shading）；顶点色用 `Color32` 写入；原点严格对齐 `HandleOrigin(8,8)` | Sprint 1（体素建模） |
| **Skill-03: Physics-Comedy-Tuner** | 玩家使用 `CharacterController` + `_externalVelocity` 衰减模型（受后坐力/爆炸/蹦床叠加，受冰面改变阻尼）；断裂碎块使用独立 `GameObject` + `MeshCollider(convex=true)` + `Rigidbody`，5 秒自动销毁 | Sprint 1、Sprint 2 |
| **Skill-04: URP-LilToon-Visuals** | 体素枪使用极简 URP Unlit/SimpleLit 顶点色 Shader（单材质 1 DrawCall）；角色受击颜料溅身改材质 `_SplatterAmount` / `_SplatterColor`；2D 颜艺切换改材质 `MainTex` UV Offset | Sprint 1（枪械材质）、Sprint 3 |
| **Skill-05: FishNet-V4-SteamP2P** | 严格使用 FishNet v4 语法（`public readonly SyncVar<int> Score = new SyncVar<int>();`、`[ServerRpc]`、`[ObserversRpc]`、`InstanceFinder`）；画枪同步只传 `byte[1024]`；重建逻辑禁止使用 `UnityEngine.Random` | Sprint 4（联机同步） |
| **Skill-06: Unity-QA-Diff-Auditor** | 专查 6 类高发 Bug：0 像素空画布、全满 1024 像素超重卡死、数组越界、断线空引用、`Update` 内 GC、主播模式未替换远端武器 Mesh | 每个 Sprint 结束前 |

---

## 四、 全流程 5 阶段专业开发步骤（含防坑方案与 Prompt 模板）

### Phase 0：人工基建与工程初始化（0 积分）
1. 在 Unity Hub 新建 **Unity 2022.3 LTS — 3D (URP)** 工程，路径指向 `e:\游戏开发`（若提示目录非空，可先建在临时目录，再将 `Assets`、`Packages`、`ProjectSettings` 合并进 `e:\游戏开发`，确保保留 `.trae/`、`docs/` 和 `Assets/StreamingAssets/Configs/PaintsConfig.json`）。
2. 在 Unity 中打开 `Edit → Project Settings → Player → Active Input Handling`，确认设为 **Input Manager (Old)**（或 Both）。
3. 提前在 `Assets/Scripts/` 下建好空文件夹：`Canvas`、`Weapon`、`Combat`、`Network`、`Config`、`Editor`。

---

### Phase 1：Sprint 1 — 单机手绘颜料枪 MVP（拆为 5 个原子步）

> **本阶段目标**：实现“画枪 → 挤出 3D → 拿在手里开火 → 后坐力推飞 / 细长枪管震断”。**严格按 1.1 → 1.5 顺序，每步编译通过再开新对话做下一步。**

#### Step 1.1：配置加载器与 32×32 画布纯数据层
- **目标文件**：
  - `Assets/Scripts/Config/PaintsConfigData.cs`（严格匹配 `PaintsConfig.json` 的 `[Serializable]` 数据类 + `JsonUtility` 加载单例/静态方法）
  - `Assets/Scripts/Canvas/PaintCanvasData.cs`（`byte[1024]` 存储、画笔绘制、橡皮擦、BFS 连通域过滤、`< 5` 像素填充“耻辱小木棍”兜底）
- **使用模式 / Skill**：Trae Builder + `Skill-01`
- **关键技术标准答案（防 Trae 写错）**：
  - `PaintsConfig.json` 字段名必须逐字匹配：`version`、`globalFormulas`（含 `voxelSize`, `extrudeDepth`, `minValidPixels`, `fragileNeckThreshold`, `fragileLengthThreshold`, `baseDamagePerPixel`, `recoilPerPixel`, `moveSpeedPenaltyPerPixel`）、`paints[]`（含 `id`, `key`, `nameZh`, `hexColor`, `damageMultiplier`, `recoilMultiplier`, `fireRateMultiplier`, `projectileSpeed`, `effectType`, `effectRadius`, `knockbackForce`）。
  - BFS 起点：若 `(8,8)` 为空，螺旋搜索距离 `(8,8)` 最近的非空像素作为 BFS 种子；仅保留与种子四连通的像素。
- **复制给 Trae 的 Prompt**：
  > 请阅读 `@.trae/rules/project_rules.md`、`@docs/specs/01_PaintGunMVP.md` 和 `@Assets/StreamingAssets/Configs/PaintsConfig.json`。
  > 本次**只实现 Step 1.1**，创建以下 2 个纯 C# 脚本（不继承 MonoBehaviour，使用 Unity 原生 `JsonUtility`）：
  > 1. `Assets/Scripts/Config/PaintsConfigData.cs`（命名空间 `PaintBlast.Config`）：字段名与 `PaintsConfig.json` 完全一致，提供 `LoadFromStreamingAssets()` 方法和 `GetPaintById(byte id)`、`GetColor32ById(byte id)` 辅助方法。
  > 2. `Assets/Scripts/Canvas/PaintCanvasData.cs`（命名空间 `PaintBlast.Canvas`）：包含 `GridSize = 32`、`HandleOrigin = (8,8)`、`byte[] Pixels`、`PaintBrush(int cx, int cy, byte paintId, int radius)`、`Clear()`、`FilterConnectedAndFallback(int minValidPixels)`（从最靠近 `HandleOrigin` 的非空像素做四连通 BFS，丢弃孤立点；若有效像素 `< minValidPixels` 则自动填充一把横向 10 格木棍图案）。
  > 禁止创建其他脚本。

#### Step 1.2：32×32 2D 画板交互 UI
- **目标文件**：`Assets/Scripts/Canvas/PaintCanvasUI.cs`
- **使用模式 / Skill**：Trae Builder + `Skill-01`
- **关键技术标准答案**：
  - 使用一张 `32×32` 的 `Texture2D`（`FilterMode.Point`，`TextureWrapMode.Clamp`）赋给 `RawImage`，画笔落点通过 `RectTransformUtility.ScreenPointToLocalPointInRectangle` 映射到 `(0..31, 0..31)`。
  - 在 `(8,8)` 处画一个明显高亮色/十字标记提示握把点；支持鼠标拖拽插值（Bresenham 划线）防止快速划动断笔！
  - 对外暴露事件 `public event Action<byte[]> OnWeaponConfirmed;`。
- **复制给 Trae 的 Prompt**：
  > 请阅读 `@Assets/Scripts/Canvas/PaintCanvasData.cs` 和 `@Assets/Scripts/Config/PaintsConfigData.cs`。
  > 本次**只实现 Step 1.2**：创建 `Assets/Scripts/Canvas/PaintCanvasUI.cs`（命名空间 `PaintBlast.Canvas`）。
  > 要求：用 `RawImage` + `32x32 Point Filter Texture2D` 渲染画板，支持左键绘制（含 Bresenham 连线防断笔）、右键擦除、键盘 `1~6` 切换颜料、`[`/`]` 切换 1/2/3 笔刷大小、`C` 键清空、点击确认按钮触发 BFS 过滤并通过 `OnWeaponConfirmed` 事件输出 `byte[1024]`。在 `HandleOrigin(8,8)` 位置叠加淡色高亮标记。`Update` 内禁止 `new` 集合。

#### Step 1.3：2D → 3D 挤出体素网格生成器 + URP 顶点色 Shader
- **目标文件**：
  - `Assets/Scripts/Weapon/VoxelWeaponMesher.cs`
  - `Assets/Shaders/URP_VoxelVertexColor.shader`
- **使用模式 / Skill**：Trae Builder + `Skill-02` + `Skill-04`（如装了 Context7 可辅助查 URP Shader）
- **关键技术标准答案**：
  - 坐标映射：像素 `(x, y)` 对应本地中心 `((x - 8) * voxelSize, (y - 8) * voxelSize, 0)`，Z 轴范围 `[-depth/2, +depth/2]`。
  - 侧面剔除：仅当上下左右邻居为 `0` 或越界时才添加对应侧面（4 顶点 + 2 三角形），保证无内部冗余面。
  - **防黑面/背面剔除**：所有 6 个方向的 4 顶点顺序严格按 Unity 左手系顺时针朝外排列，并调用 `mesh.RecalculateNormals()` 和 `mesh.RecalculateBounds()`。
  - **URP 顶点色 Shader**：写一个极简兼容 URP 的 HLSL Shader（读 `COLOR` 语义的顶点色，加极简主光源漫反射 `dot(N, L)` 分层卡通阶梯 `step(0.3, ndotl)`，立刻拥有二次元硬阴影质感！）。
- **复制给 Trae 的 Prompt**：
  > 请阅读 `@docs/specs/01_PaintGunMVP.md` 第 2 节和 `@Assets/Scripts/Config/PaintsConfigData.cs`。
  > 本次**只实现 Step 1.3**：
  > 1. 创建 `Assets/Scripts/Weapon/VoxelWeaponMesher.cs`（命名空间 `PaintBlast.Weapon`），提供静态方法 `Mesh BuildMesh(byte[] pixels, PaintsConfig config, float voxelSize, float depth)`。将 `HandleOrigin(8,8)` 对齐到 `(0,0,0)`，只生成外露面，用 `Color32` 写入顶点色，每个面独立 4 顶点以保持锐利体素法线，确保 Unity 左手系顺时针正面绕序不出现背面剔除。
  > 2. 创建 `Assets/Shaders/URP_VoxelVertexColor.shader`，兼容 Unity 2022.3 URP，读取顶点色并结合主方向光做二阶赛璐璐明暗着色，保证整把枪仅 1 个 DrawCall。

#### Step 1.4：形状→属性公式与结构断裂拆分器
- **目标文件**：
  - `Assets/Scripts/Weapon/WeaponStatsCalculator.cs`（输出 `WeaponStats` 结构体：像素数 `N`、枪管长度 `L`、枪口本地坐标 `MuzzleLocalPos`、最细颈宽 `MinNeckWidth`、脆弱断点列 `BreakColumnX`、主颜料 `DominantPaintId`、最终伤害/后坐力/射速/移速惩罚/最大耐久）
  - `Assets/Scripts/Weapon/WeaponFractureHandler.cs`（按 `BreakColumnX` 将 `byte[1024]` 拆成 `leftPixels` 和 `rightPixels`，分别调用 `VoxelWeaponMesher.BuildMesh`，左半边更新手持枪并重算属性，右半边生成带 `Rigidbody` + 凸包 `MeshCollider` 的物理断节向前上方抛飞）
- **使用模式 / Skill**：Trae Builder + `Skill-01` + `Skill-03`
- **复制给 Trae 的 Prompt**：
  > 请阅读 `@docs/specs/01_PaintGunMVP.md` 第 3 节、`@Assets/Scripts/Config/PaintsConfigData.cs` 和 `@Assets/Scripts/Weapon/VoxelWeaponMesher.cs`。
  > 本次**只实现 Step 1.4**：
  > 1. 创建 `Assets/Scripts/Weapon/WeaponStatsCalculator.cs`（命名空间 `PaintBlast.Weapon`），定义 `WeaponStats` 结构体和静态方法 `Calculate(byte[] pixels, PaintsConfig config)`。计算有效像素数 `N`、最右列长度 `L`、枪口本地坐标 `MuzzleLocalPos`、握把到枪口间最小连续列高 `MinNeckWidth`、脆弱列 `BreakColumnX`、占比最高颜料 `DominantPaintId`，并结合 `PaintsConfig` 算出伤害、后坐力、射速、散布、移速倍率与是否脆弱（`MinNeckWidth <= fragileNeckThreshold && L > fragileLengthThreshold`）。
  > 2. 创建 `Assets/Scripts/Weapon/WeaponFractureHandler.cs`，提供拆分方法，将 `pixels` 按 `BreakColumnX` 拆为左右两份，右半部分生成带 `Rigidbody` 和 `MeshCollider(convex=true)` 的断节物体向前抛出并 6 秒后销毁。

#### Step 1.5：第一人称移动/射击闭环 + 一键建测试场景脚本
- **目标文件**：
  - `Assets/Scripts/Combat/FirstPersonPlayerController.cs`（`CharacterController` + `_externalVelocity` 外力推飞与阻尼衰减）
  - `Assets/Scripts/Combat/PaintProjectile.cs`（简易球体子弹 + 碰撞反馈）
  - `Assets/Scripts/Combat/PaintWeaponController.cs`（切换画板/战斗模式 `Tab` 键、左键开火、施加反向后坐力推飞、随机剥落边缘 1~2 像素重建 Mesh、耐久归零触发断裂、`R` 键一键回满颜料）
  - `Assets/Scripts/Editor/MvpSceneBuilder.cs`（**核心提效神器**：点击 Unity 顶部菜单 `PaintBlast → Build Sprint 1 MVP Scene`，自动生成地板、靶子、带第一人称相机的 Player、枪械挂点、画板 UI Canvas 与确认按钮，并自动连好所有引用！）
- **使用模式 / Skill**：Trae Builder + `Skill-01` + `Skill-03`
- **验收标准（进入 Unity 点 Play 实测）**：
  1. 点菜单一键建场景，按 Play 打开画板；
  2. 画一把**细长狙击枪**，连开几枪后枪管从最细处震断飞出；
  3. 按 `Tab` 重新画一把**巨型朱红方块炮**，朝脚下/前方开火能把自己狠狠推飞。

---

### Phase 2：Sprint 2 — 6 种颜料机制与可破坏素描地板（拆为 3 步）

| 步骤 | 核心模块与脚本 | 最省积分的工程解决方案 | 所需 Skill |
| :--- | :--- | :--- | :--- |
| **Step 2.1** | `Assets/Scripts/Combat/DestructibleFloorGrid.cs`<br>`DestructibleFloorTile.cs` | 预生成 `16×16` 素描方块地板（每块分配 `ushort TileId`），被**纯白橡皮擦**命中直接 `SetActive(false)` + 触发掉落，绝不做实时 Mesh 切割 | `Skill-01` |
| **Step 2.2** | `Assets/Scripts/Combat/PaintSurfaceZone.cs`<br>`PaintSurfaceManager.cs` | 地面颜料区域统一用简单圆片 Trigger + 对象池（最多保留 30 个）：<br>• **钴蓝**：降低玩家 `_groundFriction` 实现高速滑冰<br>• **明黄**：进入瞬间给 `_externalVelocity.y = bounceForce` 弹飞<br>• **翠绿**：减速 + 周期扣血 | `Skill-01`<br>`Skill-03` |
| **Step 2.3** | 升级 `PaintProjectile.cs` | 按 `PaintsConfig.effectType` 分发 6 种效果：<br>• **朱红**：`OverlapSphere` 范围爆炸 + 强击退<br>• **炭黑**：高伤害/高击退 + 在命中法线方向生成一个临时方块掩体（5 秒消失）<br>• **明黄**：子弹碰撞反弹 2 次 | `Skill-01`<br>`Skill-03` |

---

### Phase 3：Sprint 3 — 二次元角色、颜料溅身与 2D 颜艺（拆为 2 步）

> **参赛避坑**：不要把时间耗在复杂骨骼动画和骨骼蒙皮权重上。用 **LilToon + 简易三头身/VRoid 模型** 或 **萌系分件角色（头/身/手持挂点）+ 2D 颜艺表情板**，喜剧效果反而更炸裂。

| 步骤 | 核心模块与脚本 | 工程解决方案 | 所需 Skill |
| :--- | :--- | :--- | :--- |
| **Step 3.1** | `Assets/Scripts/Visuals/AnimeExpressionController.cs` | 制作一张 `2×2`（或 `3×2`）2D 表情图集（正常、咬牙开火、受击惊恐、淘汰蚊香眼 `>_<`），脚本通过修改 `MaterialPropertyBlock` 的 `_MainTex_ST` 瞬间切脸，零 GC 且不产生材质实例泄露 | `Skill-04` |
| **Step 3.2** | `Assets/Scripts/Visuals/PaintSplatterReceiver.cs` | 角色材质使用 LilToon（开启第 2 层贴图 Mask）或自定义 URP 赛璐璐 Shader，受击时通过 `MaterialPropertyBlock` 提升 `_SplatterAlpha` 并混合命中颜料色，每回合重置为 0 | `Skill-04` |

---

### Phase 4：Sprint 4 — Fish-Networking + Steam P2P 联机与 BO9 循环（拆为 4 步）

> **本阶段最容易烧积分！** 务必先装好 **Context7 MCP**，并在每条 Prompt 开头声明 `Skill-05`（锁定 FishNet v4 语法）。本机测试请装免费插件 **ParrelSync** 双开 Unity。

| 步骤 | 核心模块与脚本 | 网络同步契约（省带宽、零抖动） | 所需 Skill / MCP |
| :--- | :--- | :--- | :--- |
| **Step 4.1** | `Assets/Scripts/Network/SteamLobbyBootstrap.cs` | 接入 `FishNet` + `FizzySteamworks`（AppID `480`），实现极简 UI：创建房间 / 复制 LobbyID / 加入房间，附带单人靶场离线兜底入口 | `Skill-05`<br>Context7 MCP |
| **Step 4.2** | `Assets/Scripts/Network/NetworkWeaponSync.cs` | 客户端画完枪调用 `[ServerRpc]` 上报 `byte[1024]` → Host 校验长度并 `[ObserversRpc(BufferLast = true)]` 广播 → 各端本地确定性调用 `VoxelWeaponMesher.BuildMesh`；同时内置**主播打码开关**（本地将他人武器替换为纯色方块） | `Skill-05`<br>Context7 MCP |
| **Step 4.3** | `Assets/Scripts/Network/NetworkCombatSync.cs`<br>`NetworkFloorSync.cs` | 开火/断裂/地板擦除走 Host 权威验证：擦地板仅广播 `ushort tileId`；击杀/血量走 `SyncVar<int>` | `Skill-05` |
| **Step 4.4** | `Assets/Scripts/Network/MatchStateMachine.cs` | Host 驱动 BO9 状态机：`RuleSelect(5s) → Drawing(15s) → Showcase(3s) → Combat(40s) → RoundEnd(5s) → GalleryEnd`，所有倒计时与胜场通过 `SyncVar` 同步 | `Skill-05`<br>`Skill-06` |

---

### Phase 5：Sprint 5 — 6 种整活回合变体、幽灵画笔与结算打磨（拆为 3 步）

用“数据配置 + 极简开关”低成本实现高节目效果：

1. **6 种整活变体配置化（`Assets/StreamingAssets/Configs/RoundVariantsConfig.json`）**：
   - `常规创作`：默认参数。
   - `互赠礼物`：Host 收集齐全员 `byte[1024]` 后，循环右移一位 `(i + 1) % count` 再广播下发。
   - `熄灯盲画`：画板 UI 上盖一层纯黑遮罩，落笔瞬间闪烁 0.3 秒透明。
   - `低重力画室`：回合重力系数改为 `0.25f`，后坐力乘以 `1.6f`。
   - `巨物恐惧症`：武器挂点 `localScale = Vector3.one * 3f`。
   - `一笔画大师`：画板监测到鼠标 `GetMouseButtonUp(0)` 后直接锁定画布，禁止二次落笔。
2. **淘汰变身“幽灵画笔”**：淘汰玩家隐藏身体碰撞体、开启自由飞行相机，每 3 秒可在地图投下一团弱化版滑冰/蹦床颜料捣乱。
3. **美术馆搞笑颁奖 + 音效**：最后将全场玩家画过的武器 `byte[1024]` 摆在展台上，评选“最抽象画家（最少像素击杀）”、“牛顿宿敌（最大后坐力自杀）”等搞笑头衔。

---

## 五、 每次向 Trae 提问的黄金公式（直接套用）

为了防止 Trae 自由发挥浪费积分，每次发消息固定按以下 4 行格式写：

```text
【参考文档】@.trae/rules/project_rules.md @docs/Trae_Master_Playbook.md @<当前依赖的1~2个脚本>
【本次范围】只实现 Step X.X，仅创建/修改：<精确文件路径>
【硬性约束】Unity 2022.3 LTS (URP)，Legacy Input，JsonUtility，命名空间 PaintBlast.<Module>，Update 内零 GC，禁止改动其他文件。
【验收方式】生成后请列出在 Unity 中验证本步的 3 条操作步骤。
```

---

## 六、 建议立即执行的下一步动作

1. **先在 Unity Hub 创建 Unity 2022.3 LTS (URP) 工程**并合并进 `e:\游戏开发`（保留 `.trae/`、`docs/`、`Assets/StreamingAssets/`）。
2. 在 Trae 安装 **C#**、**Error Lens** 插件，并配置 **Context7 MCP**。
3. 在 Trae 中开启新对话，直接复制 **Phase 1 → Step 1.1** 的 Prompt 开始推进！
