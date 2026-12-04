# Skill-02: VoxelMesh-Math-Guard（32×32 体素网格护栏）

生成 2D→3D 挤出武器网格时严格遵守以下几何约定：
1. **画布坐标系**：
   - `GridSize = 32`，一维索引 `index = y * 32 + x`（`x ∈ [0,31]` 向右，`y ∈ [0,31]` 向上）。
   - `HandleOrigin = (8, 8)` 必须对齐到 Mesh 本地坐标原点 `(0, 0, 0)`：
     - 像素 `(x, y)` 对应的局部 X 范围：`[(x - 8) * voxelSize, (x - 7) * voxelSize]`
     - 局部 Y 范围：`[(y - 8) * voxelSize, (y - 7) * voxelSize]`
     - 局部 Z 范围：`[-depth * 0.5f, +depth * 0.5f]`
2. **单 DrawCall 与顶点色**：
   - 不使用多材质/子网格。每个面的 4 个顶点写入该像素对应的 `Color32` 顶点色。
   - 仅当某个方向相邻像素为空（`0`）或越界时，才生成该侧面（前后两面始终生成），彻底消除内部冗余面。
3. **防止背面剔除（Unity 左手坐标系）**：
   - 面向观察者时，三角形 3 个顶点必须按**顺时针（Clockwise）**绕序排列，确保法线严格朝外。
   - 每个面使用独立 4 顶点（不共享邻面顶点），保证 Flat Shading 棱角锐利。
   - 赋值顺序：`mesh.SetVertices` → `mesh.SetTriangles` → `mesh.SetColors` → `mesh.RecalculateNormals()` → `mesh.RecalculateBounds()`。
4. **确定性**：
   - `BuildMesh` 必须是纯确定性函数，严禁在内部调用 `UnityEngine.Random`，保证联机多端重建结果 100% 一致。
