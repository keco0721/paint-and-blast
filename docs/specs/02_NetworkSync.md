# Sprint 4 开发规格书：Fish-Networking v4 联机同步与 BO9 回合状态机

> **给 Trae 的指令**：本规格书承接 Sprint 1（单机手绘颜料枪 MVP）与 Sprint 2（6 颜料机制 + 可破坏地板），实现 Host 权威的多人联机层。
> **严禁**手改 `.unity` / `.prefab` / `.meta`；所有挂载与连线通过 `Assets/Scripts/Editor/` 下的 `[MenuItem]` 一键建场景脚本完成。
> **严禁**在 C# 中硬编码任何数值——本规格书引用的全部系数均来自 `Assets/StreamingAssets/Configs/*.json`。

---

## 0. 本次依赖契约（Sprint 1/2 必须已交付且签名不可变）

以下类型与签名是本 Sprint 的**输入契约**。若 Sprint 1/2 实际签名与此不符，**先停下并回报**，禁止在 Sprint 4 内单方面改动上游签名。

| 脚本路径 | 命名空间 | 关键公开成员（必须存在） |
| :--- | :--- | :--- |
| `Assets/Scripts/Config/PaintsConfigData.cs` | `PaintBlast.Config` | `class PaintsConfig`（含 `GlobalFormulas globalFormulas`、`PaintDef[] paints`）；`PaintsConfig.LoadFromStreamingAssets()`；`PaintsConfig.GetPaintById(byte id)`；`PaintsConfig.GetColor32ById(byte id)` |
| `Assets/Scripts/Canvas/PaintCanvasData.cs` | `PaintBlast.Canvas` | `const int GridSize = 32`；`Vector2Int HandleOrigin = (8,8)`；`byte[] Pixels`；`byte[] FilterConnectedAndFallback(int minValidPixels)` |
| `Assets/Scripts/Weapon/VoxelWeaponMesher.cs` | `PaintBlast.Weapon` | `static Mesh BuildMesh(byte[] pixels, PaintsConfig config, float voxelSize, float depth)` |
| `Assets/Scripts/Weapon/WeaponStatsCalculator.cs` | `PaintBlast.Weapon` | `struct WeaponStats`；`static WeaponStats Calculate(byte[] pixels, PaintsConfig config)` |
| `Assets/Scripts/Combat/DestructibleFloorGrid.cs` | `PaintBlast.Combat` | `ushort[] GetTileIds()`；`void EraseTileById(ushort tileId)`；`void ResetAllTiles()` |
| `Assets/Scripts/Combat/PaintProjectile.cs` | `PaintBlast.Combat` | `byte PaintId`；`Vector3 Direction`；`float Speed`；`void ApplyEffect(...)` |

> 若 `PaintsConfig` 尚未包含本规格书新增的 `globalFormulas` 字段（如 `damagePixelExponent`、`fragileBreakShots`），在 Sprint 4 的**第 1 步**中一并补齐 `PaintsConfigData.cs` 的 `[Serializable]` 字段定义，**只允许新增字段，不允许改名或删除既有字段**。

---

## 1. 配置文件契约（数据与逻辑分离）

### 1.1 文件清单

| 路径 | 用途 | 消费方 |
| :--- | :--- | :--- |
| `Assets/StreamingAssets/Configs/PaintsConfig.json` | 6 颜料属性 + 全局武器公式系数 | `WeaponStatsCalculator`、`NetworkWeaponSync` |
| `Assets/StreamingAssets/Configs/CombatConfig.json` | 玩家血量/击退/颜料效果/计分 | `NetworkCombatSync` |
| `Assets/StreamingAssets/Configs/RoundRulesConfig.json` | BO9 规则、阶段时长、6 变体、落后补偿、颁奖 | `MatchStateMachine` |
| `Assets/StreamingAssets/Configs/NetworkConfig.json` | 联机带宽/校验/主播模式/反作弊/时序 | 全部 Network 脚本 |

### 1.2 加载约定

- 统一使用 `UnityEngine.JsonUtility`，**禁止**引入 Newtonsoft.Json。
- 加载路径：`Path.Combine(Application.streamingAssetsPath, "Configs/xxx.json")`，使用 `File.ReadAllText`。
- **必须在 `Awake` 中同步加载并缓存到静态字段**（`StreamingAssets` 在桌面端可直接 `File` 读取；WebGL 需 `UnityWebRequest`，本项目锁定 Steam 桌面端，不做 WebGL 分支）。
- 反序列化失败（文件缺失 / JSON 非法）时：使用代码内的**安全兜底常量**（= 本规格书给出的初值）继续运行，并 `Debug.LogError` 打印，**禁止抛异常导致游戏崩溃**。

### 1.3 `JsonUtility` 硬约束（Trae 必读）

`JsonUtility` **不支持**以下写法，本规格书已规避，编码时不得引入：

- ❌ 顶层数组（顶层必须是对象）
- ❌ `Dictionary` / `Dictionary<string, T>`
- ❌ 多态字段、`[SerializeReference]`
- ❌ 属性（`public int X { get; set; }`）→ **必须用 public 字段**
- ❌ `float` 数组嵌套对象以外的复杂泛型

因此本规格书所有配置结构均为**「顶层对象 + public 字段 + 数组」**的纯 POCO，`[Serializable]` 标注每一个被嵌套的结构。

### 1.4 新增配置数据类（脚本路径与类名）

| 脚本路径 | 命名空间 | 类名 | 字段（public，名称必须与 JSON 键完全一致） |
| :--- | :--- | :--- | :--- |
| `Assets/Scripts/Config/CombatConfigData.cs` | `PaintBlast.Config` | `CombatConfig` | `PlayerDef player`、`KnockbackDef knockback`、`PaintEffectDef paintEffects`、`ScoringDef scoring` |
| `Assets/Scripts/Config/CombatConfigData.cs` | `PaintBlast.Config` | `PlayerDef` | `maxHealth`、`moveSpeed`、`jumpHeight`、`respawnDelaySeconds`、`spectatorAfterDeath`、`damageTakenMultiplier`、`falloffStartMeters`、`falloffEndMeters`、`falloffMinMultiplier`、`headshotMultiplier` |
| `Assets/Scripts/Config/CombatConfigData.cs` | `PaintBlast.Config` | `KnockbackDef` | `selfRecoilScale`、`selfRecoilToSpeed`、`explosionKnockbackScale`、`maxLaunchSpeed`、`launchUpBias`、`groundFriction`、`iceFriction`、`airFriction` |
| `Assets/Scripts/Config/CombatConfigData.cs` | `PaintBlast.Config` | `PaintEffectDef` | `explosionDamageMultiplier`、`explosionFalloffExponent`、`corrosionTickIntervalSeconds`、`iceSlowDurationSeconds`、`bouncePadForce`、`coverBlockLifetimeSeconds`、`eraserTileLifetimeSeconds`、`projectileMaxLifetimeSeconds`、`projectileGravity` |
| `Assets/Scripts/Config/CombatConfigData.cs` | `PaintBlast.Config` | `ScoringDef` | `killScore`、`assistWindowSeconds`、`assistScore`、`roundWinScore`、`comboBonusPerKill`、`maxComboBonus` |
| `Assets/Scripts/Config/RoundRulesData.cs` | `PaintBlast.Config` | `RoundRulesConfig` | `MatchDef match`、`PhaseDef[] phases`、`PaintBudgetDef paintBudget`、`CatchUpDef catchUp`、`VariantDef[] variants`、`AwardDef[] awards` |
| `Assets/Scripts/Config/RoundRulesData.cs` | `PaintBlast.Config` | `MatchDef` | `format`、`winsToTakeMatch`、`maxRounds`、`minPlayersToStart`、`maxPlayers`、`roundWinnerRule`、`drawRule` |
| `Assets/Scripts/Config/RoundRulesData.cs` | `PaintBlast.Config` | `PhaseDef` | `id`、`key`、`nameZh`、`durationSeconds`、`allowEarlyExit` |
| `Assets/Scripts/Config/RoundRulesData.cs` | `PaintBlast.Config` | `PaintBudgetDef` | `basePixelsPerRound`、`minPixelsPerRound`、`maxPixelsPerRound`、`pixelsPerPaintSecond`、`eraserRefundRatio` |
| `Assets/Scripts/Config/RoundRulesData.cs` | `PaintBlast.Config` | `CatchUpDef` | `enabled`、`roundsBehindThreshold`、`extraPaintRatio`、`extraDrawingSeconds` |
| `Assets/Scripts/Config/RoundRulesData.cs` | `PaintBlast.Config` | `VariantDef` | `id`、`key`、`nameZh`、`weight`、`gravityScale`、`recoilScale`、`damageScale`、`weaponScale`、`canvasMode`、`giftExchange`、`blindFlashSeconds`、`oneStrokeLimit` |
| `Assets/Scripts/Config/RoundRulesData.cs` | `PaintBlast.Config` | `AwardDef` | `id`、`key`、`nameZh`、`metric`、`compare` |
| `Assets/Scripts/Config/NetworkConfigData.cs` | `PaintBlast.Config` | `NetworkConfig` | `ConnectionDef connection`、`BandwidthDef bandwidth`、`ValidationDef validation`、`StreamerModeDef streamerMode`、`TimingDef timing`、`AntiCheatDef antiCheat` |
| `Assets/Scripts/Config/NetworkConfigData.cs` | `PaintBlast.Config` | `ConnectionDef` | `maxPlayers`、`connectionTimeoutSeconds`、`steamAppId`、`useSteamTransport`、`allowOfflinePractice`、`offlinePracticeBotCount`、`autoStartHostOnSolo` |
| `Assets/Scripts/Config/NetworkConfigData.cs` | `PaintBlast.Config` | `BandwidthDef` | `weaponPixelBytes`、`maxWeaponUploadBytesPerSecond`、`floorTileBytes`、`maxFloorEraseTilesPerSecond`、`syncVarsUpdateRateHz`、`interpolationDelayMs`、`maxExtrapolationMs` |
| `Assets/Scripts/Config/NetworkConfigData.cs` | `PaintBlast.Config` | `ValidationDef` | `requirePixelArrayLength`、`maxPixelValue`、`minValidPixels`、`recalcStatsOnServer`、`serverAuthoritativeDamage`、`serverAuthoritativeKnockback`、`rejectOversizedRpc`、`maxRpcPayloadBytes`、`maxPixelsPerSecondServerCheck`、`maxFireRatePerSecond`、`minFireIntervalSeconds` |
| `Assets/Scripts/Config/NetworkConfigData.cs` | `PaintBlast.Config` | `StreamerModeDef` | `enabled`、`hideRemoteWeapons`、`hideRemoteNames`、`censorColorHex`、`censorBlockSize`（内含 `x`/`y`/`z` 三个 float）、`localOnlyNoNetworkTraffic` |
| `Assets/Scripts/Config/NetworkConfigData.cs` | `PaintBlast.Config` | `TimingDef` | `serverTickHz`、`clientInterpolationHz`、`weaponReconstructionTimeoutMs`、`matchStateTimeoutSeconds`、`disconnectGraceSeconds`、`phaseTransitionBufferSeconds` |
| `Assets/Scripts/Config/NetworkConfigData.cs` | `PaintBlast.Config` | `AntiCheatDef` | `maxDamagePerSecond`、`maxRecoilImpulsePerSecond`、`maxKnockbackSpeed`、`clampPositionOutOfArena`、`arenaHalfExtents`（内含 `x`/`y`/`z` 三个 float） |

### 1.5 `PaintsConfigData.cs` 需新增的字段

在既有 `PaintsConfig` / `GlobalFormulas` / `PaintDef` 类上**追加**：

`GlobalFormulas` 新增：`damagePixelExponent`、`maxDamagePerShot`、`maxRecoilForce`、`minMoveSpeedMultiplier`、`baseFireRatePerSecond`、`fireRatePerPixelPenalty`、`minFireRatePerSecond`、`baseDurability`、`durabilityPerPixel`、`fragileBreakShots`、`maxDurability`、`baseSpreadDegrees`、`spreadPerPixel`、`lengthSpreadReduction`、`minSpreadDegrees`、`maxSpreadDegrees`、`minRangeMeters`、`rangePerPixel`、`rangePerColumn`、`maxRangeMeters`、`minMuzzleSpeed`、`muzzleSpeedPerPixel`、`maxMuzzleSpeed`、`breakChunkLifetimeSeconds`。

`PaintDef` 新增：`bounceCount`、`pierceCount`、`dotDamagePerSecond`、`dotDurationSeconds`、`dotMaxTotalDamage`、`slowMultiplier`、`slowDurationSeconds`、`surfaceLifetimeSeconds`、`surfaceSpeedMultiplier`、`surfaceFriction`、`selfDamageRatio`、`falloffMinMultiplier`、`coverAbsorbRatio`。

> **落地口径（`PaintsConfig.json` v0.3.0）**：`paints[]` 每条统一 **24 个字段**（`id`/`key`/`nameZh`/`hexColor` + 20 个数值/枚举字段），**6 条颜料字段集完全一致**——`JsonUtility` 反序列化要求同类元素字段齐平，缺字段会静默取默认值。`surfaceFriction` 与 `surfaceSpeedMultiplier` 统一以 **1.0** 表示"无修正"（仅钴蓝冰面 `0.6` / `1.35`）。
> `surfaceLifetimeSeconds` = 地面效果存活（蓝冰面 8s、黄蹦床 6s、绿腐蚀区 6s、其余 0）；`coverAbsorbRatio` = 炭黑掩体吸收伤害比例（仅炭黑 `0.6`）；`selfDamageRatio` = 朱红爆炸自身承受比例（`0.5`）；`falloffMinMultiplier` = 朱红范围伤害边缘衰减下限（`0.3`）；`dotMaxTotalDamage` = 翠绿持续伤害封顶（`30`）。

> `baseDamagePerPixel` 由 `0.25` 调整为 `1.0`，配合新增的 `damagePixelExponent = 0.62` 使用幂律公式（原线性公式会让 1024 像素满画布一击秒杀）。**这是有意的数值重设计，不是笔误。**

### 1.6 武器属性公式（唯一权威定义，禁止在 C# 中另写一份）

设 `N` = 有效像素总数，`L` = 枪管长度（像素列数），`MinNeckWidth` = 握把到枪口间最小连续列高，`P` = 主导颜料，`G` = `globalFormulas`。

```
DamagePerShot     = Clamp(G.baseDamagePerPixel * Pow(N, G.damagePixelExponent) * P.damageMultiplier, 0, G.maxDamagePerShot)
FireRatePerSecond = Clamp(G.baseFireRatePerSecond * P.fireRateMultiplier - G.fireRatePerPixelPenalty * N, G.minFireRatePerSecond, 999)
RecoilForce       = Clamp(G.recoilPerPixel * N * P.recoilMultiplier, 0, G.maxRecoilForce)
MoveSpeedMul      = Clamp(1 - G.moveSpeedPenaltyPerPixel * N, G.minMoveSpeedMultiplier, 1)
SpreadDegrees     = Clamp(G.baseSpreadDegrees + G.spreadPerPixel * N - G.lengthSpreadReduction * L, G.minSpreadDegrees, G.maxSpreadDegrees)
RangeMeters       = Clamp(G.minRangeMeters + G.rangePerPixel * N + G.rangePerColumn * L, G.minRangeMeters, G.maxRangeMeters)
MuzzleSpeed       = Clamp(P.projectileSpeed + G.muzzleSpeedPerPixel * N, G.minMuzzleSpeed, G.maxMuzzleSpeed)
Durability        = IsFragile ? G.fragileBreakShots : Clamp(G.baseDurability + G.durabilityPerPixel * N, 1, G.maxDurability)
IsFragile         = (MinNeckWidth <= G.fragileNeckThreshold && L > G.fragileLengthThreshold)
```

`Pow` 用 `Mathf.Pow`。`Clamp` 用 `Mathf.Clamp`。**所有指数/幂次运算必须两端一致**，禁止用 `^` 运算符（整数异或）。

后坐力换算（`CombatConfig.knockback`）：

```
SelfLaunchSpeed = Clamp(RecoilForce * Knockback.selfRecoilToSpeed, 0, Knockback.maxLaunchSpeed)
```

### 1.7 平衡验算基线（Trae 自测对照表）

单位：伤害=点/发，射速=发/秒，DPS=点/秒，TTK=秒（满血 100 打死），后坐力=力，冲量=米/秒。

| 形态 | N | L | 颜料 | 脆弱 | 伤害 | 射速 | DPS | TTK | 后坐力 | 冲量 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| 小手枪 | 20 | 4 | 朱红 | 否 | 8.6 | 3.63 | 31.4 | 3.19 | 6.5 | 7.8 |
| 中型霰弹 | 60 | 12 | 明黄 | 否 | 12.0 | 5.39 | 64.8 | 1.54 | 10.8 | 13.0 |
| 中型腐蚀 | 60 | 12 | 翠绿 | 否 | 8.9 | 6.14 | 54.4 | 1.84 | 9.7 | 11.7 |
| 大型爆裂 | 120 | 20 | 朱红 | 否 | 26.3 | 3.03 | 79.6 | 1.26 | 26.0 | 18.0 |
| 细长重击 | 40 | 22 | 炭黑 | **是** | 14.8 | 3.01 | 44.5 | 2.25 | 10.1 | 12.1 |
| 细长弹跳 | 40 | 22 | 明黄 | **是** | 9.4 | 5.51 | 51.5 | 1.94 | 7.2 | 8.6 |
| 巨型重击 | 250 | 24 | 炭黑 | 否 | 46.0 | 1.75 | 80.5 | 1.24 | 26.0 | 18.0 |
| 巨型橡皮 | 250 | 24 | 纯白 | 否 | 15.3 | 3.50 | 53.7 | 1.86 | 26.0 | 18.0 |

设计意图：小枪 TTK≈3s（新手可用），中型≈1.5s，重型≈1.25s（爆发最高但射速慢），脆弱长枪虽然耐久只有 6 发，但伤害效率不至于失衡。**`maxDamagePerShot = 55` 是满画布（1024 px）的伤害天花板**，防止极端画作一击 110+ 点。

---

## 2. 原子步划分（严格按序执行，每步编译零报错再进下一步）

| 步骤 | 产出文件 | 依赖 |
| :--- | :--- | :--- |
| **Step 4.1** | `Assets/Scripts/Config/CombatConfigData.cs`、`Assets/Scripts/Config/RoundRulesData.cs`、`Assets/Scripts/Config/NetworkConfigData.cs` | Sprint 1 的 `PaintsConfigData.cs` |
| **Step 4.2** | `Assets/Scripts/Network/NetworkWeaponSync.cs` | Step 4.1、`WeaponStatsCalculator`、`VoxelWeaponMesher` |
| **Step 4.3** | `Assets/Scripts/Network/NetworkFloorSync.cs` | `DestructibleFloorGrid` |
| **Step 4.4** | `Assets/Scripts/Network/NetworkCombatSync.cs` | Step 4.1、`PaintProjectile`、`FirstPersonPlayerController` |
| **Step 4.5** | `Assets/Scripts/Network/MatchStateMachine.cs` | Step 4.2/4.3/4.4、`RoundRulesConfig` |
| **Step 4.6** | `Assets/Scripts/Network/SteamLobbyBootstrap.cs` | Step 4.5 |
| **Step 4.7** | `Assets/Scripts/Editor/NetworkSceneBuilder.cs` | 全部 |

---

## 3. Step 4.1 — 配置数据类

### 3.1 脚本路径与类名

- 路径：`Assets/Scripts/Config/CombatConfigData.cs`、`Assets/Scripts/Config/RoundRulesData.cs`、`Assets/Scripts/Config/NetworkConfigData.cs`
- 命名空间：`PaintBlast.Config`
- 全部为**纯 C# 类**，不继承 `MonoBehaviour`，不继承 `ScriptableObject`。

### 3.2 静态加载入口（三个文件采用同一模式）

每个根类提供：

```csharp
public static CombatConfig LoadFromStreamingAssets()
public static CombatConfig Instance { get; }   // 懒加载单例，首次访问时加载
public static void Reload()                     // 热重载用（开发期）
```

`Instance` 实现要点：
- 用 `private static CombatConfig _instance;` + `private static bool _loaded;` 双字段，**不要用 `??=` 的线程不安全写法**。
- 加载失败时 `Debug.LogError($"[CombatConfig] 加载失败，使用兜底默认值: {path}")` 并返回一份**由 C# 常量填充**的兜底实例（常量值必须等于本规格书 1.1 的 JSON 初值）。

### 3.3 辅助方法（按 ID 查找，禁止线性遍历在帧循环中调用）

```csharp
public PhaseDef GetPhase(int id)
public VariantDef GetVariant(int id)
public PaintDef GetPaintById(byte id)   // 仅在 PaintsConfig 中
```

`GetVariant` 在 `MatchStateMachine` 每回合调用一次，**允许**线性遍历 6 个元素；`GetPaintById` 每次开火调用一次，也允许（6 个元素）。但**禁止**在 `Update`/`FixedUpdate` 中调用。

### 3.4 验收

- 三个 JSON 文件能被正确反序列化。
- 手动在 Unity Console 打印 `CombatConfig.Instance.player.maxHealth` == `100`、`RoundRulesConfig.Instance.variants.Length` == `6`、`NetworkConfig.Instance.validation.requirePixelArrayLength` == `1024`。

---

## 4. Step 4.2 — 画作同步与主播保护（核心）

### 4.1 脚本路径与类名

- 路径：`Assets/Scripts/Network/NetworkWeaponSync.cs`
- 命名空间：`PaintBlast.Network`
- 类：`public class NetworkWeaponSync : NetworkBehaviour`
- using（**必须**全部存在，禁止遗漏）：
  ```csharp
  using FishNet;
  using FishNet.Object;
  using FishNet.Object.Synchronizing;
  using FishNet.Connection;
  using UnityEngine;
  ```

### 4.2 序列化字段（Inspector 引用）

| 字段名 | 类型 | 说明 |
| :--- | :--- | :--- |
| `_weaponRoot` | `Transform` | 武器挂点（本地渲染载体） |
| `_meshFilter` | `MeshFilter` | 承载挤出网格 |
| `_meshRenderer` | `MeshRenderer` | 承载顶点色材质 |
| `_meshCollider` | `MeshCollider` | 碰撞体（凸包） |
| `_censorRenderer` | `MeshRenderer` | 主播模式下的纯色方块渲染器（可与 `_meshRenderer` 同物体，禁用即可） |
| `_materialTemplate` | `Material` | 顶点色 URP 材质模板（用 `new Material(template)` 克隆一次，**禁止**运行时 `renderer.material`） |

### 4.3 静态主播保护开关

```csharp
public static bool StreamerCensorMode { get; set; }
public static event Action OnStreamerCensorModeChanged;
public static void SetStreamerCensorMode(bool enabled)   // 切开关并广播事件
```

**硬性要求（零网络开销）**：
- 该开关是**纯本地静态变量**，**严禁**通过任何 RPC/SyncVar 同步。
- 切换时**只**遍历本机已知的远端玩家列表（`NetworkManager.Singleton.ServerManager.Objects` 或 FishNet v4 对应集合），替换其渲染网格。
- 远端玩家的**真实属性数值仍在本地计算**（保证数值一致），只是**渲染网格**替换为 `NetworkConfig.streamerMode.censorBlockSize` 指定的纯色长方体（`censorColorHex` 着色）。
- 切换开关**不得**产生任何网络包（QA 验收点）。

### 4.4 同步变量与 RPC（Fish-Net v4 泛型写法）

```csharp
public readonly SyncVar<int> PixelCount = new SyncVar<int>(0);        // N
public readonly SyncVar<byte> DominantPaintId = new SyncVar<byte>(0); // 主颜料
public readonly SyncVar<bool> HasWeapon = new SyncVar<bool>(false);
```

**画作本体只走 RPC，绝不走 SyncVar**（`SyncVar` 不支持 `byte[]`）。

```csharp
/// 客户端上报画作（1KB）
[ServerRpc]
public void ServerSubmitWeaponPixels(byte[] pixels, ServerRpcParams rpcParams = default)

/// 权威广播画作（Host 校验后）
[ObserversRpc(BufferLast = true)]
public void ObserversApplyWeaponPixels(byte[] pixels)
```

> **Fish-Net v4 注意**：`byte[]` 作为 RPC 参数需要该类型可序列化。若 v4 的 RPC 序列化器不接受裸 `byte[]`，改用 `RpcDelivery` + `FixedString` 或在 `ServerRpc` 中改传 `byte[]` 的替代方案——**Step 4.2 实施时若编译报错，先用 Context7 MCP 查询 Fish-Net v4 文档确认 `byte[]` RPC 支持情况，再决定**，不要臆造 API。

### 4.5 核心算法步骤

**A. 客户端提交（`ServerSubmitWeaponPixels` 在服务端执行）**
1. 校验 `pixels != null && pixels.Length == NetworkConfig.validation.requirePixelArrayLength`（1024）。不通过 → 丢弃并 `Debug.LogWarning`，**不广播**。
2. 逐字节校验 `pixels[i] <= NetworkConfig.validation.maxPixelValue`（6）。任一越界 → **整份作废**并回退到小木棍像素数组（复用 `PaintCanvasData` 的兜底图案；若无现成方法，在本类内用 `PaintCanvasData.FallbackStickPixels` 静态只读数组实现，长度必须为 1024）。
3. 统计非零像素数 `< NetworkConfig.validation.minValidPixels`（5）→ 回退小木棍。
4. 服务端**重算属性**（`NetworkConfig.validation.recalcStatsOnServer == true`）：调用 `WeaponStatsCalculator.Calculate(pixels, PaintsConfig.Instance)`，结果写入 `PixelCount` / `DominantPaintId`，并 `SetHasWeapon(true)`。
5. 调用 `ObserversApplyWeaponPixels(pixels)` 广播。

**B. 各端应用（`ObserversApplyWeaponPixels`）**
1. **无论是否开启主播模式，都先用真实 pixels 调用 `WeaponStatsCalculator.Calculate`**，确保全端数值一致。
2. 写入本地 `_localStats`（`WeaponStats` 结构体缓存），用于本地开火逻辑。
3. 若 `StreamerCensorMode == true && !IsOwner` → 用纯色方块替换渲染网格；否则 → 调用 `VoxelWeaponMesher.BuildMesh(pixels, PaintsConfig.Instance, voxelSize, depth)` 生成网格并赋给 `_meshFilter` / `_meshCollider`。
4. 网格重建是**重量级操作**，必须在主线程一次性完成，**禁止**放在 `Update` 中。

**C. 判定归属**
- `IsOwner == true` → 该画作是本地玩家的，自渲染真实网格，不受主播模式影响。
- `IsOwner == false` → 远端玩家的画作。

### 4.6 验收

- 单机模式下开火/属性正确。
- 双开（ParrelSync）时，A 画的枪在 B 端**像素级一致**地重建出来，伤害/射速/后坐力数值完全相同。
- 打开主播模式后，B 端看到的是灰色方块，但**开火伤害不变**。

---

## 5. Step 4.3 — 地板擦除同步

### 5.1 脚本路径与类名

- 路径：`Assets/Scripts/Network/NetworkFloorSync.cs`
- 命名空间：`PaintBlast.Network`
- 类：`public class NetworkFloorSync : NetworkBehaviour`

### 5.2 字段与依赖

| 字段名 | 类型 | 说明 |
| :--- | :--- | :--- |
| `_floorGrid` | `DestructibleFloorGrid` | 场景中的地板网格（Sprint 2 产出） |

### 5.3 RPC 契约（**只允许传 tileId，绝不同步 Mesh**）

```csharp
[ServerRpc]
public void ServerEraseTile(ushort tileId, ServerRpcParams rpcParams = default)

[ObserversRpc]
public void ObserversEraseTile(ushort tileId)

[ServerRpc]
public void ServerResetFloor(ServerRpcParams rpcParams = default)

[ObserversRpc]
public void ObserversResetFloor()
```

### 5.4 核心算法步骤

1. `ServerEraseTile`：
   - 校验 `tileId` 是否在 `DestructibleFloorGrid` 合法范围内（越界 → 丢弃 + `LogWarning`）。
   - 速率限制：`NetworkConfig.bandwidth.maxFloorEraseTilesPerSecond`（32/秒）。用服务器端 `_eraseTimestamps` 环形缓冲（固定长度 32 的 `float[]`，**禁止** `List`/`Queue` 分配）统计，超限则丢弃。
   - 通过 → 调用 `ObserversEraseTile(tileId)`。
2. `ObserversEraseTile` → 调用 `_floorGrid.EraseTileById(tileId)`。
3. `ServerResetFloor` → `ObserversResetFloor` → `_floorGrid.ResetAllTiles()`。
4. **严禁**任何形式的 CSG 布尔运算或实时 Mesh 切割。

### 5.5 带宽

单次擦除 = `ushort` = **2 字节**（`NetworkConfig.bandwidth.floorTileBytes`）。全场 256 块地板（16×16）全部擦除 = 512 字节/回合。

---

## 6. Step 4.4 — 战斗与伤害同步（Host 权威）

### 6.1 脚本路径与类名

- 路径：`Assets/Scripts/Network/NetworkCombatSync.cs`
- 命名空间：`PaintBlast.Network`
- 类：`public class NetworkCombatSync : NetworkBehaviour`

### 6.2 同步变量

```csharp
public readonly SyncVar<int> Health = new SyncVar<int>(100);
public readonly SyncVar<bool> IsAlive = new SyncVar<bool>(true);
public readonly SyncVar<int> RoundWins = new SyncVar<int>(0);
public readonly SyncVar<int> Kills = new SyncVar<int>(0);
```

- `Health` 初值来自 `CombatConfig.Instance.player.maxHealth`（构造时赋值）。
- `OnChange` 订阅：`Health.OnChange += OnHealthChanged;` → 驱动血条 UI 与 `PaintSplatterReceiver` 的受击表现。
- `IsAlive.OnChange += OnAliveChanged;` → 驱动死亡→幽灵画笔切换。

### 6.3 RPC 契约

```csharp
/// 客户端请求开火（含命中信息由 Host 裁决）
[ServerRpc]
public void ServerRequestFire(Vector3 origin, Vector3 direction, byte paintId, ServerRpcParams rpcParams = default)

/// 权威伤害结算结果广播
[ObserversRpc]
public void ObserversApplyDamage(int targetClientId, float damage, byte paintId, Vector3 hitPoint, Vector3 hitNormal)

/// 权威击退广播
[ObserversRpc]
public void ObserversApplyKnockback(int targetClientId, Vector3 impulse, Vector3 sourcePoint)

/// 回合胜负结算
[ObserversRpc]
public void ObserversRoundResult(int roundIndex, int winnerClientId, int[] scoreboardClientIds)
```

### 6.4 核心算法步骤 — `ServerRequestFire`（Host 权威裁决）

1. **速率校验**：距离上次该玩家开火的时间 `< NetworkConfig.validation.minFireIntervalSeconds`（0.05s）→ 丢弃。用服务器端 `float[] _lastFireTime` 按 clientId 索引（固定长度 8，零 GC）。
2. **弹速校验**：客户端上报的 `direction` 必须归一化且长度在 `[0.9, 1.1]`；否则服务器用 `direction.normalized` 覆盖。
3. **服务器裁决伤害**：
   - 从 `NetworkWeaponSync` 读取该玩家的权威 `WeaponStats`（**服务器端已重算过**，见 Step 4.2 第 5 步）。
   - 命中检测在**服务器**执行（`Physics.Raycast` + 颜料特有逻辑：朱红 `OverlapSphere` 爆炸、翠绿 DOT、明黄弹跳、炭黑额外击退）。
   - `damage = stats.DamagePerShot * CombatConfig.player.damageTakenMultiplier`；距离衰减：`falloffStartMeters`→`falloffEndMeters` 之间线性插值到 `falloffMinMultiplier`。
4. **反作弊钳制**：
   - 单次伤害 `> AntiCheatDef.maxDamagePerSecond * minFireIntervalSeconds` → 按比例钳制。
   - 服务器端记录 `float[] _damageWindow`（长度 8 的环形缓冲），统计滑动窗口内 1 秒累计伤害，`> AntiCheatDef.maxDamagePerSecond`（220）→ 拒绝本次伤害并 `LogWarning`。
   - 击退冲量 `> AntiCheatDef.maxKnockbackSpeed`（25 m/s）→ 钳制到 25。
5. **后坐力反推（本人）**：`SelfLaunchSpeed = Clamp(stats.RecoilForce * Knockback.selfRecoilToSpeed, 0, Knockback.maxLaunchSpeed)`，施加到开火者自身的 `FirstPersonPlayerController`（**服务器计算数值，广播冲量**，由各端本地施加到 `_externalVelocity`）。
6. **应用结果**：
   - 服务器直接改 `Health.Value`（权威）。
   - `ObserversApplyDamage` / `ObserversApplyKnockback` 广播给所有观察者播放表现（受击溅色、击退位移、命中特效）。
   - `Health.Value <= 0` → `IsAlive.Value = false`，并通知 `MatchStateMachine`。

### 6.5 表现层与权威层分离铁律

- 客户端**可以**立即播放开火特效与后坐力反馈（本地预测，延迟感低）。
- 但**伤害数值、血量、死亡判定一律以服务器 SyncVar 为准**，客户端本地预测的血量只用于 UI 平滑，收到服务器值后覆盖。
- 命中判定**只在服务器执行**，客户端上报的命中信息一律不被信任（仅用于特效播放）。

### 6.6 验收

- 双开时 A 打 B，B 的血条由**服务器**同步变化，两端显示一致。
- 客户端改内存里的 `Health` 无法影响真实血量。
- 朱红爆炸、翠绿 DOT、明黄弹跳、炭黑击退在两端表现一致。

---

## 7. Step 4.5 — BO9 回合状态机

### 7.1 脚本路径与类名

- 路径：`Assets/Scripts/Network/MatchStateMachine.cs`
- 命名空间：`PaintBlast.Network`
- 类：`public class MatchStateMachine : NetworkBehaviour`

### 7.2 枚举与同步变量

```csharp
public enum MatchPhase { Lobby = 0, RuleSelect = 1, Drawing = 2, Showcase = 3, Combat = 4, RoundEnd = 5, GalleryEnd = 6 }

public readonly SyncVar<int> CurrentPhase = new SyncVar<int>(0);       // 对应 MatchPhase
public readonly SyncVar<float> PhaseTimer = new SyncVar<float>(0f);
public readonly SyncVar<int> CurrentRound = new SyncVar<int>(0);
public readonly SyncVar<int> ActiveVariantId = new SyncVar<int>(0);
public readonly SyncVar<int> RoundWinnerClientId = new SyncVar<int>(-1);
```

### 7.3 阶段时长（**全部来自 `RoundRulesConfig.json`，禁止硬编码**）

| 阶段 | `MatchPhase` | `PhaseDef.key` | 时长 |
| :--- | :--- | :--- | :--- |
| 规则抽取 | `RuleSelect` | `RuleSelect` | 5s |
| 灵魂画手 | `Drawing` | `Drawing` | 20s |
| 亮剑登场 | `Showcase` | `Showcase` | 3s |
| 颜料大乱斗 | `Combat` | `Combat` | 40s |
| 击杀特写与结算 | `RoundEnd` | `RoundEnd` | 5s |
| 美术馆颁奖 | `GalleryEnd` | `GalleryEnd` | 20s |

### 7.4 核心算法步骤（Host 驱动，客户端只读）

1. **只有 Host 驱动状态流转**：`if (!IsServer) return;` 在 `Update` 开头。
2. `PhaseTimer` 由 Host 每帧递减，**用无缩放时间** `Time.unscaledDeltaTime`（避免 `timeScale` 影响）。
3. 阶段流转条件：
   - `RuleSelect` → `Drawing`：计时归零。同时抽取本回合变体：按 `VariantDef.weight` 加权随机（`UnityEngine.Random` 只在 Host 调用一次，结果通过 `ActiveVariantId` 同步，**客户端绝不自行抽取**）。
   - `Drawing` → `Showcase`：`PhaseDef.allowEarlyExit == true` 时，若**所有在线玩家都已提交画作**可提前进入；否则等计时归零。**归零时强制收取未提交的画作**（发小木棍），**绝不因某玩家掉线而卡死**。
   - `Showcase` → `Combat`：计时归零。复活所有玩家，`Health = maxHealth`，`IsAlive = true`。
   - `Combat` → `RoundEnd`：`allowEarlyExit == true` 时，若存活玩家数 ≤ 1 提前结束；否则等计时归零。
   - `RoundEnd` → 下一回合 `RuleSelect`；`CurrentRound++`。
4. **BO9 胜负**：`RoundWinnerClientId` 写入本回合胜者，其 `RoundWins` 累加；`RoundRulesConfig.match.winsToTakeMatch`（5）或 `maxRounds`（9）达成 → 进入 `GalleryEnd`。
5. **落后补偿**（`CatchUpDef`）：`enabled == true` 且某玩家胜场落后当前领先者 `roundsBehindThreshold`（2）场 → 该玩家本回合获得 `extraPaintRatio`（0.5）额外颜料额度 + `extraDrawingSeconds`（5s）额外作画时间。补偿通过 `SyncVar` 下发额度数值，**不硬编码**。
6. **掉线防护**：
   - 玩家断线时从待提交名单中**移除**（不等他提交）。
   - 若断线发生在 `Combat` 阶段且该玩家是唯一存活者 → 直接判定其对手获胜。
   - `MatchStateMachine` 自身在 `NetworkConfig.timing.matchStateTimeoutSeconds`（120s）内若无任何阶段推进 → `LogError` 并强制推进到下一阶段（防状态机死锁）。
7. **变体生效**：客户端监听 `ActiveVariantId.OnChange` → 应用 `VariantDef`：
   - `gravityScale` → `Physics.gravity = Vector3.down * 9.81f * gravityScale`。
   - `recoilScale` → 后坐力冲量乘以 `recoilScale`。
   - `damageScale` → 伤害乘以 `damageScale`。
   - `weaponScale` → 武器 `localScale = Vector3.one * weaponScale`。
   - `canvasMode == "Blind"` → 画板覆盖黑幕，落笔瞬间闪 `blindFlashSeconds`（0.3s）微光。
   - `canvasMode == "OneStroke"` → 画板在 `GetMouseButtonUp(0)` 后立即锁定，禁止二次落笔。
   - `giftExchange == true` → 画作在 `Drawing` 结束时由 Host **循环右移一位**分配给下一位玩家（`(i + 1) % count`），并广播。

### 7.5 验收

- 双开进入房间后自动走完 `RuleSelect → Drawing → Showcase → Combat → RoundEnd` 循环，两端阶段号与倒计时一致。
- 一方在 `Drawing` 阶段直接断线，**状态机不卡死**，另一方照常进入 `Combat`。
- 打到第 5 胜进入 `GalleryEnd`。

---

## 8. Step 4.6 — Steam 大厅与离线兜底

### 8.1 脚本路径与类名

- 路径：`Assets/Scripts/Network/SteamLobbyBootstrap.cs`
- 命名空间：`PaintBlast.Network`
- 类：`public class SteamLobbyBootstrap : MonoBehaviour`

### 8.2 公开方法（供 UI 按钮调用）

```csharp
public void StartHost()
public void JoinByAddress(string addressOrSteamId)
public void StartOfflinePractice()
public void Disconnect()
public string StatusText { get; }
public event Action<string> OnStatusChanged;
```

### 8.3 核心算法步骤

1. `StartHost()`：
   - 读取 `NetworkConfig.connection.steamAppId`（480 = 免费 Spacewar 测试 AppID）。
   - 初始化 `FizzySteamworks`（`SteamClient.Init(appId)`）。
   - 创建 Steam Lobby（`SteamMatchmaking.CreateLobby`），写入 Lobby Data：`lobby_name`（`PaintBlast` + 时间戳）、`max_players`（`connection.maxPlayers` = 8）、`mode`（`public`）、`map`（`art_room`）、`host_name`。
   - 监听 Lobby 成员变化：满员或非房主离开时更新 UI。
   - 启动 FishNet `NetworkManager`（`ServerManager.StartHost()` / `ClientManager.StartHost()`，v4 语法以 Context7 文档为准）。
   - **传输层不硬编码**：优先使用 `Tugboat`（本机双开测试）或 `FizzySteamworks` 的 P2P Transport，通过 `NetworkConfig.connection.useSteamTransport` 切换。**每个传输层单独一个 `#if` 或工厂方法，便于无 Steam 环境下降级。**
2. `JoinByAddress(string)`：
   - 输入可以是 SteamID（纯数字）或 `IP:Port`。
   - 数字 → `SteamMatchmaking.JoinLobby(steamId)`；否则 → 直接 `ClientManager.StartClient(address)`。
   - 连接超时 `NetworkConfig.connection.connectionTimeoutSeconds`（10s）→ 超时 `LogError` 并回到大厅 UI。
3. `StartOfflinePractice()`：
   - 本地起 Host + `offlinePracticeBotCount`（2）个假人（无 AI，只作陪衬与靶子）。
   - `NetworkConfig.connection.allowOfflinePractice == false` 时该方法直接 `LogWarning` 拒绝。
   - `autoStartHostOnSolo == true` 且检测到无 Steam 客户端时，**自动**走离线兜底。
4. `Disconnect()`：安全断开并回到大厅 UI，`OnStatusChanged` 广播状态文本。

### 8.4 验收

- 未安装 Steam / Steam 未登录时，点「开始游戏」**自动降级到离线靶场**，不报错崩溃。
- 双开 Unity（ParrelSync）时，一方开房另一方用 `127.0.0.1:7777` 能连上。

---

## 9. Step 4.7 — 一键建场景（Editor 脚本）

### 9.1 脚本路径与类名

- 路径：`Assets/Scripts/Editor/NetworkSceneBuilder.cs`
- 命名空间：`PaintBlast.EditorTools`
- 类：`public static class NetworkSceneBuilder`
- 菜单项：`[MenuItem("PaintBlast/Build Sprint 4 Network Scene")]`

> **注意**：`Assets/Scripts/Editor/` 下的脚本在运行时不会被编入玩家包，**不需要** asmdef 处理。

### 9.2 核心算法步骤

1. 检查场景中是否已存在 `NetworkManager`（FishNet）与 `MatchStateMachine`，存在则跳过对应步骤（**幂等**）。
2. 创建/获取：
   - `NetworkManager` GameObject（挂 FishNet `NetworkManager` 组件 + `Tugboat` 传输组件）。
   - `MatchStateMachine` GameObject（挂 `MatchStateMachine`）。
   - `NetworkFloorSync` GameObject（挂 `NetworkFloorSync` + `DestructibleFloorGrid`）。
   - 每个玩家预制体挂 `NetworkWeaponSync` + `NetworkCombatSync`（**Sprint 1 建的玩家预制体上追加组件**，用 `PrefabUtility` 流程，**不手改 .prefab YAML**）。
3. 用 `Undo.RegisterCreatedObjectUndo` 包裹所有创建操作，支持 Ctrl+Z。
4. 用 `EditorSceneManager.MarkSceneDirty` 标记场景已修改，**由用户在 Unity 中手动保存 .unity**（脚本本身不写 .unity 文件）。
5. Console 输出连线清单：哪些引用需要手动拖（若有），列出字段名。

### 9.3 验收

- 菜单点击一次，场景中出现所有网络对象，无 NullReferenceException。
- 直接 Play，按 `Tab` 切画板，画枪、挤出、开火、队友同步全部正常。

---

## 10. 通用硬性约束（每个 Step 都适用）

1. **Fish-Net v4 泛型语法**：
   - ✅ `public readonly SyncVar<int> Health = new SyncVar<int>(100);`
   - ❌ `[SyncVar] public int Health;`（v3 写法，**严禁**）
   - ✅ `Health.OnChange += OnHealthChanged;`
   - ✅ `[ServerRpc]` / `[ObserversRpc]`；服务器判断 `IsServerInitialized`，本地权限判断 `IsOwner`。
2. **确定性**：重建逻辑中**严禁**调用 `UnityEngine.Random`。所有随机（变体抽取、像素抖动）必须由 Host 计算后通过 SyncVar/RPC 下发。
3. **零 GC**：`Update`/`FixedUpdate` 中严禁 `new List/Dictionary/array`、严禁 `GetComponent`、严禁 `GameObject.Find`、严禁 `Camera.main`（提前在 `Awake` 缓存）。
4. **命名**：命名空间 `PaintBlast.<Module>`；类/公共方法 `PascalCase`；私有字段 `_camelCase`。
5. **序列化引用**：所有跨组件引用 `[SerializeField]` + 使用前判空 + `Debug.LogWarning`。
6. **不改资产**：禁止直接编辑 `.unity` / `.prefab` / `.meta`。
7. **不越界**：每个 Step 只创建本 Step 列出的文件，**禁止**顺手重构其他正常代码，**禁止**改动上游已交付的公共签名。

---

## 11. 端到端验收清单

**单机（离线靶场）**
1. `PaintBlast → Build Sprint 4 Network Scene` 后 Play，画一把细长狙击枪 → 连开 6 枪后**枪管从最细处震断**（`fragileBreakShots = 6`）。
2. 画一把巨型朱红方块炮 → 开火把自己**推飞**（冲量上限 18 m/s）。

**双开（ParrelSync）**
3. A 画的枪，B 端**像素级一致**地重建，伤害/射速/后坐力数值完全相同。
4. A 打 B，B 的血条由服务器同步，两端数值一致。
5. B 端开启主播模式 → B 看到 A 的枪是灰色方块，但**打 B 的伤害不变**，且**无任何额外网络包**。
6. A 在 `Drawing` 阶段断线 → B 的状态机**不卡死**，自动进入 `Combat`。
7. 橡皮擦擦掉一块地板 → 两端该块**同时消失**（仅传 2 字节 tileId）。

**性能**
8. 8 人满房，`Combat` 阶段网络流量稳定，**无 GC 尖峰**（Profiler 检查 `GC.Alloc` 在 `Update` 中为 0）。
