# Skill-01: Unity-URP-SafeCoder（通用编码护栏）

执行所有 Unity C# 编码任务时严格遵守以下铁律：
1. **引擎与 API 锁定**：目标引擎为 **Unity 2022.3 LTS (URP)**。
   - 输入系统使用 Legacy Input（`Input.GetKey` / `Input.GetMouseButton` / `Input.GetAxisRaw`），禁止引入 `UnityEngine.InputSystem`。
   - 物理速度使用 `Rigidbody.velocity`（勿写 Unity 6 的 `linearVelocity`）。
   - JSON 反序列化优先使用 Unity 原生 `JsonUtility`，数据类标记 `[System.Serializable]`，字段名与 JSON 键名完全一致。
2. **命名与结构**：
   - 命名空间统一 `PaintBlast.<Module>`（如 `PaintBlast.Canvas`、`PaintBlast.Weapon`、`PaintBlast.Combat`、`PaintBlast.Network`、`PaintBlast.Config`）。
   - 公共类/方法/属性用 `PascalCase`，私有字段用 `_camelCase`。
   - 数据类与核心算法类尽量保持纯 C#（不继承 `MonoBehaviour`），便于单测与联机确定性复用。
3. **零 GC 与防空引用**：
   - `Update()` / `FixedUpdate()` 中严禁 `new List/Dictionary/array`、严禁 `GetComponent`、严禁 `GameObject.Find`、严禁 `Camera.main`（必须提前在 `Awake/Start` 缓存）。
   - 所有跨组件引用加 `[SerializeField]`，使用前必须判空并输出清晰 `Debug.LogWarning`。
4. **严禁手改 Unity 序列化资产**：
   - 禁止直接修改 `.unity`、`.prefab`、`.meta` 文件内容；需要搭场景或挂载组件时，写 `Assets/Scripts/Editor/` 菜单脚本或给出清晰的 Inspector 连线清单。
