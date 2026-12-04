using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PaintBlast.Canvas;
using PaintBlast.Config;

namespace PaintBlast.Weapon
{
    /// <summary>
    /// 2D 画作 → 3D 体素武器网格生成器（纯静态工具类，不继承 MonoBehaviour）。
    ///
    /// 几何约定（严格对齐 docs/skills/skill_02_voxel_mesh.md）：
    /// - 画布索引 index = y * 32 + x，x 向右（枪口方向），y 向上；
    /// - 握把点 HandleOrigin(8,8) 对齐到 Mesh 本地坐标原点 (0,0,0)；
    /// - 正面(+Z)/背面(-Z) 永远生成；上/下/左/右 4 个侧面仅在相邻像素为空或越界时生成；
    /// - 每个面独占 4 个顶点（Flat Shading）；
    /// - 顶点色写入该像素对应颜料的 Color32，整把枪只用 1 个材质球（1 DrawCall）；
    /// - 三角形按 Unity 左手系「站在面外侧看为顺时针」绕序排列；
    /// - 纯确定性实现（不调用任何 Random），联机多端重建结果 100% 一致。
    ///
    /// GC 策略：
    /// - List 缓冲（_vertsCache/_trisCache/_colorsCache）是预分配的静态字段，每次 Clear() 复用；
    /// - BuildMesh 是向后兼容壳（内部 new Mesh），BuildMeshInto 是高频路径（调用方传入自己的 Mesh）；
    /// - BuildMeshInto 内部对 Mesh 调 Clear() + MarkDynamic()，让 Unity 走 GPU 动态缓冲区；
    /// - 调用方可对同一个 Mesh 反复调 BuildMeshInto，实现零 GC 重建武器。
    /// </summary>
    public static class VoxelWeaponMesher
    {
        #region 常量

        /// <summary>画布边长（32）。</summary>
        public const int GridSize = PaintCanvasData.GridSize;

        /// <summary>画布像素总数（1024）。</summary>
        public const int PixelCount = PaintCanvasData.PixelCount;

        /// <summary>顶点超过该数量时索引缓冲需切 32 位（UInt16 上限 65535）。</summary>
        private const int IndexFormatThreshold = 65535;

        /// <summary>握把点 X（= HandleOrigin.x），网格原点对齐基准。</summary>
        private static readonly int HandleX = PaintCanvasData.HandleOrigin.x;

        /// <summary>握把点 Y（= HandleOrigin.y），网格原点对齐基准。</summary>
        private static readonly int HandleY = PaintCanvasData.HandleOrigin.y;

        // 静态缓存 List（BuildMeshInto 是高频路径，每次 new 6000 元素 List 会产生显著 GC 尖刺）
        private static readonly List<Vector3> _vertsCache = new List<Vector3>(PixelCount * 4);
        private static readonly List<int> _trisCache = new List<int>(PixelCount * 6);
        private static readonly List<Color32> _colorsCache = new List<Color32>(PixelCount * 4);

        #endregion

        #region 公开接口

        /// <summary>
        /// 把 32×32 画作挤成一整块 3D 网格（向后兼容入口）。
        /// </summary>
        /// <returns>新 Mesh 对象；失败返回 null（已打印错误日志）。</returns>
        public static Mesh BuildMesh(byte[] pixels, PaintsConfig config, float voxelSize, float depth, string meshName = "PaintGunMesh")
        {
            Mesh mesh = new Mesh();
            mesh.name = string.IsNullOrEmpty(meshName) ? "PaintGunMesh" : meshName;
            if (BuildMeshInto(mesh, pixels, config, voxelSize, depth))
                return mesh;
            Object.Destroy(mesh);
            return null;
        }

        /// <summary>
        /// 高频路径：把体素网格数据直接填充到调用方传入的 Mesh 对象。
        /// 调用方可对同一个 Mesh 反复调用，实现零 GC（List 缓冲复用 + mesh.Clear + MarkDynamic）。
        /// 场景例：PaintWeaponController 在换画/重建武器时传入自己的 _currentMesh，避免每次 new/destroy。
        /// </summary>
        /// <param name="target">要填充的 Mesh 对象（不能为 null）。</param>
        /// <param name="pixels">画作数据，长度必须为 1024。</param>
        /// <param name="config">颜料配置；null 时回落 PaintsConfig.Instance。</param>
        /// <param name="voxelSize">体素边长（米），<=0 时回落配置。</param>
        /// <param name="depth">挤出厚度（米），<=0 时回落配置。</param>
        /// <returns>成功 true，参数非法或画布为空时返回 false。</returns>
        public static bool BuildMeshInto(Mesh target, byte[] pixels, PaintsConfig config, float voxelSize, float depth)
        {
            if (target == null)
            {
                Debug.LogError("[VoxelWeaponMesher.BuildMeshInto] target Mesh 为 null。");
                return false;
            }

            if (pixels == null || pixels.Length != PixelCount)
            {
                Debug.LogError("[VoxelWeaponMesher] 画作数据非法，长度必须为 " + PixelCount + "。");
                return false;
            }

            if (config == null)
            {
                config = PaintsConfig.Instance;
                if (config == null)
                {
                    Debug.LogError("[VoxelWeaponMesher] 颜料配置不可用。");
                    return false;
                }
            }

            GlobalFormulas formulas = config.globalFormulas;
            if (voxelSize <= 0f && formulas != null) voxelSize = formulas.voxelSize;
            if (depth <= 0f && formulas != null) depth = formulas.extrudeDepth;

            if (voxelSize <= 0f || depth <= 0f)
            {
                Debug.LogError("[VoxelWeaponMesher] 体素尺寸 / 挤出厚度非法。");
                return false;
            }

            // 颜料颜色查表
            Color32[] paintColors = new Color32[PaintsConfig.MaxPaintId + 1];
            for (int id = 0; id <= PaintsConfig.MaxPaintId; id++)
                paintColors[id] = config.GetColor32ById((byte)id);

            List<Vector3> vertices = _vertsCache; vertices.Clear();
            List<int> triangles = _trisCache; triangles.Clear();
            List<Color32> vertexColors = _colorsCache; vertexColors.Clear();

            float halfDepth = depth * 0.5f;
            bool warnedUnknownPaint = false;

            for (int y = 0; y < GridSize; y++)
            {
                for (int x = 0; x < GridSize; x++)
                {
                    int index = y * GridSize + x;
                    byte paintId = pixels[index];
                    if (paintId == 0) continue;

                    if (paintId > PaintsConfig.MaxPaintId)
                    {
                        if (!warnedUnknownPaint)
                        {
                            Debug.LogWarning("[VoxelWeaponMesher] 存在超出范围的颜料编号，已跳过。");
                            warnedUnknownPaint = true;
                        }
                        continue;
                    }

                    Color32 color = paintColors[paintId];

                    float x0 = (x - HandleX) * voxelSize;
                    float x1 = x0 + voxelSize;
                    float y0 = (y - HandleY) * voxelSize;
                    float y1 = y0 + voxelSize;
                    float z0 = -halfDepth;
                    float z1 = halfDepth;

                    Vector3 c0 = new Vector3(x0, y0, z0);
                    Vector3 c1 = new Vector3(x1, y0, z0);
                    Vector3 c2 = new Vector3(x1, y1, z0);
                    Vector3 c3 = new Vector3(x0, y1, z0);
                    Vector3 c4 = new Vector3(x0, y0, z1);
                    Vector3 c5 = new Vector3(x1, y0, z1);
                    Vector3 c6 = new Vector3(x1, y1, z1);
                    Vector3 c7 = new Vector3(x0, y1, z1);

                    AddFace(vertices, triangles, vertexColors, color, c5, c6, c7, c4);
                    AddFace(vertices, triangles, vertexColors, color, c0, c3, c2, c1);
                    if (!IsSolid(pixels, x + 1, y)) AddFace(vertices, triangles, vertexColors, color, c1, c2, c6, c5);
                    if (!IsSolid(pixels, x - 1, y)) AddFace(vertices, triangles, vertexColors, color, c4, c7, c3, c0);
                    if (!IsSolid(pixels, x, y + 1)) AddFace(vertices, triangles, vertexColors, color, c3, c7, c6, c2);
                    if (!IsSolid(pixels, x, y - 1)) AddFace(vertices, triangles, vertexColors, color, c1, c5, c4, c0);
                }
            }

            if (vertices.Count == 0)
            {
                Debug.LogError("[VoxelWeaponMesher] 画布为空，未生成任何几何体。");
                return false;
            }

            // 关键：Clear + MarkDynamic 让 Unity 走 GPU 动态缓冲区，避免每次重新分配
            target.Clear();
            target.MarkDynamic();

            if (vertices.Count > IndexFormatThreshold)
                target.indexFormat = IndexFormat.UInt32;

            target.SetVertices(vertices);
            target.SetTriangles(triangles, 0);
            target.SetColors(vertexColors);
            target.RecalculateNormals();
            target.RecalculateBounds();
            return true;
        }

        #endregion

        #region 内部工具

        private static void AddFace(List<Vector3> vertices, List<int> triangles, List<Color32> vertexColors, Color32 color,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int baseIndex = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            vertexColors.Add(color); vertexColors.Add(color); vertexColors.Add(color); vertexColors.Add(color);
            triangles.Add(baseIndex); triangles.Add(baseIndex + 1); triangles.Add(baseIndex + 2);
            triangles.Add(baseIndex); triangles.Add(baseIndex + 2); triangles.Add(baseIndex + 3);
        }

        private static bool IsSolid(byte[] pixels, int x, int y)
        {
            if (x < 0 || x >= GridSize || y < 0 || y >= GridSize) return false;
            return pixels[y * GridSize + x] != 0;
        }

        #endregion
    }
}
