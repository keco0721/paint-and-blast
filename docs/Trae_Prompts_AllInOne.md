# 《Paint & Blast》全流程 Trae 复制即用开发指令集（Step 1.1 → Step 5.3）

> **使用方式**：
> 1. **每完成一个小步（Step X.X）并在 Unity 确认编译无红字后，立刻新开一个 Trae 对话**再执行下一步（最省积分、防上下文污染）。
> 2. 所有指令均已绑定精准的 `@docs/skills/skill_0X.md` 规则卡片，直接整段复制发送给 Trae **Builder 模式**即可。
> 3. 若某一步在 Unity 出现编译报错，直接使用文末的 **【通用报错单轮止血指令】**。

---

## 0. 开工前准备清单（0 积分，人工 5 分钟完成）

1. Unity Hub 新建 **Unity 2022.3 LTS — 3D (URP)** 工程，合并至 `e:\游戏开发`（保留 `.trae/`、`docs/`、`Assets/StreamingAssets/Configs/PaintsConfig.json`）。
2. Unity 菜单 `Edit → Project Settings → Player → Active Input Handling` 设为 **Input Manager (Old)**（或 Both）。
3. Trae 扩展市场安装：`C#`、`Error Lens`；MCP 中配置 **Context7 MCP**（Sprint 4 联机前务必配好）。

---

## 一、 Sprint 1：单机手绘颜料枪 MVP（5 个原子步）

### Step 1.1：配置加载器 + 32×32 画布纯数据层
> **预期产出**：`PaintsConfigData.cs`、`PaintCanvasData.cs`

```text
请先阅读 @.trae/rules/project_rules.md @docs/skills/skill_01_urp_safecoder.md @docs/specs/01_PaintGunMVP.md @Assets/StreamingAssets/Configs/PaintsConfig.json

【本次任务：Step 1.1（仅创建以下 2 个纯 C# 文件，不继承 MonoBehaviour）】
1. 创建 Assets/Scripts/Config/PaintsConfigData.cs（命名空间 PaintBlast.Config）：
   - 定义与 PaintsConfig.json 字段名完全一致的 [System.Serializable] 数据类：PaintsConfig、GlobalFormulas、PaintDefinition。
   - 提供静态方法 PaintsConfig LoadFromStreamingAssets()（读取 Path.Combine(Application.streamingAssetsPath, "Configs/PaintsConfig.json")，用 JsonUtility.FromJson 解析，文件缺失时输出明确错误并返回内置默认配置防崩溃）。
   - 提供 GetPaintById(byte id) 和 Color32 GetColor32ById(byte id)（将 hexColor 转为 Color32 并缓存到数组避免重复解析）。

2. 创建 Assets/Scripts/Canvas/PaintCanvasData.cs（命名空间 PaintBlast.Canvas）：
   - 常量 public const int GridSize = 32;
   - 只读属性 public static readonly Vector2Int HandleOrigin = new Vector2Int(8, 8);
   - 数据数组 public byte[] Pixels = new byte[GridSize * GridSize];（索引 y * GridSize + x，0=空，1~6=颜料ID）。
   - 提供 Clear()、GetPixel(int x, int y)、SetPixel(int x, int y, byte id)（带越界保护）、PaintBrush(int cx, int cy, byte paintId, int brushSize)（支持 1/2/3 像素画笔）、DrawLine(int x0, int y0, int x1, int y1, byte paintId, int brushSize)（Bresenham 插值防断笔）。
   - 提供 int FilterConnectedAndFallback(int minValidPixels)：从距离 HandleOrigin 最近的非空像素做四连通 BFS，清除所有未连通的孤立悬浮像素；若剩余像素 < minValidPixels，清空后填充“耻辱小木棍”（从 x=6 到 x=16, y=8 的 1 号或 5 号颜料横向条），返回最终有效像素数。
   - 提供 byte[] ClonePixels() 方法。

禁止创建其他文件。完成后确认零语法错误。
```

---

### Step 1.2：32×32 2D 画板交互 UI
> **预期产出**：`PaintCanvasUI.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @Assets/Scripts/Config/PaintsConfigData.cs @Assets/Scripts/Canvas/PaintCanvasData.cs

【本次任务：Step 1.2（仅创建 1 个脚本）】
创建 Assets/Scripts/Canvas/PaintCanvasUI.cs（命名空间 PaintBlast.Canvas，继承 MonoBehaviour）：
- 序列化字段：[SerializeField] RawImage _canvasImage、[SerializeField] Button _confirmButton、[SerializeField] Button _clearButton、[SerializeField] Text _statusText（可用 UnityEngine.UI.Text 避免强依赖 TMP 字体资产）。
- 内部初始化一张 32×32、FilterMode.Point、TextureWrapMode.Clamp 的 Texture2D 赋给 _canvasImage；预分配 Color32[1024] 缓冲数组（Update 内禁止 new）。
- 交互功能：
  1. 鼠标在 _canvasImage 上按住左键绘制当前颜料（使用 DrawLine 与上一帧格子连线防断笔），按住右键擦除（paintId=0）。
  2. 键盘 1~6 切换当前颜料 ID，按 [ / ] 键切换 1/2/3 笔刷尺寸，按 C 键清空。
  3. 刷新纹理时，在 HandleOrigin(8,8) 处如果为空则显示柔和的高亮十字参考色（不写入 Pixels 数组），提示玩家握把位置。
  4. 点击 _confirmButton（或按 Enter）时调用 FilterConnectedAndFallback 并触发 public event Action<byte[]> OnWeaponConfirmed;。
  5. 提供公共方法 SelectPaint(int id)、SetBrushSize(int size)、SetCanvasVisible(bool visible)。

禁止创建其他文件，Update 内严禁 GC。
```

---

### Step 1.3：2D → 3D 挤出体素网格生成器 + URP 顶点色卡通 Shader
> **预期产出**：`VoxelWeaponMesher.cs`、`URP_VoxelVertexColor.shader`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/skills/skill_02_voxel_mesh.md @docs/skills/skill_04_urp_liltoon.md @Assets/Scripts/Config/PaintsConfigData.cs

【本次任务：Step 1.3（仅创建以下 2 个文件）】
1. 创建 Assets/Scripts/Weapon/VoxelWeaponMesher.cs（命名空间 PaintBlast.Weapon，纯静态工具类）：
   - 提供静态方法 public static Mesh BuildMesh(byte[] pixels, PaintsConfig config, float voxelSize, float depth, string meshName = "PaintGunMesh")。
   - 坐标映射：将 HandleOrigin(8,8) 对齐到本地坐标 (0,0,0)。像素 (x,y) 范围为 X:[(x-8)*voxelSize, (x-7)*voxelSize], Y:[(y-8)*voxelSize, (y-7)*voxelSize], Z:[-depth*0.5f, +depth*0.5f]。
   - 前/后面始终生成；上/下/左/右 4 个侧面仅在相邻像素为 0 或越界时才生成。
   - 每个面独立 4 顶点 + 2 三角形，严格按 Unity 左手坐标系顺时针正面绕序排列，确保从外部看绝无背面剔除。
   - 顶点色写入对应颜料的 Color32；若顶点数 > 65000 自动设置 mesh.indexFormat = IndexFormat.UInt32；最后调用 RecalculateNormals() 与 RecalculateBounds()。
   - 纯确定性实现，禁止任何 Random 调用。

2. 创建 Assets/Shaders/URP_VoxelVertexColor.shader：
   - Shader 名称："PaintBlast/URP_VoxelVertexColor"。
   - 兼容 Unity 2022.3 URP（使用 UniversalPipeline、Core.hlsl、Lighting.hlsl）。
   - 读取顶点色 float4 color : COLOR，结合 GetMainLight() 计算 ndotl 并做二阶赛璐璐分层着色（暗部系数 0.72，亮部 1.0），包含 ShadowCaster Pass 以支持投射阴影。

禁止创建其他文件。
```

---

### Step 1.4：形状→属性计算器 + 细长枪管结构断裂处理器
> **预期产出**：`WeaponStatsCalculator.cs`、`WeaponFractureHandler.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/skills/skill_03_physics_comedy.md @docs/specs/01_PaintGunMVP.md @Assets/Scripts/Config/PaintsConfigData.cs @Assets/Scripts/Weapon/VoxelWeaponMesher.cs

【本次任务：Step 1.4（仅创建以下 2 个文件）】
1. 创建 Assets/Scripts/Weapon/WeaponStatsCalculator.cs（命名空间 PaintBlast.Weapon）：
   - 定义 struct WeaponStats，包含：
     int ValidPixelCount、int BarrelLength、Vector3 MuzzleLocalPos、int MinNeckWidth、int BreakColumnX、bool IsFragile、int MaxDurability、byte DominantPaintId、float Damage、float RecoilForce、float FireInterval、float SpreadDegrees、float MoveSpeedMultiplier、float ProjectileSpeed。
   - 提供静态方法 public static WeaponStats Calculate(byte[] pixels, PaintsConfig config)：
     * 统计有效像素数 N，最右非空列 maxX，枪管长度 L = Mathf.Max(1, maxX - 8)。
     * 计算最右列非空像素的平均 Y，换算为 MuzzleLocalPos（相对 HandleOrigin(8,8) 的本地三维坐标，X 取 (maxX - 7) * voxelSize）。
     * 从 x = 8 到 maxX 逐列统计连续/有效像素高度，记录最小高度 MinNeckWidth 与对应列 BreakColumnX。
     * 若 MinNeckWidth <= config.globalFormulas.fragileNeckThreshold 且 L > config.globalFormulas.fragileLengthThreshold，则 IsFragile = true，MaxDurability = Mathf.Clamp(MinNeckWidth * 2 + 2, 3, 8)；否则 IsFragile = false，MaxDurability = 999。
     * 统计占比最高颜料 DominantPaintId，结合 config 计算 Damage、RecoilForce、FireInterval、MoveSpeedMultiplier（下限 Clamp 在 0.35f 防止满画布卡死）、SpreadDegrees（L 越长散布越小）。

2. 创建 Assets/Scripts/Weapon/WeaponFractureHandler.cs（命名空间 PaintBlast.Weapon）：
   - 提供静态方法 public static byte[] FractureWeapon(byte[] currentPixels, int breakColumnX, Transform weaponTransform, Material weaponMaterial, PaintsConfig config)：
     * 按 breakColumnX 拆分：x < breakColumnX 保留为 leftPixels，x >= breakColumnX 提取为 rightPixels。
     * 若 rightPixels 存在有效像素，在 weaponTransform 的当前世界位置和旋转处动态创建一个断节 GameObject，调用 VoxelWeaponMesher.BuildMesh 赋给 MeshFilter/MeshRenderer，添加 MeshCollider(convex=true) 和 Rigidbody，施加向前上方冲量与随机扭矩，6 秒后 Destroy。
     * 返回 leftPixels 供手持武器重建。

禁止创建其他文件。
```

---

### Step 1.5：第一人称控制器、射击闭环与“一键建测试场景”Editor 工具
> **预期产出**：`FirstPersonPlayerController.cs`、`PaintProjectile.cs`、`PaintWeaponController.cs`、`MvpSceneBuilder.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/skills/skill_03_physics_comedy.md @Assets/Scripts/Canvas/PaintCanvasUI.cs @Assets/Scripts/Weapon/VoxelWeaponMesher.cs @Assets/Scripts/Weapon/WeaponStatsCalculator.cs @Assets/Scripts/Weapon/WeaponFractureHandler.cs

【本次任务：Step 1.5（创建以下 4 个脚本，打通 Sprint 1 完整试玩闭环）】
1. Assets/Scripts/Combat/FirstPersonPlayerController.cs（命名空间 PaintBlast.Combat）：
   - 依赖 CharacterController，WASD 移动 + 鼠标视角旋转 + 空格跳跃。
   - 维护 Vector3 _externalVelocity 与 float _groundFriction（默认 8f），提供 public void AddImpulse(Vector3 impulse) 与 public void SetMoveSpeedMultiplier(float mult) 与 public void SetInputEnabled(bool enabled)。
   - 后坐力推飞逻辑：AddImpulse 直接叠加到 _externalVelocity，水平分量按 _groundFriction 衰减，垂直分量受重力影响，确保巨型红炮朝脚下或前方开火能把玩家明显推飞。

2. Assets/Scripts/Combat/PaintProjectile.cs（命名空间 PaintBlast.Combat）：
   - 简单球体弹丸，提供 Initialize(Vector3 velocity, Color32 color, PaintDefinition paintDef, float damage)，飞行 4 秒或碰撞后销毁，命中带 Rigidbody 物体时施加击退力。

3. Assets/Scripts/Combat/PaintWeaponController.cs（命名空间 PaintBlast.Combat）：
   - 引用 PaintCanvasUI、FirstPersonPlayerController、Transform _weaponHolder、MeshFilter _weaponMeshFilter、MeshRenderer _weaponMeshRenderer、Material _weaponMaterial。
   - 监听 PaintCanvasUI.OnWeaponConfirmed：缓存原始像素 _originalPixels，克隆当前像素 _currentPixels，调用 VoxelWeaponMesher 与 WeaponStatsCalculator 生成武器，关闭画板并锁定鼠标进入战斗状态。
   - 战斗状态下：按 Tab 键切回画板重画；按 R 键恢复满像素与满耐久；按住/点击左键按 FireInterval 开火：
     * 从 MuzzleLocalPos 世界坐标发射 PaintProjectile；
     * 对玩家施加反向后坐力推力（-cameraTransform.forward * _stats.RecoilForce）；
     * 随机让枪身边缘 1~2 个非握把像素剥落并重建 Mesh；
     * 若 _stats.IsFragile，扣除耐久，耐久归零时调用 WeaponFractureHandler.FractureWeapon 震断枪管并重建左半边断枪。

4. Assets/Scripts/Editor/MvpSceneBuilder.cs（命名空间 PaintBlast.Editor，放在 Editor 目录下）：
   - 添加菜单 [MenuItem("PaintBlast/Build Sprint 1 MVP Scene")]。
   - 点击后一键在当前场景自动生成：方向光、大型素描色地板、3 个带 Rigidbody 的测试靶子方块、Player（含 CharacterController + MainCamera + WeaponHolder + PaintWeaponController + FirstPersonPlayerController）、Canvas（含 32x32 画板 RawImage、确认/清空按钮、状态提示文本与 PaintCanvasUI），使用 PaintBlast/URP_VoxelVertexColor 创建武器材质球，并自动通过 SerializedObject 连接好所有脚本的 [SerializeField] 引用！

完成后列出在 Unity 中点击菜单并验收“细长狙击枪震断 + 巨型红炮推飞”的 3 个步骤。
```

> **Sprint 1 实测验收**：点 Unity 菜单 `PaintBlast → Build Sprint 1 MVP Scene`，按 Play 测试通过后，执行一次文末【QA 排雷指令】，再进入 Sprint 2。

---

## 二、 Sprint 2：6 种颜料机制与可破坏素描地板（3 个原子步）

### Step 2.1：可破坏素描方块地板网格（纯白橡皮擦地形杀）
> **预期产出**：`DestructibleFloorTile.cs`、`DestructibleFloorGrid.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/Architecture.md

【本次任务：Step 2.1（仅创建 2 个脚本）】
1. Assets/Scripts/Combat/DestructibleFloorTile.cs（命名空间 PaintBlast.Combat）：
   - 属性 public ushort TileId { get; private set; } 与 public bool IsErased { get; private set; }。
   - 提供 Initialize(ushort id)、Erase()（隐藏渲染与碰撞体，标记 IsErased=true）与 Restore()（恢复显示与碰撞）。
2. Assets/Scripts/Combat/DestructibleFloorGrid.cs（命名空间 PaintBlast.Combat）：
   - 启动时（或通过公共方法 GenerateGrid(int width = 16, int depth = 16, float tileSize = 2f)）生成 width×depth 的素描地板方块矩阵，自动分配连续 ushort TileId 并缓存到数组 _tiles[]。
   - 提供 public void EraseTileById(ushort tileId)（为后续联机同步预留确定性接口）、public void EraseTilesInRadius(Vector3 worldPos, float radius)（返回受影响的 tileId 列表或直接擦除）、public void ResetAllTiles()。

禁止修改其他文件。
```

---

### Step 2.2：地面颜料交互区（钴蓝滑冰 / 明黄蹦床 / 翠绿腐蚀）与对象池
> **预期产出**：`PaintSurfaceZone.cs`、`PaintSurfaceManager.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/skills/skill_03_physics_comedy.md @Assets/Scripts/Combat/FirstPersonPlayerController.cs

【本次任务：Step 2.2（创建 2 个脚本，并仅在 FirstPersonPlayerController.cs 增加摩擦/减速/受击接口）】
1. 在 Assets/Scripts/Combat/FirstPersonPlayerController.cs 中补充最小接口：
   - SetSurfaceModifiers(float friction, float speedMultiplier)
   - ResetSurfaceModifiers()
   - TakeDamage(float amount)（先打印日志并预留 event Action<float, byte> OnDamaged）

2. 创建 Assets/Scripts/Combat/PaintSurfaceZone.cs（命名空间 PaintBlast.Combat）：
   - 挂载在扁平圆盘 Trigger 上，记录 effectType（"IceSurface" / "BouncePad" / "CorrosionDot"）、radius、lifetime（默认 8 秒）。
   - 玩家进入/停留时：
     * IceSurface：将玩家摩擦降为 0.6f、移速提高 1.35f；
     * BouncePad：触发瞬间给玩家 AddImpulse(Vector3.up * 14f)（带 0.35s 冷却防连续叠加）；
     * CorrosionDot：移速降为 0.55f，每 0.5 秒调用一次 TakeDamage(5f)。
   - 离开或超时回收时恢复玩家默认摩擦与移速。

3. 创建 Assets/Scripts/Combat/PaintSurfaceManager.cs（命名空间 PaintBlast.Combat）：
   - 单例管理器，内部用固定上限 30 个的循环队列对象池复用 PaintSurfaceZone（超出时回收最早的圆盘），提供 SpawnZone(Vector3 pos, Vector3 normal, PaintDefinition paintDef) 与 ClearAllZones()。

禁止修改其他无关脚本。
```

---

### Step 2.3：升级子弹系统实现全部 6 种颜料机制
> **预期产出**：升级 `PaintProjectile.cs` + 临时炭黑掩体池

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/skills/skill_03_physics_comedy.md @Assets/Scripts/Combat/PaintProjectile.cs @Assets/Scripts/Combat/PaintSurfaceManager.cs @Assets/Scripts/Combat/DestructibleFloorGrid.cs

【本次任务：Step 2.3（更新 PaintProjectile.cs，接入全部 6 种颜料效果）】
请根据 PaintDefinition.effectType 在碰撞回调中分发 6 种行为（使用 Physics.OverlapSphereNonAlloc 预分配 Collider[16] 避免 GC）：
1. "Explosion"（朱红）：对半径 effectRadius 内玩家与刚体施加径向击退与范围伤害（对玩家调用 AddImpulse）。
2. "IceSurface"（钴蓝）：命中地面/物体时调用 PaintSurfaceManager.SpawnZone 生成滑冰区。
3. "BouncePad"（明黄）：子弹支持反弹 2 次（前 2 次碰撞按法线 Vector3.Reflect 弹射，第 3 次或命中地面时调用 PaintSurfaceManager.SpawnZone 生成蹦床）。
4. "CorrosionDot"（翠绿）：命中后生成腐蚀粘滞区。
5. "HeavyKnockback"（炭黑）：对命中目标施加高额击退，并在命中点沿法线偏移生成一个 1.2×1.2×0.6 的临时炭黑掩体方块（5 秒后自动销毁，全局上限 15 个）。
6. "EraseFloorTile"（纯白）：检测命中或半径内 DestructibleFloorTile，调用 DestructibleFloorGrid.EraseTilesInRadius 擦除地板制造地形杀。

禁止修改其他不相关脚本。
```

---

## 三、 Sprint 3：二次元表现层（2D 颜艺 + 颜料溅身，2 个原子步）

### Step 3.1：2D 颜艺表情 UV 切换器（零 GC）
> **预期产出**：`AnimeExpressionController.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/skills/skill_04_urp_liltoon.md

【本次任务：Step 3.1（仅创建 1 个脚本）】
创建 Assets/Scripts/Visuals/AnimeExpressionController.cs（命名空间 PaintBlast.Visuals）：
- 定义枚举 ExpressionType { Normal = 0, Firing = 1, Panic = 2, DizzyKO = 3 }。
- 面向 2×2 表情贴图图集，使用缓存的 MaterialPropertyBlock 修改目标 Renderer 的 _BaseMap_ST 与 _MainTex_ST（tiling=(0.5, 0.5)，offset 按 4 个象限映射），严禁访问 renderer.material。
- 提供 SetExpression(ExpressionType expr, float duration = 0f)：若 duration > 0 则倒计时结束后自动恢复 Normal（在 Update 中用 float 计时器实现，不开协程避免 GC）。
```

---

### Step 3.2：角色颜料溅身接收器 + URP 赛璐璐溅射 Shader
> **预期产出**：`PaintSplatterReceiver.cs`、`URP_ToonSplatter.shader`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/skills/skill_04_urp_liltoon.md

【本次任务：Step 3.2（创建 2 个文件）】
1. 创建 Assets/Shaders/URP_ToonSplatter.shader（Shader 名 "PaintBlast/URP_ToonSplatter"）：
   - 兼容 Unity 2022.3 URP，二阶赛璐璐明暗，支持基础贴图 _BaseMap、颜色 _BaseColor、噪声/溅射遮罩 _SplatterMask、溅射颜色 _SplatterColor、溅射强度 _SplatterAmount(0~1)。
   - 片元着色器用 step(1.0 - _SplatterAmount, mask) 将 _SplatterColor 硬边涂鸦风格覆盖到角色表面。
2. 创建 Assets/Scripts/Visuals/PaintSplatterReceiver.cs（命名空间 PaintBlast.Visuals）：
   - 缓存角色所有 SkinnedMeshRenderer / MeshRenderer 与一个 MaterialPropertyBlock。
   - 提供 ApplySplatter(Color32 paintColor, float addAmount = 0.25f)（累加 _SplatterAmount 至最多 0.9 并混合颜色）与 ClearSplatter()（回合重置清零）。
```

---

## 四、 Sprint 4：Fish-Networking v4 + Steam P2P 联机与 BO9 循环（4 个原子步）

> **重要前置**：进入本阶段前，先在 Unity 安装 **Fish-Networking v4**、**FizzySteamworks + Steamworks.NET**（AppID 填 `480`）和 **ParrelSync**；在 Trae 启用 **Context7 MCP**。

### Step 4.1：Steam P2P 房间引导器与离线靶场兜底
> **预期产出**：`SteamLobbyBootstrap.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/skills/skill_05_fishnet_v4.md @docs/Architecture.md
（如需确认 FishNet v4 API 请调用 Context7 MCP 查询 Fish-Networking 文档）

【本次任务：Step 4.1（仅创建 1 个脚本）】
创建 Assets/Scripts/Network/SteamLobbyBootstrap.cs（命名空间 PaintBlast.Network）：
- 提供极简联机大厅控制接口：
  1. StartHost()：启动 FishNet ServerManager + ClientManager（兼容 Tugboat 本机测试与 FizzySteamworks Steam P2P，不硬编码绑定单一 Transport）。
  2. JoinByAddress(string addressOrSteamId)：作为客户端连接指定地址/SteamID。
  3. StartOfflinePractice()：单人画枪靶场兜底模式（本地 Host 立刻开玩）。
  4. Disconnect()：安全断开并返回大厅。
- 监听连接状态事件，向外提供状态文本回调供 UI 展示。
```

---

### Step 4.2：核心画作同步（`byte[1024]`）+ 主播打码保护模式
> **预期产出**：`NetworkWeaponSync.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/skills/skill_02_voxel_mesh.md @docs/skills/skill_05_fishnet_v4.md @Assets/Scripts/Weapon/VoxelWeaponMesher.cs @Assets/Scripts/Weapon/WeaponStatsCalculator.cs

【本次任务：Step 4.2（仅创建 1 个脚本）】
创建 Assets/Scripts/Network/NetworkWeaponSync.cs（命名空间 PaintBlast.Network，继承 NetworkBehaviour）：
- 提供静态主播保护开关 public static bool StreamerCensorMode { get; set; } 与刷新事件。
- 客户端确认画枪后调用 [ServerRpc] ServerSubmitWeaponPixels(byte[] pixels)：
  * 服务端严格校验 pixels != null && pixels.Length == 1024（非法则回退为小木棍数组）。
  * 服务端调用 [ObserversRpc(BufferLast = true)] ObserversApplyWeaponPixels(byte[] pixels)。
- 各客户端收到 ObserversApplyWeaponPixels 后：
  * 无论是否开启主播模式，都用真实 pixels 调用 WeaponStatsCalculator.Calculate 确保全端数值一致；
  * 若 StreamerCensorMode == true 且 !IsOwner，则用统一纯色长方体替代网格渲染，否则调用 VoxelWeaponMesher.BuildMesh 渲染真实手绘武器。
- 严格使用 FishNet v4 语法（IsServerInitialized、IsOwner、SyncVar<T>）。
```

---

### Step 4.3：联机战斗、击退、断裂与可破坏地板同步
> **预期产出**：`NetworkCombatSync.cs`、`NetworkFloorSync.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/skills/skill_05_fishnet_v4.md @Assets/Scripts/Combat/DestructibleFloorGrid.cs

【本次任务：Step 4.3（创建 2 个脚本）】
1. Assets/Scripts/Network/NetworkFloorSync.cs（继承 NetworkBehaviour）：
   - 持有场景中 DestructibleFloorGrid 引用。
   - 提供服务端方法 ServerEraseTiles(ushort[] tileIds)，校验后通过 [ObserversRpc] ObserversEraseTiles(ushort[] tileIds) 通知全员调用 DestructibleFloorGrid.EraseTileById。
   - 提供 ServerResetFloor() → [ObserversRpc] ObserversResetFloor() 用于新回合恢复地板。

2. Assets/Scripts/Network/NetworkCombatSync.cs（继承 NetworkBehaviour）：
   - 使用 FishNet v4 泛型 SyncVar：public readonly SyncVar<int> Health = new SyncVar<int>(100); 与 public readonly SyncVar<bool> IsAlive = new SyncVar<bool>(true);。
   - 开火同步：[ServerRpc] ServerRequestFire(Vector3 origin, Vector3 direction, byte paintId) → [ObserversRpc] ObserversPlayFireVisual(...)。
   - 伤害与击退由 Host 权威结算，死亡时将 IsAlive.Value = false 并通知 MatchStateMachine。
```

---

### Step 4.4：BO9 回合制主状态机
> **预期产出**：`MatchStateMachine.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/skills/skill_05_fishnet_v4.md @docs/GDD.md

【本次任务：Step 4.4（仅创建 1 个脚本）】
创建 Assets/Scripts/Network/MatchStateMachine.cs（命名空间 PaintBlast.Network，继承 NetworkBehaviour）：
- 定义枚举 MatchPhase { Lobby, RuleSelect, Drawing, Showcase, Combat, RoundEnd, GalleryEnd }。
- 使用 FishNet v4 泛型 SyncVar：
  * public readonly SyncVar<MatchPhase> CurrentPhase = new SyncVar<MatchPhase>(MatchPhase.Lobby);
  * public readonly SyncVar<float> PhaseTimer = new SyncVar<float>(0f);
  * public readonly SyncVar<int> CurrentRound = new SyncVar<int>(0);
  * public readonly SyncVar<int> ActiveVariantId = new SyncVar<int>(0);
- Host 在 Update 中驱动倒计时流转：RuleSelect(5s) → Drawing(15s) → Showcase(3s) → Combat(40s) → RoundEnd(5s)，某玩家先达 5 胜（BO9）或打满 9 回合进入 GalleryEnd。
- 特殊边界防护：Drawing 阶段倒计时归零自动强制收取未提交玩家的画作（空画布发小木棍），绝不因某玩家掉线或挂机而卡死状态机。
```

---

## 五、 Sprint 5：6 种整活变体、幽灵画笔与美术馆结算（3 个原子步）

### Step 5.1：6 种整活回合变体配置与逻辑接入
> **预期产出**：`RoundVariantsConfig.json`、`RoundVariantManager.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/GDD.md @Assets/Scripts/Network/MatchStateMachine.cs

【本次任务：Step 5.1（创建 1 个 JSON 配置 + 1 个脚本）】
1. 创建 Assets/StreamingAssets/Configs/RoundVariantsConfig.json，定义 6 种整活变体（id 0~5）：
   0=常规创作、1=互赠礼物（Host 将收集到的 byte[1024] 循环移位分配给下一位玩家）、2=熄灯盲画（画板覆盖纯黑遮罩仅落笔闪光 0.3s）、3=低重力画室（重力 0.25x，后坐力 1.6x）、4=巨物恐惧症（武器缩放 3.0x）、5=一笔画大师（松开鼠标左键后立即锁定画布）。
2. 创建 Assets/Scripts/Combat/RoundVariantManager.cs（命名空间 PaintBlast.Combat），用 JsonUtility 加载配置，提供 ApplyVariant(int variantId) 统一修改重力、武器缩放倍率、画板模式（熄灯/一笔画）与礼物交换规则。
```

---

### Step 5.2：淘汰变身“幽灵画笔”捣乱模式
> **预期产出**：`GhostBrushController.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @Assets/Scripts/Combat/PaintSurfaceManager.cs

【本次任务：Step 5.2（仅创建 1 个脚本）】
创建 Assets/Scripts/Combat/GhostBrushController.cs（命名空间 PaintBlast.Combat）：
- 当玩家本回合被淘汰（IsAlive == false）时启用：禁用地面碰撞，切换为自由飞行摄像机视角（WASD + E/Q 升降）。
- 每 3 秒冷却完毕后，按左键可向准星指向的地面发射一团弱化版“滑冰或蹦床”颜料捣乱（调用 PaintSurfaceManager.SpawnZone 或联机 ServerRpc），回合结束自动退出幽灵态。
```

---

### Step 5.3：3D 美术馆搞笑颁奖结算 + 轻量音效管理器
> **预期产出**：`GalleryAwardManager.cs`、`SimpleAudioManager.cs`

```text
请先阅读 @docs/skills/skill_01_urp_safecoder.md @docs/GDD.md

【本次任务：Step 5.3（创建 2 个脚本）】
1. Assets/Scripts/Combat/GalleryAwardManager.cs（命名空间 PaintBlast.Combat）：
   - 记录整局关键趣味数据（每人最少像素击杀数、最大后坐力自杀次数、枪管震断次数、最后一局画作 byte[1024]）。
   - 进入 GalleryEnd 时，在展台点位生成各玩家代表作的 3D 武器旋转展示，并输出 3 个搞笑颁奖头衔（“最抽象画家”、“牛顿宿敌”、“豆腐渣工程大师”）。
2. Assets/Scripts/Combat/SimpleAudioManager.cs（命名空间 PaintBlast.Combat）：
   - 极简 AudioSource 池（预分配 8 个），支持播放开火、震断、爆炸、弹跳、擦除地板、倒计时提示音；所有 AudioClip 为空时静默跳过，绝不报 NullReferenceException。
```

---

## 六、 通用救火与阶段验收指令（随时复制使用）

### 救火模板 A：Unity 编译红字单轮止血（最省积分）
```text
我在 Unity 2022.3 LTS 中遇到以下编译错误，请【仅修复这几处错误】，禁止重构其他正常代码，禁止改动已有公共方法签名，不要顺手创建新文件：

【粘贴 Unity Console 前 3 条红字，保留文件名与行号】
```

### 救火模板 B：运行期 `NullReferenceException` 定位
```text
运行 Play 模式时触发了以下异常，请检查对应文件并补充安全判空或修复初始化顺序（禁止修改 .unity 文件，如缺少 Inspector 引用请列出需拖入的字段名）：

【粘贴异常堆栈前 10 行】
```

### 阶段收尾模板 C：每个 Sprint 结束前的 QA 排雷审查
```text
请切换到 QA 审查视角，阅读 @docs/skills/skill_06_qa_auditor.md 以及本次 Sprint 新增/修改的脚本。
逐项排查：0 像素空画布、1024 满画布卡死、数组越界、Update 内 GC、断线/空引用、联机随机性不一致、主播打码失效。
先只输出【问题清单（文件+行号+风险等级）】，不要直接大改代码，等我确认后再定点修复。
```
