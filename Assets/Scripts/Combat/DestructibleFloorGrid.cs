using System.Collections.Generic;
using UnityEngine;
using PaintBlast.Core;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 可破坏地板网格：由素描方块组成的矩形地面，白色橡皮擦颜料命中处可被擦掉。
    ///
    /// 联机契约（Fish-Net v4 / Host 权威，见 docs/Architecture.md §3、docs/specs/02 §6）：
    /// - 每个方块有唯一编号 <see cref="DestructibleFloorTile.TileId"/>（ushort），
    ///   编号按**行主序**分配（行 = Z 轴，列 = X 轴，TileId = row * width + col），
    ///   因此同一份布局在所有客户端能推导出完全一致的编号；
    /// - 联机只同步 tileId 列表，不做实时 CSG 布尔运算；
    /// - 擦除范围判定用水平面（XZ）距离，忽略命中点与方块中心的垂直偏差，
    ///   保证 Host 与 Client 用同一套公式得到同一批 tileId。
    ///
    /// 性能：帧循环内零 GC —— 组件引用在 Awake 缓存，擦除接口复用调用方传入的数组，
    /// 内部缓冲只在生成时分配一次。
    /// </summary>
    public class DestructibleFloorGrid : MonoBehaviour
    {
        #region 序列化字段

        [Header("网格参数（缺省值；GenerateGrid 的实参会覆盖）")]
        [SerializeField] private int _width = 16;
        [SerializeField] private int _depth = 16;
        [SerializeField] private float _tileSize = 2f;

        [Header("方块外观")]
        [SerializeField] private float _tileThickness = 0.2f;

        /// <summary>相邻方块之间的缝隙比例（让方块矩阵看得出是一块一块的素描方砖）。</summary>
        [SerializeField] private float _tileGapRatio = 0.06f;

        [Header("外观（留空则运行时自动创建共享材质）")]
        [SerializeField] private Material _tileMaterial = null;

        #endregion

        #region 常量

        /// <summary>TileId 类型上限（ushort），方块总数不得超过该值。</summary>
        private const int MaxTileCount = 65536;

        /// <summary>项目自带顶点色卡通 Shader（素描风格）。</summary>
        private const string VertexColorShaderName = "PaintBlast/URP_VoxelVertexColor";

        /// <summary>回退 Shader（顶点色 Shader 不可用时）。</summary>
        private const string LitShaderName = "Universal Render Pipeline/Lit";

        private const string UnlitShaderName = "Unlit/Color";

        // 色板取自 Assets/StreamingAssets/Configs/ArtPalette.json（唯一色板，禁止临时起意的新色）
        private static readonly Color32 TopFaceColor = ParseHexColor("#F7F4EC");    // core.paperWarm
        private static readonly Color32 SideFaceColor = ParseHexColor("#E3DCCB");   // environment.classroomFloor
        private static readonly Color32 BottomFaceColor = ParseHexColor("#E8E3D6"); // core.paperShade

        #endregion

        #region 运行时状态

        /// <summary>全部方块，按 TileId 索引（_tiles[tileId] 即该编号的方块）。</summary>
        private DestructibleFloorTile[] _tiles;

        /// <summary>便捷重载复用的内部缓冲（生成时分配一次，调用期零 GC）。</summary>
        private ushort[] _eraseBuffer;

        /// <summary>所有方块共享的材质（运行时自动创建时持有，销毁时释放）。</summary>
        private Material _runtimeMaterial;

        /// <summary>所有方块共享的网格（运行时创建，销毁时释放）。</summary>
        private Mesh _runtimeMesh;

        /// <summary>缓冲不足的告警只提示一次，避免刷屏。</summary>
        private bool _overflowWarned;

        #endregion

        #region 对外成员

        /// <summary>网格列数（X 轴方向方块数）。</summary>
        public int Width
        {
            get { return _width; }
        }

        /// <summary>网格行数（Z 轴方向方块数）。</summary>
        public int Depth
        {
            get { return _depth; }
        }

        /// <summary>单个方块边长（米）。</summary>
        public float TileSize
        {
            get { return _tileSize; }
        }

        /// <summary>方块总数（可用于预分配擦除结果缓冲）。</summary>
        public int TileCount
        {
            get { return _tiles != null ? _tiles.Length : 0; }
        }

        /// <summary>网格是否已生成。</summary>
        public bool IsGenerated
        {
            get { return _tiles != null && _tiles.Length > 0; }
        }

        #endregion

        #region Unity 生命周期

        private void Awake()
        {
            // 场景里已预生成方块 → 直接接管（保留美术摆好的位置）；否则运行时自动生成
            DestructibleFloorTile[] existing = GetComponentsInChildren<DestructibleFloorTile>(true);
            if (existing != null && existing.Length > 0)
            {
                AdoptExistingTiles(existing);
            }
            else
            {
                GenerateGrid(_width, _depth, _tileSize);
            }
        }

        private void OnDestroy()
        {
            if (_runtimeMesh != null)
            {
                Destroy(_runtimeMesh);
                _runtimeMesh = null;
            }

            if (_runtimeMaterial != null)
            {
                Destroy(_runtimeMaterial);
                _runtimeMaterial = null;
            }
        }

        #endregion

        #region 网格生成

        /// <summary>
        /// 生成素描方块矩阵（重新生成时会先清掉上一批方块）。
        ///
        /// 布局：网格以本物体为原点居中，X 为列（宽），Z 为行（深），
        /// TileId 按行主序分配：TileId = row * width + col。
        /// </summary>
        /// <param name="width">列数（X 方向）。</param>
        /// <param name="depth">行数（Z 方向）。</param>
        /// <param name="tileSize">单块边长（米）。</param>
        public void GenerateGrid(int width = 16, int depth = 16, float tileSize = 2f)
        {
            if (width <= 0 || depth <= 0 || tileSize <= 0f)
            {
                Debug.LogError("[DestructibleFloorGrid] 网格参数非法（width/depth 必须为正，tileSize 必须大于 0），已中止生成。", this);
                return;
            }

            long total = (long)width * depth;
            if (total > MaxTileCount)
            {
                Debug.LogError("[DestructibleFloorGrid] 方块总数 " + total + " 超过 ushort 编号上限 " + MaxTileCount + "，已中止生成。", this);
                return;
            }

            ClearGeneratedTiles();

            _width = width;
            _depth = depth;
            _tileSize = tileSize;

            if (_runtimeMesh != null)
            {
                Destroy(_runtimeMesh);
            }

            _runtimeMesh = BuildTileMesh();
            Material material = ResolveMaterial();

            int count = width * depth;
            _tiles = new DestructibleFloorTile[count];
            _eraseBuffer = new ushort[count];

            float halfSpanX = (width - 1) * 0.5f;
            float halfSpanZ = (depth - 1) * 0.5f;
            float visualSize = tileSize * (1f - Mathf.Clamp01(_tileGapRatio));

            for (int row = 0; row < depth; row++)
            {
                for (int col = 0; col < width; col++)
                {
                    int id = row * width + col;

                    GameObject tileObject = new GameObject("FloorTile_" + id);
                    tileObject.transform.SetParent(transform, false);
                    tileObject.transform.localPosition = new Vector3(
                        (col - halfSpanX) * tileSize,
                        -_tileThickness * 0.5f,
                        (row - halfSpanZ) * tileSize);
                    tileObject.transform.localScale = new Vector3(visualSize, _tileThickness, visualSize);

                    MeshFilter meshFilter = tileObject.AddComponent<MeshFilter>();
                    meshFilter.sharedMesh = _runtimeMesh;

                    MeshRenderer meshRenderer = tileObject.AddComponent<MeshRenderer>();
                    meshRenderer.sharedMaterial = material;

                    BoxCollider boxCollider = tileObject.AddComponent<BoxCollider>();
                    boxCollider.size = Vector3.one;

                    DestructibleFloorTile tile = tileObject.AddComponent<DestructibleFloorTile>();
                    tile.Initialize((ushort)id);

                    _tiles[id] = tile;
                }
            }
        }

        /// <summary>
        /// 接管场景里已摆好的方块：按（行 Z、列 X）排序后依次分配行主序编号。
        /// </summary>
        private void AdoptExistingTiles(DestructibleFloorTile[] existing)
        {
            List<DestructibleFloorTile> ordered = new List<DestructibleFloorTile>(existing);
            ordered.Sort(CompareTileRowThenColumn);

            int count = ordered.Count;
            _tiles = new DestructibleFloorTile[count];
            _eraseBuffer = new ushort[count];

            int detectedDepth = CountRowCount(ordered);

            Material material = ResolveMaterial();
            if (_runtimeMesh == null)
            {
                _runtimeMesh = BuildTileMesh();
            }

            Mesh mesh = _runtimeMesh;

            for (int i = 0; i < count; i++)
            {
                DestructibleFloorTile tile = ordered[i];
                EnsureTileVisual(tile, mesh, material);
                tile.Initialize((ushort)i);
                _tiles[i] = tile;
            }

            int detectedWidth = CountFirstRowWidth(ordered);
            _width = detectedWidth > 0 ? detectedWidth : count;
            _depth = Mathf.Max(detectedDepth, 1);

            // 由方块间距反推边长（用于后续按半径擦除的粗略参数展示）
            if (count > 1)
            {
                float spacing = Mathf.Abs(ordered[1].transform.localPosition.x - ordered[0].transform.localPosition.x);
                if (spacing > 0.001f)
                {
                    _tileSize = spacing;
                }
            }
        }

        /// <summary>
        /// 为已摆好的方块补齐渲染与碰撞组件（场景预生成时若缺组件则自动补上）。
        /// </summary>
        private static void EnsureTileVisual(DestructibleFloorTile tile, Mesh mesh, Material material)
        {
            if (tile == null)
            {
                return;
            }

            MeshFilter meshFilter = tile.GetComponent<MeshFilter>();
            if (meshFilter == null)
            {
                meshFilter = tile.gameObject.AddComponent<MeshFilter>();
            }

            if (meshFilter.sharedMesh == null && mesh != null)
            {
                meshFilter.sharedMesh = mesh;
            }

            MeshRenderer meshRenderer = tile.GetComponent<MeshRenderer>();
            if (meshRenderer == null)
            {
                meshRenderer = tile.gameObject.AddComponent<MeshRenderer>();
            }

            if (meshRenderer.sharedMaterial == null && material != null)
            {
                meshRenderer.sharedMaterial = material;
            }

            if (tile.GetComponent<Collider>() == null)
            {
                BoxCollider boxCollider = tile.gameObject.AddComponent<BoxCollider>();
                boxCollider.size = Vector3.one;
            }

            // 组件可能是 Awake 之后才补挂的，重新缓存一次引用
            tile.RefreshCachedComponents();
        }

        /// <summary>按（行 Z、列 X）升序比较，保证行主序编号与布局一致。</summary>
        private static int CompareTileRowThenColumn(DestructibleFloorTile a, DestructibleFloorTile b)
        {
            Vector3 pa = a.transform.localPosition;
            Vector3 pb = b.transform.localPosition;

            if (!Mathf.Approximately(pa.z, pb.z))
            {
                return pa.z.CompareTo(pb.z);
            }

            return pa.x.CompareTo(pb.x);
        }

        /// <summary>统计第一行的方块数（即列数）。</summary>
        private static int CountFirstRowWidth(List<DestructibleFloorTile> ordered)
        {
            if (ordered.Count == 0)
            {
                return 0;
            }

            float rowZ = ordered[0].transform.localPosition.z;
            int width = 0;

            for (int i = 0; i < ordered.Count; i++)
            {
                if (!Mathf.Approximately(ordered[i].transform.localPosition.z, rowZ))
                {
                    break;
                }

                width++;
            }

            return width;
        }

        /// <summary>统计行数（Z 方向上互不相同的行数）。</summary>
        private static int CountRowCount(List<DestructibleFloorTile> ordered)
        {
            if (ordered.Count == 0)
            {
                return 0;
            }

            int rows = 1;
            float rowZ = ordered[0].transform.localPosition.z;

            for (int i = 1; i < ordered.Count; i++)
            {
                float z = ordered[i].transform.localPosition.z;
                if (!Mathf.Approximately(z, rowZ))
                {
                    rows++;
                    rowZ = z;
                }
            }

            return rows;
        }

        /// <summary>清掉上一批方块（重新生成前调用）。</summary>
        private void ClearGeneratedTiles()
        {
            if (_tiles == null)
            {
                return;
            }

            for (int i = 0; i < _tiles.Length; i++)
            {
                DestructibleFloorTile tile = _tiles[i];
                if (tile != null)
                {
                    // 先隐藏再销毁，避免 Destroy 延迟到帧末导致新旧方块重叠显示一帧
                    tile.gameObject.SetActive(false);
                    Destroy(tile.gameObject);
                }
            }

            _tiles = null;
            _eraseBuffer = null;
        }

        #endregion

        #region 擦除接口（联机确定性契约）

        /// <summary>
        /// 按编号擦除单个方块。
        /// </summary>
        /// <param name="tileId">方块编号。</param>
        /// <returns>true = 该方块原本存在且本次被擦除；false = 编号非法或已被擦除。</returns>
        public bool EraseTileById(ushort tileId)
        {
            if (_tiles == null || tileId >= _tiles.Length)
            {
                return false;
            }

            DestructibleFloorTile tile = _tiles[tileId];
            if (tile == null || tile.IsErased)
            {
                return false;
            }

            tile.Erase();
            return true;
        }

        /// <summary>
        /// 擦除水平面（XZ）上以 worldPos 为中心、半径 radius 内的全部方块。
        ///
        /// 零 GC：结果写入调用方传入的 <paramref name="outErasedIds"/>，不分配任何新数组。
        /// 数组容量不足时只会写入前 N 个编号，但**擦除仍会作用于全部命中方块**，
        /// 因此调用方应按 <see cref="TileCount"/> 预分配缓冲，保证联机同步的编号列表完整。
        /// </summary>
        /// <param name="worldPos">擦除中心（世界坐标）。</param>
        /// <param name="radius">擦除半径（米）。</param>
        /// <param name="outErasedIds">输出：被擦除方块的编号列表（可为空）。</param>
        /// <returns>本次实际擦除的方块数量。</returns>
        public void Initialize(float tileSize, Vector2 center, float innerR, float outerR)
        {
            _tileSize = tileSize;
            _tiles = new DestructibleFloorTile[0];
        }

        public void RegisterTile(GameObject tileGo, int id)
        {
            if (tileGo == null) return;
            var tile = tileGo.GetComponent<DestructibleFloorTile>();
            if (tile == null) tile = tileGo.AddComponent<DestructibleFloorTile>();
            tile.Initialize((ushort)id);
            tile.RefreshCachedComponents();
            var list = _tiles != null ? new System.Collections.Generic.List<DestructibleFloorTile>(_tiles) : new System.Collections.Generic.List<DestructibleFloorTile>();
            list.Add(tile);
            _tiles = list.ToArray();
        }

        public int EraseTilesInRadius(Vector3 worldPos, float radius, ushort[] outErasedIds)
        {
            if (_tiles == null || _tiles.Length == 0 || radius <= 0f)
            {
                return 0;
            }

            float sqrRadius = radius * radius;
            int erasedCount = 0;
            int written = 0;

            for (int i = 0; i < _tiles.Length; i++)
            {
                DestructibleFloorTile tile = _tiles[i];
                if (tile == null || tile.IsErased)
                {
                    continue;
                }

                Vector3 position = tile.transform.position;
                float dx = position.x - worldPos.x;
                float dz = position.z - worldPos.z;
                if (dx * dx + dz * dz > sqrRadius)
                {
                    continue;
                }

                tile.Erase();
                erasedCount++;

                if (outErasedIds != null && written < outErasedIds.Length)
                {
                    outErasedIds[written] = tile.TileId;
                    written++;
                }
                else
                {
                    // 缓冲不足：编号列表被截断，联机会不同步 —— 必须让调用方知道（只提示一次）
                    WarnBufferOverflow();
                }
            }

            return erasedCount;
        }

        /// <summary>缓冲不足时提示一次（字符串为常量，调用期不产生 GC）。</summary>
        private void WarnBufferOverflow()
        {
            if (_overflowWarned)
            {
                return;
            }

            _overflowWarned = true;
            Debug.LogError("[DestructibleFloorGrid] 擦除结果缓冲容量不足，编号列表被截断，" +
                           "联机会出现不同步。传入的数组长度应不小于 TileCount（" + TileCount + "）。", this);
        }

        /// <summary>
        /// 擦除水平面（XZ）上以 worldPos 为中心、半径 radius 内的全部方块（便捷重载）。
        /// 结果编号写入内部复用缓冲，调用期零 GC。
        /// </summary>
        /// <param name="worldPos">擦除中心（世界坐标）。</param>
        /// <param name="radius">擦除半径（米）。</param>
        /// <returns>本次实际擦除的方块数量。</returns>
        public int EraseTilesInRadius(Vector3 worldPos, float radius)
        {
            return EraseTilesInRadius(worldPos, radius, _eraseBuffer);
        }

        /// <summary>
        /// 恢复全部方块（回合重置时调用）。
        /// </summary>
        public void ResetAllTiles()
        {
            if (_tiles == null)
            {
                return;
            }

            for (int i = 0; i < _tiles.Length; i++)
            {
                DestructibleFloorTile tile = _tiles[i];
                if (tile != null)
                {
                    tile.Restore();
                }
            }
        }

        /// <summary>
        /// 取指定编号的方块（编号非法时返回 null）。
        /// </summary>
        public DestructibleFloorTile GetTileById(ushort tileId)
        {
            if (_tiles == null || tileId >= _tiles.Length)
            {
                return null;
            }

            return _tiles[tileId];
        }

        #endregion

        #region 网格与材质构建

        /// <summary>
        /// 构建共享的素描方块网格：单位立方体（边长 1，由 Transform 缩放），
        /// 顶面 / 侧面 / 底面分别用色板里的三档纸色，顶点色烘进网格里。
        /// </summary>
        private Mesh BuildTileMesh()
        {
            const float half = 0.5f;

            List<Vector3> vertices = new List<Vector3>(24);
            List<int> triangles = new List<int>(36);
            List<Color32> colors = new List<Color32>(24);

            // 角点：0~3 为背面（-Z），4~7 为正面（+Z）
            Vector3 c0 = new Vector3(-half, -half, -half);
            Vector3 c1 = new Vector3(half, -half, -half);
            Vector3 c2 = new Vector3(half, half, -half);
            Vector3 c3 = new Vector3(-half, half, -half);
            Vector3 c4 = new Vector3(-half, -half, half);
            Vector3 c5 = new Vector3(half, -half, half);
            Vector3 c6 = new Vector3(half, half, half);
            Vector3 c7 = new Vector3(-half, half, half);

            // 六个面：顶点顺序保证三角形法线朝外（与 VoxelWeaponMesher 同一套绕序）
            AddFace(vertices, triangles, colors, SideFaceColor, c5, c6, c7, c4); // +Z
            AddFace(vertices, triangles, colors, SideFaceColor, c0, c3, c2, c1); // -Z
            AddFace(vertices, triangles, colors, SideFaceColor, c1, c2, c6, c5); // +X
            AddFace(vertices, triangles, colors, SideFaceColor, c4, c7, c3, c0); // -X
            AddFace(vertices, triangles, colors, TopFaceColor, c3, c7, c6, c2);  // +Y
            AddFace(vertices, triangles, colors, BottomFaceColor, c1, c5, c4, c0); // -Y

            Mesh mesh = new Mesh();
            mesh.name = "DestructibleFloorTile_Mesh";
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.SetColors(colors);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>追加一个四边形面（a→b→c→d 站在面外侧看为顺时针，法线朝外）。</summary>
        private static void AddFace(List<Vector3> vertices, List<int> triangles, List<Color32> colors, Color32 color,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int baseIndex = vertices.Count;

            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);

            colors.Add(color);
            colors.Add(color);
            colors.Add(color);
            colors.Add(color);

            triangles.Add(baseIndex);
            triangles.Add(baseIndex + 1);
            triangles.Add(baseIndex + 2);
            triangles.Add(baseIndex);
            triangles.Add(baseIndex + 2);
            triangles.Add(baseIndex + 3);
        }

        /// <summary>
        /// 解析共享材质：优先用 Inspector 指定 / 项目顶点色 Shader，
        /// 不可用时退回 URP Lit（并把纸色写进 _BaseColor）。
        /// </summary>
        private Material ResolveMaterial()
        {
            if (_tileMaterial != null)
            {
                return _tileMaterial;
            }

            if (_runtimeMaterial != null)
            {
                return _runtimeMaterial;
            }

            Shader shader = Shader.Find(VertexColorShaderName);
            bool useVertexColor = shader != null;

            if (!useVertexColor)
            {
                // 兜底链：URP/Lit → URP/Unlit → Sprites/Default（保证不会 new Material(null)）
                shader = SafeMaterialFactory.FindShader(
                    LitShaderName,
                    SafeMaterialFactory.UnlitShaderName,
                    SafeMaterialFactory.SpriteShaderName);
            }

            if (shader == null)
            {
                Debug.LogWarning("[DestructibleFloorGrid] 找不到可用 Shader，方块将使用默认材质显示。", this);
                return null;
            }

            _runtimeMaterial = new Material(shader);
            _runtimeMaterial.name = "DestructibleFloorTile_Material";

            if (useVertexColor)
            {
                _runtimeMaterial.enableInstancing = true;
            }
            else
            {
                Color baseColor = ToLinear(SideFaceColor);
                if (_runtimeMaterial.HasProperty("_BaseColor"))
                {
                    _runtimeMaterial.SetColor("_BaseColor", baseColor);
                }

                if (_runtimeMaterial.HasProperty("_Color"))
                {
                    _runtimeMaterial.SetColor("_Color", baseColor);
                }
            }

            return _runtimeMaterial;
        }

        #endregion

        #region 颜色工具

        /// <summary>把 #RRGGBB 解析成 Color32（解析失败退化为不透明白）。</summary>
        private static Color32 ParseHexColor(string hex)
        {
            if (string.IsNullOrEmpty(hex))
            {
                return new Color32(255, 255, 255, 255);
            }

            string value = hex.StartsWith("#") ? hex.Substring(1) : hex;
            if (value.Length != 6)
            {
                return new Color32(255, 255, 255, 255);
            }

            try
            {
                byte r = System.Convert.ToByte(value.Substring(0, 2), 16);
                byte g = System.Convert.ToByte(value.Substring(2, 2), 16);
                byte b = System.Convert.ToByte(value.Substring(4, 2), 16);
                return new Color32(r, g, b, 255);
            }
            catch (System.Exception)
            {
                return new Color32(255, 255, 255, 255);
            }
        }

        /// <summary>sRGB → 线性空间（Linear 色彩空间下写进材质才不会被冲淡）。</summary>
        private static Color ToLinear(Color32 color)
        {
            Color linear = new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f);

            if (QualitySettings.activeColorSpace != ColorSpace.Linear)
            {
                return linear;
            }

            return new Color(SrgbToLinear(linear.r), SrgbToLinear(linear.g), SrgbToLinear(linear.b), linear.a);
        }

        private static float SrgbToLinear(float value)
        {
            if (value <= 0.04045f)
            {
                return value / 12.92f;
            }

            return Mathf.Pow((value + 0.055f) / 1.055f, 2.4f);
        }

        #endregion
    }
}
