# Sprint 1 任务规格书：单机版手绘颜料枪 MVP

> **给 Trae 的指令**：请结合 `.trae/rules/project_rules.md` 与 `docs/Architecture.md`，严格按本规格书在 `Assets/Scripts/` 下实现第一阶段单机可玩原型。

## 1. 模块一：32×32 2D 画板 (`Assets/Scripts/Canvas/`)
- **脚本**：`PaintCanvasData.cs`、`PaintCanvasUI.cs`
- **数据结构**：
  - 常量 `public const int GridSize = 32;`
  - 固定握把坐标 `Vector2Int HandleOrigin = new Vector2Int(8, 8);`（画板 UI 上需用高亮标记提示玩家握持点，发射方向默认向右 `+X`）。
  - 存储数组 `public byte[] Pixels = new byte[GridSize * GridSize];`（`0`=空，`1~6`=对应 `PaintsConfig.json` 中的颜料 ID）。
- **交互功能**：
  - 支持鼠标左键绘制（可切换 1px / 2px / 3px 笔刷）、右键擦除、切换 1~6 号颜料、一键清空。
  - **连通域过滤（BFS）**：点击“生成武器”时，从 `HandleOrigin` 附近最近的非空像素做 BFS，丢弃未与主体相连的孤立悬浮像素。
  - **空画布兜底**：若有效像素数 `< 5`，自动填充预设的“耻辱小木棍”像素图案。

## 2. 模块二：2D → 3D 挤出网格生成 (`Assets/Scripts/Weapon/VoxelWeaponMesher.cs`)
- **输入**：`byte[] pixels`、`PaintsConfig` 颜色映射、体素单格尺寸 `float voxelSize = 0.03f`、挤出厚度 `float depth = 0.06f`。
- **生成逻辑**：
  - 对每个非空像素 `(x, y)` 生成前/后面片；仅在上下左右相邻格为空或越界时生成侧面，避免内部冗余面片。
  - 顶点色（Vertex Color）直接写入对应颜料颜色，方便搭配 URP / LilToon 单一材质球渲染，做到 **1 个 DrawCall**。
  - 将 `HandleOrigin` 对齐到 Mesh 本地坐标原点 `(0, 0, 0)`，确保角色手部握持位置准确。
  - 自动生成 `BoxCollider` 或简化 `MeshCollider`。

## 3. 模块三：形状 → 武器属性公式 (`Assets/Scripts/Weapon/WeaponStatsCalculator.cs`)
- 读取 `Assets/StreamingAssets/Configs/PaintsConfig.json` 中的系数。
- **统计指标**：
  - `N`：有效像素总数（决定重量、基础伤害、后坐力反推力、移速惩罚）。
  - `L`：枪管长度（最右非空列 `maxX - HandleOrigin.x`；决定射程与散布）。
  - `MuzzleY`：最右非空列的像素中心 Y，作为枪口发射点 `MuzzleLocalPos`。
  - `MinNeckWidth`：从握把列到枪口列之间，每一列连续像素高度的最小值（决定结构耐久度）。
  - `DominantPaintId`：占比最高的颜料 ID（决定主子弹类型）。
- **结构断裂判定**：
  - 当 `MinNeckWidth <= 2` 且 `L > 14` 时，标记该列为脆弱点 `BreakColumnX`。
  - 每次开火扣除耐久，耐久归零时将 `Pixels` 按 `BreakColumnX` 拆分为左右两部分：左半部分重新生成手持断枪，右半部分生成独立带 `Rigidbody` 的物理碎块向前飞出。

## 4. 模块四：最小射击闭环 (`Assets/Scripts/Combat/PaintWeaponController.cs`)
- 左键开火：从 `MuzzleLocalPos` 发射颜料弹丸，并对玩家自身 `Rigidbody` / `CharacterController` 施加反向后坐力推力。
- 每次开火随机将枪身最边缘的 1~2 个像素设为“褪色/剥落”状态（视觉上体现颜料消耗）。
- 按 `R` 键在原型阶段直接恢复满颜料，方便反复测试手感。

## 5. 验收标准（Unity 编辑器内）
1. 在画板上画一把“细长狙击枪”和一把“巨型红色方块炮”，一键挤出 3D 模型拿在第一人称视角里。
2. 细长枪射得远、散布小，但连开几枪后枪管从最细处震断掉落。
3. 巨型红色炮开火时后坐力极大，能把玩家自己推飞。
