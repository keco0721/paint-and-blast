# Skill-03: Physics-Comedy-Tuner（物理喜剧与手感护栏）

实现移动、后坐力推飞、颜料地面互动与武器断裂时遵守以下方案：
1. **玩家移动模型（CharacterController + 外力向量）**：
   - 玩家使用 `CharacterController` 而非刚体，避免高速撞墙穿模或翻滚失控。
   - 维护独立速度向量 `private Vector3 _externalVelocity;`：
     - 开火后坐力、朱红爆炸击退、炭黑重击、明黄蹦床均通过 `AddImpulse(Vector3 impulse)` 累加到 `_externalVelocity`。
     - 每帧按当前地面摩擦系数 `_currentFriction`（默认 `8f`，钴蓝冰面降为 `0.6f`）对水平 `_externalVelocity` 做阻尼衰减，垂直分量受重力影响。
2. **武器结构断裂物理**：
   - 仅当 `MinNeckWidth <= fragileNeckThreshold && Length > fragileLengthThreshold` 时标记为易断武器。
   - 耐久归零时按 `BreakColumnX` 将 `byte[1024]` 拆为左右两份：
     - 左半边更新手持武器 Mesh 并重算属性（保留握把部分继续战斗）；
     - 右半边在当前枪械世界位姿生成独立 `GameObject`，挂载 `MeshFilter`、`MeshRenderer`、`MeshCollider (convex = true)` 与 `Rigidbody`，施加向前上方冲量与随机角速度，6 秒后自动 `Destroy`。
3. **性能与对象池**：
   - 地面颜料区域（滑冰/蹦床/腐蚀）与临时炭黑掩体使用固定上限队列/对象池（如上限 30 个），超出时复用最早生成的实例，禁止无限实例化。
