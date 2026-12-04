# Sprint 2/5 规格书：6 颜料机制 + 6 整活回合（主策划 → 架构与数值 Agent 交接单）

> **交件人**：主策划（Design Lead）
> **接收人**：@架构与数值（Tech & Balance Architect）
> **上游口径**：`docs/GDD.md` v2.0（唯一设计口径来源，本单为其技术翻译，**不新增玩法、不改铁律**）
> **参考**：`docs/Architecture.md`、`.trae/rules/project_rules.md`、`docs/specs/01_PaintGunMVP.md`、`docs/skills/skill_03_physics_comedy.md`、`docs/skills/skill_05_fishnet_v4.md`、`docs/skills/skill_06_qa_auditor.md`
> **本单职责边界**：**只产出** JSON 配置结构与数值定稿、脚本路径与类名、核心算法、网络同步字段、边界清单、验收步骤。**不产出** `.unity` / `.prefab`，代码落地交 Builder。

---

## 0. 交付物清单（本单需产出的文件）

| # | 文件 | 类型 | 说明 |
|:--|:--|:--|:--|
| 1 | `Assets/StreamingAssets/Configs/PaintsConfig.json` | 修改 | 保留现有全部字段名，**新增** §2.2 所列字段 |
| 2 | `Assets/StreamingAssets/Configs/RoundVariantsConfig.json` | 新增 | 6 种整活回合变体配置（结构见 §4） |
| 3 | `Assets/StreamingAssets/Configs/MatchTuning.json` | 新增 | 全局节奏与手感常量（生命值、射速基线、上限、池容量等） |
| 4 | `docs/specs/02a_PaintEffects.md` | 新增（规格） | 6 种颜料的命中分发与地面效果细节规格 |
| 5 | `docs/specs/02b_RoundVariants.md` | 新增（规格） | 6 种回合变体的运行时行为规格 |

> **架构铁律提醒**：`.trae/rules/project_rules.md` §2.4 —— 颜料属性、武器系数、回合规则**全部**进 JSON，禁止硬编码在 C#。本单所有数值一律落在上述 JSON。

---

## 1. 全局匹配节奏（BO9）

### 1.1 阶段时长（写入 `MatchTuning.json`）

| 阶段 | 枚举 | 时长(s) | 说明 |
|:--|:--|:--|:--|
| 大厅 | `Lobby` | — | 手动开始 |
| 规则抽取 | `RuleSelect` | 5 | 公布变体 + 落后补偿 |
| 画枪 | `Drawing` | 15 | 落后者 +5s（上限 20s） |
| 亮剑 | `Showcase` | 3 | 全场画作 3D 环绕展示 |
| 乱斗 | `Combat` | 35 | 30~45s 区间内的默认取中值 |
| 回合结算 | `RoundEnd` | 5 | 高光 Top3 + 回合数据 |
| 局终 | `GalleryEnd` | — | 美术馆颁奖 |

单局 = 9 回合（BO9，先得 5 胜者胜）。

### 1.2 `MatchTuning.json` 字段设计（平铺，JsonUtility 兼容）

```jsonc
{
  "version": "0.1.0",
  "health": 100,
  "baseFireInterval": 0.35,
  "damageMin": 3.0,
  "damageMax": 45.0,
  "effectivePixelCap": 120,
  "moveSpeedFloor": 0.35,
  "spreadMinDeg": 0.6,
  "spreadMaxDeg": 12.0,
  "spreadPerBarrelLength": 0.55,
  "spreadPerNeckDeficit": 0.8,
  "ammoStripPerShot": 1,
  "ammoStripPerShotLargeGun": 2,
  "largeGunPixelThreshold": 60,
  "degradedPixelThreshold": 5,
  "degradedKnockbackRatio": 0.3,
  "degradedFireInterval": 0.8,
  "fractureGraceInvulnSeconds": 1.5,
  "groundEffectPoolSize": 30,
  "coverBlockPoolSize": 15,
  "coverLifetimeSeconds": 5.0,
  "coverDamageAbsorb": 0.6,
  "ghostThrowCooldownSeconds": 3.0,
  "ghostThrowStrengthRatio": 0.5,
  "roundCount": 9,
  "winsToTakeMatch": 5,
  "warmupVariantCount": 2,
  "drawTimeBonusSeconds": 5,
  "drawTimeBonusMaxSeconds": 20,
  "leadMarginRounds": 2
}
```

> **JsonUtility 约束**：`JsonUtility` 不支持 `Dictionary`、不支持多态、不支持顶层数组。配置一律使用**平铺类 + 数组 + id 索引**。

---

## 2. 属性公式定稿（`WeaponStatsCalculator.Calculate`）

### 2.1 公式（直接替换规格书 01 的粗略版）

```csharp
// N    = 有效像素数（已过 BFS 连通域过滤）
// L    = 枪管长度 = maxX - HandleOrigin.x
// MinNeckWidth = 握把列到枪口列之间每列连续像素高度的最小值
int    N_eff   = Mathf.Min(N, tuning.effectivePixelCap);
float  Damage  = Mathf.Clamp(config.baseDamagePerPixel * N_eff
                              * paint.damageMultiplier,
                              tuning.damageMin, tuning.damageMax);
float  Interval= tuning.baseFireInterval / paint.fireRateMultiplier;
float  Spread  = Mathf.Max(tuning.spreadMinDeg,
                              tuning.spreadMaxDeg
                              - L * tuning.spreadPerBarrelLength)
                  + Mathf.Max(0, 5 - MinNeckWidth) * tuning.spreadPerNeckDeficit;
float  Weight  = N * paint.recoilMultiplier;
float  Recoil  = config.recoilPerPixel * Weight;
float  MoveMul = Mathf.Max(tuning.moveSpeedFloor,
                              1f - N * config.moveSpeedPenaltyPerPixel);
int    Durability = (MinNeckWidth <= config.fragileNeckThreshold
                    && L > config.fragileLengthThreshold)
                   ? Mathf.Clamp(MinNeckWidth * 2 + 2, 3, 8) : 999;
```

> **注意**：`config.baseDamagePerPixel = 0.25`、`recoilPerPixel = 0.18`、`moveSpeedPenaltyPerPixel = 0.0025` **保持不变**，仅新增上限项。所有上限集中在 `MatchTuning.json`，便于后期整体调参。

### 2.2 `PaintsConfig.json` 新增字段（每条 paints[] 追加）

> **✅ 已落地（`PaintsConfig.json` v0.3.0）**：下表字段已全部写入，每条颜料统一 **24 字段**。本节保留作为字段语义口径。

| 字段 | 类型 | 实际取值（6 颜料） | 用途 |
|:--|:--|:--|:--|
| `selfDamageRatio` | float | 红 0.5，其余 0 | 自身承受该效果的比例（爆炸防自杀刷屏） |
| `falloffMinMultiplier` | float | 红 0.3，其余 1.0 | 范围伤害边缘衰减下限 |
| `bounceCount` | int | 黄 2，其余 0 | 弹丸反弹次数 |
| `surfaceLifetimeSeconds` | float | 蓝 8 / 黄 6 / 绿 6，其余 0 | 地面效果存活 |
| `surfaceFriction` | float | 蓝 0.6，其余 1.0 | 冰面摩擦（接 `FirstPersonPlayerController._groundFriction`） |
| `surfaceSpeedMultiplier` | float | 蓝 1.35 / 绿 0.55，其余 1.0 | 冰面加速 / 腐蚀减速 |
| `dotDamagePerSecond` | float | 绿 6.0，其余 0 | 腐蚀每秒伤害（跳伤间隔取 `CombatConfig.corrosionTickIntervalSeconds`） |
| `dotMaxTotalDamage` | float | 绿 30，其余 0 | 持续伤害封顶 |
| `slowMultiplier` | float | 绿 0.55，其余 1.0 | 减速倍率（命中玩家时生效） |
| `slowDurationSeconds` | float | 绿 4.0，其余 0 | 腐蚀减速持续 |
| `coverAbsorbRatio` | float | 黑 0.6，其余 0 | 炭黑掩体吸收伤害比例 |

> **字段名不得改动既有字段**（`id/key/nameZh/hexColor/damageMultiplier/recoilMultiplier/fireRateMultiplier/projectileSpeed/effectType/effectRadius/knockbackForce`），以免破坏 `PaintsConfigData.cs` 与 `01` 规格已实现的解析。
>
> **字段改名说明**：本单原提 `dotDamage` + `dotIntervalSeconds` + `surfaceSpeedMultiplier`，为与 `02_NetworkSync` §1.5 的 `PaintDef` 字段集（`dotDamagePerSecond` / `dotDurationSeconds` / `slowMultiplier`）保持单一真值，**统一改为 `dotDamagePerSecond` / `slowMultiplier`**，跳伤间隔改由 `CombatConfig.corrosionTickIntervalSeconds` 承载，避免同一数值在两张表里各写一份。
>
> **「作用面」不落字段**：GDD §3.x 的"作用面"（命中玩家 / 地面 / 墙体）由 `effectType` + §3.2 命中分发规则表唯一决定，**不再单列 `effectSurface` 字符串**，避免同一语义两处维护。

### 2.3 6 颜料定稿数值表

| id | key | 名称 | 作用面 | 伤× | 后坐× | 射速× | 弹速 | 半径 | 击退 | effectType |
|:--|:--|:--|:--|:--|:--|:--|:--|:--|:--|:--|
| 1 | crimson_blast | 朱红·爆裂 | Player/Wall | 1.35 | 1.8 | 0.75 | 28 | 3.5 | 14 | Explosion |
| 2 | cobalt_slide | 钴蓝·滑冰 | Ground | 0.85 | 0.8 | 1.25 | 34 | 2.5 | 4 | IceSurface |
| 3 | lemon_bounce | 明黄·弹跳 | Player/Wall(弹) + Ground(蹦床) | 0.95 | 1.0 | 1.15 | 32 | 2.2 | 8 | BouncePad |
| 4 | acid_green | 翠绿·腐蚀 | Ground | 0.70 | 0.9 | 1.30 | 26 | 2.8 | 3 | CorrosionDot |
| 5 | charcoal_heavy | 炭黑·重击 | Player + Ground(掩体) | 1.50 | 1.4 | 0.65 | 45 | 1.5 | 20 | HeavyKnockback |
| 6 | eraser_white | 纯白·橡皮擦 | Ground | 0.50 | 0.7 | 1.00 | 30 | 2.0 | 5 | EraseFloorTile |

> 与现有 `PaintsConfig.json` 数值一致，**本次不改基础值**，只补 §2.2 的新字段。

---

## 3. 6 颜料机制实现规格（交 `docs/specs/02a_PaintEffects.md` 展开）

### 3.1 脚本路径与类名（沿用 `Architecture.md` 目录约定）

| 脚本 | 命名空间 | 职责 |
|:--|:--|:--|
| `Assets/Scripts/Combat/PaintEffectDispatcher.cs` | `PaintBlast.Combat` | **新增**。按 `effectType` 分发 6 种命中行为；统一入口 `Dispatch(PaintHitContext ctx)` |
| `Assets/Scripts/Combat/PaintSurfaceZone.cs` | `PaintBlast.Combat` | 已有，扩展：新增 `effectType` 分支（IceSurface / BouncePad / CorrosionDot）与冷却 |
| `Assets/Scripts/Combat/PaintSurfaceManager.cs` | `PaintBlast.Combat` | 已有，扩展：地面效果池 30 + 掩体池 15（两个独立池） |
| `Assets/Scripts/Combat/DestructibleFloorGrid.cs` | `PaintBlast.Combat` | 已有，扩展：`EraseTilesInRadius` 需同时清除该区域的地面效果与掩体 |
| `Assets/Scripts/Combat/PaintProjectile.cs` | `PaintBlast.Combat` | 已有，扩展：反弹次数、自伤比例、衰减系数 |
| `Assets/Scripts/Combat/PaintWeaponController.cs` | `PaintBlast.Combat` | 已有，扩展：弹药即像素（外沿剥离）、裸管退化、重绘次数 |

### 3.2 命中分发规则表（`PaintEffectDispatcher`）

| effectType | 命中玩家 | 命中地面 | 命中墙体 | 附加 |
|:--|:--|:--|:--|:--|
| Explosion | 范围伤害（按距离衰减至 30%）+ 径向击退 14 | 仅贴红色污渍贴花，**不爆** | 同命中玩家 | 自身承受伤害 ×0.5，**自身击退全额** |
| IceSurface | 失控滑移 0.8s（方向=弹道方向），**不减血** | 生成冰面（摩擦 0.6、移速 ×1.35、8s） | 无 | 滑移期间不受控 |
| BouncePad | 弹开（法线反射） | 生成蹦床（弹起冲量 14、6s） | 弹开（前 2 次反射） | 同蹦床对同一玩家 0.35s 冷却 |
| CorrosionDot | 立刻减速 4s（移速 ×0.55） | 生成腐蚀区（6s） | 无 | DOT 3 点 / 0.75s，单次上限 30 |
| HeavyKnockback | 伤害 ×1.5 + 击退 20 | 生成炭黑掩体（挡 60%、5s） | 同地面 | 出生点 3m 内不生成掩体 |
| EraseFloorTile | 擦掉身上颜料溅射（无伤害） | 擦除地板方块 + 清除该点其他地面效果/掩体 | 无 | 出生点 3×3 与舞台边缘 1 环不可擦 |

### 3.3 地面效果覆盖优先级

```
白(擦除) > 蓝/黄/绿(地面效果) > 黑(掩体)
同类型：后生成覆盖先生成（刷新寿命，不叠加强度）
```

实现建议：`PaintSurfaceManager` 维护 `Dictionary<effectType, List<PaintSurfaceZone>>`，每个池独立上限；超出上限时复用**最早生成**的实例（沿用 `skill_03` 约定）。

### 3.4 弹药即像素（`PaintWeaponController`）

- 每次开火剥落 `1 + (N >= 60 ? 1 : 0)` 个像素，**从远离握把 `HandleOrigin` 的最外沿开始**（按到握把距离降序）。
- 有效像素 `< 5` → 武器退化为**裸管**：伤害 0、击退保留 30%、射速 0.8s，**仍可开火，不强制换枪**。
- 剥落后重建 Mesh 并重算属性（沿用 01 规格的"边缘像素褪色/剥落"表现）。
- 回合内**重绘次数上限 1**（`Tab` 回画板；用尽后不可重画）。

### 3.5 断裂反挫败

断裂瞬间持枪者获得 **1.5s 无敌**（新增字段 `fractureGraceInvulnSeconds`）。实现：在 `FirstPersonPlayerController` 增加 `GrantInvulnerable(float seconds)`，倒计时结束前忽略伤害。

---

## 4. 6 整活回合配置（`RoundVariantsConfig.json`）

### 4.1 结构（平铺 + id 索引，JsonUtility 兼容）

```jsonc
{
  "version": "0.1.0",
  "variants": [
    {
      "id": 0,
      "key": "normal",
      "nameZh": "常规创作",
      "announceTextZh": "本回合：常规创作！画你最想在战场上看到的东西。",
      "gravityScale": 1.0,
      "recoilMultiplier": 1.0,
      "weaponScale": 1.0,
      "cameraFovBonus": 0.0,
      "cameraDistanceScale": 1.0,
      "fireRateMultiplier": 1.0,
      "moveSpeedMultiplier": 1.0,
      "drawTimeBonusSeconds": 0.0,
      "minValidPixelsOverride": 0,
      "canvasMode": "Normal",
      "canvasFlashSeconds": 0.0,
      "canvasHandleHighlightAlpha": 1.0,
      "showPreviousWeaponOutlineSeconds": 0.0,
      "lockCanvasOnMouseUp": false,
      "earlyFinishOnDraw": false,
      "giftSwapEnabled": false,
      "giftMinPixels": 0,
      "combatDurationSeconds": 35.0,
      "collisionDamageEnabled": true,
      "landSnapToleranceScale": 1.0
    }
  ]
}
```

> **重要**：`canvasMode` 取值枚举 `Normal / Blackout / OneStroke`；`giftSwapEnabled` 为 `bool`；全部字段平铺，**禁止**使用嵌套对象或字典。

### 4.2 6 变体定稿配置表

| id | key | 名称 | 关键参数 |
|:--|:--|:--|:--|
| 0 | `normal` | 常规创作 | 全部默认；`combatDurationSeconds = 35` |
| 1 | `gift_swap` | 互赠垃圾枪 | `giftSwapEnabled = true`、`giftMinPixels = 24`（覆盖 `minValidPixelsOverride = 24`）、`canvasFlashSeconds = 0`；其余默认 |
| 2 | `blackout_draw` | 熄灯盲画 | `canvasMode = "Blackout"`、`canvasFlashSeconds = 0.3`、`canvasHandleHighlightAlpha = 0.3`、`showPreviousWeaponOutlineSeconds = 1.5`；其余默认 |
| 3 | `low_gravity` | 低重力画室 | `gravityScale = 0.25`、`recoilMultiplier = 1.6`、`landSnapToleranceScale = 2.0`、`collisionDamageEnabled = false`；其余默认。跳跃高度 ×4 由 `gravityScale = 0.25` **隐式导出**，不另设字段 |
| 4 | `giant_gun` | 巨物恐惧症 | `weaponScale = 3.0`、`cameraFovBonus = 10`、`cameraDistanceScale = 1.35`、`fireRateMultiplier = 0.7`、`moveSpeedMultiplier = 0.75`；其余默认 |
| 5 | `one_stroke` | 一笔画大师 | `canvasMode = "OneStroke"`、`lockCanvasOnMouseUp = true`、`earlyFinishOnDraw = true`、`canvasHandleHighlightAlpha = 1.0`；其余默认 |

> **禁止组合**：前 2 回合固定 `id = 0`（`warmupVariantCount`）；之后随机且**不连续重复同一变体**。
> **落后补偿**：分差 ≥ `leadMarginRounds`(2) 时，分差最大者 `drawTimeBonusSeconds = 5`，累计上限 20s（`drawTimeBonusMaxSeconds`）；并列则全员 +3s。

### 4.3 脚本路径与类名

| 脚本 | 命名空间 | 职责 |
|:--|:--|:--|
| `Assets/Scripts/Combat/RoundVariantManager.cs` | `PaintBlast.Combat` | 加载 `RoundVariantsConfig.json`；`ApplyVariant(int variantId)` 统一应用全部参数；`CurrentVariant` 只读属性 |
| `Assets/Scripts/Network/MatchStateMachine.cs` | `PaintBlast.Network` | 已有，扩展：阶段时长改读 `MatchTuning.json`；变体抽取与不重复规则；落后补偿计算 |

---

## 5. 武器进化与解锁（补充 GDD 未细化部分，需架构确认落地可行性）

> **设计意图**：给"画得好"一个正反馈，且**不引入数值膨胀**——只解锁**形态**，不解锁**强度**。

| 里程碑 | 解锁内容 | 判定 |
|:--|:--|:--|
| 累计击杀 10 | 解锁**双管**（并排双枪管，形态变化，伤害不变） | 累计击杀数 |
| 累计击杀 30 | 解锁**锯齿**（枪口锯齿形，散布视觉化，属性不变） | 累计击杀数 |
| 累计击杀 60 | 解锁**双颜色**（允许一枪内混用两种颜料，主颜料决定行为） | 累计击杀数 |

**架构 Agent 需评估**：以上是否可在 `VoxelWeaponMesher` + `WeaponStatsCalculator` 内以"像素图案后处理"实现而不引入新配置字段；若不可行，降级为**纯视觉**（仅改变挤出后的装饰像素，不影响任何属性），并回写 GDD §。

---

## 6. 网络同步契约（Host 权威，FishNet v4）

| 数据 | 载荷 | 通道 | 说明 |
|:--|:--|:--|:--|
| 画作 | `byte[1024]` | `[ServerRpc] ServerSubmitWeaponPixels` → `[ObserversRpc] ObserversApplyWeaponPixels` | 沿用规格 04；严禁传 Mesh |
| 地板擦除 | `ushort tileId` | `[ObserversRpc]` | 沿用规格 04；白枪擦除需同步"同时清除该区域地面效果"，**扩展为 `ushort tileId` + `byte effectType` + `ushort coverId` 三元组**，或改为 `ushort[]` 批量 |
| 回合变体 | `int variantId` | `SyncVar<int> ActiveVariantId` | 沿用规格 04；变体参数由各端本地读同一份 JSON → **要求 JSON 版本一致，Host 启动时广播 `configVersion` 字符串做校验** |
| 阶段与倒计时 | `MatchPhase` + `float` | `SyncVar<MatchPhase>` / `SyncVar<float>` | 沿用规格 04；时长改读 `MatchTuning.json` |
| 伤害/生命 | `int` | `SyncVar<int> Health` / `SyncVar<bool> IsAlive` | 沿用规格 04 |
| 击退/爆发位移 | — | **纯本地表现** | 后坐力位移属本地预测，不同步，避免抖动 |
| 武器进化解锁 | `int` 等级 | `SyncVar<int> WeaponEvolutionLevel` | 新增：各端用同一解锁条件本地推导亦可，**优先本地推导，减少带宽** |

**新增同步契约（`configVersion`）**：
```csharp
public readonly SyncVar<string> ConfigVersion = new SyncVar<string>();
// Host 启动时写入 PaintsConfig/MatchTuning/RoundVariantsConfig 的 version 拼接串
// 客户端不一致 → 提示"配置版本不一致，请更新模组"并拒绝进入对局
```

---

## 7. 边界与防崩清单（交 `skill_06_qa_auditor` 复核）

| # | 边界 | 期望行为 |
|:--|:--|:--|
| B1 | 画布 0 像素 / 全部孤立悬浮像素 | BFS 螺旋找最近像素；仍不足 5 → 小木棍兜底；**不得死循环/越界** |
| B2 | 全满 1024 像素 | `N_eff = min(N,120)` 生效；`MoveMul` 下限 0.35；顶点数超 65535 → `IndexFormat.UInt32` |
| B3 | 裸管状态（<5 像素）开火 | 伤害 0、击退 30%、射速 0.8s，**不报错、不卡住** |
| B4 | 地面效果生成超过池上限 | 复用最早实例，**禁止无限实例化** |
| B5 | 白枪擦除出生点 / 舞台边缘 | 3×3 出生点安全区 + 边缘 1 环**永不擦除** |
| B6 | 低重力下玩家卡在天花板外侧 | 边界软墙 + `landSnapToleranceScale = 2.0` 落地容差 |
| B7 | 爆炸多人重叠同帧 | 同帧最多结算 1 次爆炸范围伤害（防帧率尖峰） |
| B8 | 腐蚀站桩 | 单次 DOT 总伤害封顶 30 点 |
| B9 | 断裂瞬间 | 持枪者 1.5s 无敌，不因断枪当场暴毙 |
| B10 | 回合变体 JSON 缺失 / 字段缺失 | 加载失败回退到内置 `id = 0` 常规变体，**不崩** |
| B11 | 玩家中途掉线 / 挂机 | Drawing 阶段倒计时归零强制收取（空画布发小木棍），状态机不卡死 |
| B12 | 两种配置版本不一致 | Host 广播 `configVersion` 不一致 → 明确提示并拒绝开局 |

---

## 8. 验收清单（架构 Agent 完成规格后自检，逐条打勾）

**配置层**
- [ ] `PaintsConfig.json` 既有字段名全部保留，新增字段按 §2.2 追加
- [ ] `MatchTuning.json` / `RoundVariantsConfig.json` 为平铺结构，`JsonUtility` 可直接解析
- [ ] 6 颜料数值与 §2.3 表格一致（基础值未改动）
- [ ] 6 变体数值与 §4.2 表格一致

**机制层**
- [ ] 伤害随 `N` 线性增长但被 `N_eff = 120` 与 `damageMax = 45` 双重封顶
- [ ] 细长枪 3~8 发断裂，断裂时持枪者 1.5s 无敌
- [ ] 开火像素从外沿剥离，枪越打越短
- [ ] 像素耗尽退化为裸管（伤害 0、击退 30%）
- [ ] 6 颜料命中分发与 §3.2 表格一致，作用面互不串台
- [ ] 地面效果按"白 > 蓝/黄/绿 > 黑"优先级覆盖，同类型刷新不叠加
- [ ] 地面效果池 30 / 掩体池 15 生效，无实例泄漏

**回合层**
- [ ] 前 2 回合固定常规，第 3 回合起随机且不连续重复
- [ ] 熄灯盲画：画布全黑 + 落笔 0.3s 闪光 + 握把点 30% 常亮 + 上一局轮廓 1.5s 辅助
- [ ] 低重力：重力 0.25、后坐 1.6、碰撞无伤害、落地容差 ×2
- [ ] 巨物：武器 ×3、FOV +10、射速 ×0.7、移速 ×0.75、伤害不变
- [ ] 一笔画：抬笔即锁定，画完立刻开打
- [ ] 互赠垃圾枪：循环右移分配，最小有效像素 24

**网络层**
- [ ] 画作只传 `byte[1024]`，全端属性一致（无 `UnityEngine.Random`）
- [ ] 地板擦除同步扩展为 `tileId + effectType + coverId`
- [ ] `configVersion` 不一致时拒绝开局并提示

---

## 9. 交付顺序建议（交 Builder 按原子步执行）

| 步 | 产出 | 前置 |
|:--|:--|:--|
| 1 | `MatchTuning.json` + `PaintsConfig.json` 新增字段 + `PaintsConfigData.cs` 扩展解析 | 无 |
| 2 | `RoundVariantsConfig.json` + `RoundVariantManager.cs` | 步 1 |
| 3 | `PaintEffectDispatcher.cs` + `PaintSurfaceManager` 双池扩展 | 步 1 |
| 4 | `DestructibleFloorGrid` 擦除联动（清除地面效果与掩体） | 步 3 |
| 5 | `PaintWeaponController` 弹药即像素 + 裸管退化 + 重绘次数 | 步 1 |
| 6 | `FirstPersonPlayerController.GrantInvulnerable` + 断裂 1.5s 无敌 | 步 5 |
| 7 | `MatchStateMachine` 读配置时长 + 变体抽取 + 落后补偿 | 步 2 |
| 8 | 联机同步扩展（`configVersion`、擦除三元组） | 步 4、步 7 |

> 每步结束按 `Trae_Master_Playbook.md` §四 的 Prompt 模板执行，**每次只生成 1~2 个脚本**，Unity 编译零报错后再开新对话推进下一步。

---

## 10. 需要架构 Agent 回写 GDD 的开放问题

| # | 问题 | 背景 |
|:--|:--|:--|
| Q1 | §5 武器进化三档是否可在不改属性的前提下落地？ | 若成本过高，降级为纯视觉并回写 GDD §5 |
| Q2 | 白枪擦除的同步扩展用"单次三元组"还是"批量 `ushort[]`"？ | 影响带宽与 `NetworkFloorSync` 接口签名 |
| Q3 | 低重力下 `collisionDamageEnabled = false` 是否需要全局开关字段？ | 建议并入 `RoundVariantsConfig` 平铺字段 |
| Q4 | `configVersion` 校验由 Host 单向广播即可，还是需要双向握手？ | 影响 `MatchStateMachine` 状态流转 |
| Q5 | ~~冰面摩擦取 0.6 还是 0.8？~~ | **✅ 已定案：0.6**（GDD §3.2 为设计口径）。`PaintsConfig.paints[2].surfaceFriction = 0.6`、`CombatConfig.knockback.iceFriction = 0.6`、`skills/skill_03_physics_comedy.md` 已同步回写，三处一致 |

> **回写要求**：结论确定后同步更新 `docs/GDD.md` 对应章节，保持"设计口径单一来源"。
