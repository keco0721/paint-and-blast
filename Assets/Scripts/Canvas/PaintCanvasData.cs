using UnityEngine;

namespace PaintBlast.Canvas
{
    public enum BrushTool
    {
        Square,
        Circle,
        Line,
        BucketFill,
    }

    public class PaintCanvasData
    {
        /// <summary>
        /// 32×32 画布。架构契约（docs/Architecture.md）：联机统一传输 byte[1024] = 32×32。
        /// 15 秒画不完 64×64，32×32 让随手涂鸦也能画出有积木喜剧感的 3D 武器。
        /// </summary>
        public const int GridSize = 32;
        public const int PixelCount = GridSize * GridSize;

        /// <summary>握把位置（手握点），同时是连通域过滤的参考原点。</summary>
        public static readonly Vector2Int HandleOrigin = new Vector2Int(8, 8);

        /// <summary>握把点在 Pixels 数组中的索引。</summary>
        public static readonly int HandleIndex = HandleOrigin.y * GridSize + HandleOrigin.x;

        /// <summary>兜底图案：横向小木棍（x = 6..16，y = 8，炭黑 5 号颜料）。</summary>
        public static readonly byte[] FallbackStickPixels = BuildFallbackStick();

        /// <summary>画板像素。0 = 空，1~6 = 颜料 ID。</summary>
        public byte[] Pixels = new byte[PixelCount];

        // 预分配，BFS 时零 GC
        private readonly bool[] _visited = new bool[PixelCount];
        private readonly int[] _queue = new int[PixelCount];
        private int _lastFoundIndex = -1;

        public int Width { get { return GridSize; } }
        public int Height { get { return GridSize; } }

        #region 基础读写

        public bool IsInside(int x, int y)
        {
            return x >= 0 && x < GridSize && y >= 0 && y < GridSize;
        }

        public byte GetPixel(int x, int y)
        {
            if (!IsInside(x, y))
            {
                return 0;
            }

            return Pixels[y * GridSize + x];
        }

        public void SetPixel(int x, int y, byte paintId)
        {
            if (!IsInside(x, y))
            {
                return;
            }

            Pixels[y * GridSize + x] = paintId;
        }

        /// <summary>非空格子数量。</summary>
        public int CountPixels()
        {
            int count = 0;
            for (int i = 0; i < PixelCount; i++)
            {
                if (Pixels[i] != 0)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>深拷贝一份画板数据。</summary>
        public byte[] ClonePixels()
        {
            byte[] copy = new byte[PixelCount];
            System.Array.Copy(Pixels, copy, PixelCount);
            return copy;
        }

        /// <summary>用外部数据（网络同步下来的画作）覆盖当前画板。</summary>
        public bool LoadPixels(byte[] source)
        {
            if (source == null || source.Length != PixelCount)
            {
                return false;
            }

            System.Array.Copy(source, Pixels, PixelCount);
            return true;
        }

        public void Clear()
        {
            for (int i = 0; i < PixelCount; i++)
            {
                Pixels[i] = 0;
            }
        }

        #endregion

        #region 绘制

        /// <summary>
        /// 画笔涂色。brushSize = 1 / 2 / 3（笔刷边长，像素数）。
        /// paintId 传 0 即橡皮擦（擦除该格）。
        /// </summary>
        public void PaintBrush(int cx, int cy, byte paintId, int brushSize)
        {
            if (brushSize < 1)
            {
                brushSize = 1;
            }

            int offset = -((brushSize - 1) / 2);
            for (int dy = 0; dy < brushSize; dy++)
            {
                for (int dx = 0; dx < brushSize; dx++)
                {
                    SetPixel(cx + offset + dx, cy + offset + dy, paintId);
                }
            }
        }

        /// <summary>橡皮擦：擦除笔刷覆盖的格子。</summary>
        public void EraseBrush(int cx, int cy, int brushSize)
        {
            PaintBrush(cx, cy, 0, brushSize);
        }

        /// <summary>
        /// 两点连线（Bresenham），防止鼠标划太快断笔。
        /// paintId 传 0 即擦除连线。
        /// </summary>
        public void DrawLine(int x0, int y0, int x1, int y1, byte paintId, int brushSize)
        {
            int dx = Mathf.Abs(x1 - x0);
            int dy = Mathf.Abs(y1 - y0);
            int stepX = x0 < x1 ? 1 : -1;
            int stepY = y0 < y1 ? 1 : -1;
            int err = dx - dy;

            while (true)
            {
                PaintBrush(x0, y0, paintId, brushSize);

                if (x0 == x1 && y0 == y1)
                {
                    break;
                }

                int err2 = err * 2;
                if (err2 > -dy)
                {
                    err -= dy;
                    x0 += stepX;
                }

                if (err2 < dx)
                {
                    err += dx;
                    y0 += stepY;
                }
            }
        }

        #endregion

        #region 连通域过滤与小木棍兜底

        /// <summary>
        /// 玩家确认画完时的收尾处理：
        /// 1. 以握把点（或离握把最近的非空像素）为种子做四连通 BFS，
        ///    只保留与主体相连的像素，删掉浮在空中的孤立点；
        /// 2. 若剩余有效像素 &lt; minValidPixels，则清空并生成一根小木棍兜底。
        /// 返回处理后的画板像素（长度为 1024）。
        /// </summary>
        public byte[] FilterConnectedAndFallback(int minValidPixels)
        {
            int seedIndex = FindSeedIndex();
            if (seedIndex >= 0)
            {
                KeepConnectedComponent(seedIndex);
            }

            if (CountPixels() < minValidPixels)
            {
                Clear();
                System.Array.Copy(FallbackStickPixels, Pixels, PixelCount);
            }

            return Pixels;
        }

        /// <summary>生成一份独立的小木棍兜底像素数组。</summary>
        public static byte[] GetFallbackStickCopy()
        {
            byte[] copy = new byte[PixelCount];
            System.Array.Copy(FallbackStickPixels, copy, PixelCount);
            return copy;
        }

        /// <summary>
        /// BFS 种子：握把点本身若有像素则用它；
        /// 否则按螺旋（切比雪夫环）向外找离握把最近的非空像素。找不到返回 -1。
        /// </summary>
        private int FindSeedIndex()
        {
            if (Pixels[HandleIndex] != 0)
            {
                return HandleIndex;
            }

            int hx = HandleOrigin.x;
            int hy = HandleOrigin.y;

            for (int radius = 1; radius < GridSize; radius++)
            {
                // 环的上边与下边
                for (int x = hx - radius; x <= hx + radius; x++)
                {
                    if (TryFindPixel(x, hy - radius) || TryFindPixel(x, hy + radius))
                    {
                        return _lastFoundIndex;
                    }
                }

                // 环的左边与右边（不含四个角，避免重复）
                for (int y = hy - radius + 1; y <= hy + radius - 1; y++)
                {
                    if (TryFindPixel(hx - radius, y) || TryFindPixel(hx + radius, y))
                    {
                        return _lastFoundIndex;
                    }
                }
            }

            return -1;
        }

        private bool TryFindPixel(int x, int y)
        {
            if (!IsInside(x, y))
            {
                return false;
            }

            int index = y * GridSize + x;
            if (Pixels[index] == 0)
            {
                return false;
            }

            _lastFoundIndex = index;
            return true;
        }

        /// <summary>四连通 BFS：只保留与种子相连的像素，其余非空像素置 0。</summary>
        private void KeepConnectedComponent(int seedIndex)
        {
            System.Array.Clear(_visited, 0, PixelCount);

            int head = 0;
            int tail = 0;
            _queue[tail++] = seedIndex;
            _visited[seedIndex] = true;

            while (head < tail)
            {
                int index = _queue[head++];
                int x = index % GridSize;
                int y = index / GridSize;

                TryVisit(x + 1, y, ref tail);
                TryVisit(x - 1, y, ref tail);
                TryVisit(x, y + 1, ref tail);
                TryVisit(x, y - 1, ref tail);
            }

            for (int i = 0; i < PixelCount; i++)
            {
                if (!_visited[i])
                {
                    Pixels[i] = 0;
                }
            }
        }

        private void TryVisit(int x, int y, ref int tail)
        {
            if (!IsInside(x, y))
            {
                return;
            }

            int index = y * GridSize + x;
            if (_visited[index] || Pixels[index] == 0)
            {
                return;
            }

            _visited[index] = true;
            _queue[tail++] = index;
        }

        /// <summary>兜底图案：横向小木棍（宽度 12 格、厚度 2 格，5 号炭黑颜料）。</summary>
        private static byte[] BuildFallbackStick()
        {
            byte[] stick = new byte[PixelCount];
            const byte stickPaintId = 5;
            int halfW = 6;
            for (int dy = 0; dy < 2; dy++)
            {
                int y = HandleOrigin.y - dy;
                for (int x = HandleOrigin.x - halfW; x <= HandleOrigin.x + halfW; x++)
                {
                    if (x >= 0 && x < GridSize && y >= 0 && y < GridSize)
                    {
                        stick[y * GridSize + x] = stickPaintId;
                    }
                }
            }

            return stick;
        }

        #endregion

        #region 扩展笔刷

        /// <summary>圆形实心笔刷（半径以像素格为单位，欧几里得距离 ≤ radius）。</summary>
        public void PaintCircle(int cx, int cy, byte paintId, int radius)
        {
            if (radius < 1) { radius = 1; }
            int r2 = radius * radius;
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (dx * dx + dy * dy <= r2)
                    {
                        SetPixel(cx + dx, cy + dy, paintId);
                    }
                }
            }
        }

        /// <summary>油漆桶四连通填充：把 (x,y) 所在同色区域整体替换为 paintId。</summary>
        public void BucketFill(int x, int y, byte paintId)
        {
            if (!IsInside(x, y)) { return; }
            byte target = Pixels[y * GridSize + x];
            if (target == paintId) { return; }

            System.Array.Clear(_visited, 0, PixelCount);
            int head = 0;
            int tail = 0;
            int startIndex = y * GridSize + x;
            _queue[tail++] = startIndex;
            _visited[startIndex] = true;

            while (head < tail)
            {
                int index = _queue[head++];
                Pixels[index] = paintId;
                int px = index % GridSize;
                int py = index / GridSize;
                TryBucketVisit(px + 1, py, target, ref tail);
                TryBucketVisit(px - 1, py, target, ref tail);
                TryBucketVisit(px, py + 1, target, ref tail);
                TryBucketVisit(px, py - 1, target, ref tail);
            }
        }

        private void TryBucketVisit(int x, int y, byte target, ref int tail)
        {
            if (!IsInside(x, y)) { return; }
            int index = y * GridSize + x;
            if (_visited[index] || Pixels[index] != target) { return; }
            _visited[index] = true;
            _queue[tail++] = index;
        }

        #endregion

        #region 蓝图加载

        /// <summary>
        /// 载入 5 套内置枪械蓝图（0~4）。每次 Clear 后重绘，全部以 HandleOrigin(16,16) 为握把基准。
        /// 蓝图 ID：
        /// 0 突击步枪 / 1 重型爆裂炮 / 2 精准长狙 / 3 弹跳冲锋枪 / 4 腐蚀霰弹枪。
        /// </summary>
        public void LoadBlueprint(int blueprintId)
        {
            Clear();
            switch (blueprintId)
            {
                case 0: BuildAssaultRifle(); break;
                case 1: BuildHeavyCannon(); break;
                case 2: BuildPrecisionSniper(); break;
                case 3: BuildBounceSMG(); break;
                case 4: BuildCorrosionShotgun(); break;
                default: BuildAssaultRifle(); break;
            }
        }

        // 内部辅助：绘制水平/垂直实心矩形（闭区间端点）
        private void FillRect(int x0, int y0, int x1, int y1, byte paintId)
        {
            int ax = x0 < x1 ? x0 : x1;
            int bx = x0 < x1 ? x1 : x0;
            int ay = y0 < y1 ? y0 : y1;
            int by = y0 < y1 ? y1 : y0;
            for (int y = ay; y <= by; y++)
                for (int x = ax; x <= bx; x++)
                    SetPixel(x, y, paintId);
        }

        // 0 突击步枪：朱红机身 + 炭黑枪管/握把/弹匣（32×32 画布，HandleOrigin=(8,8)）
        private void BuildAssaultRifle()
        {
            const byte RED = 1, BLK = 5;
            int hx = HandleOrigin.x, hy = HandleOrigin.y; // (8,8)

            // 握把：炭黑，向下
            FillRect(hx - 2, hy - 4, hx + 1, hy - 1, BLK);
            // 弹匣：炭黑，机匣下挂
            FillRect(hx - 3, hy - 5, hx + 0, hy - 3, BLK);
            // 主体机匣：朱红，横向延伸
            FillRect(hx - 6, hy - 2, hx + 7, hy + 2, RED);
            // 枪管：炭细管，向前延伸 14 格
            FillRect(hx + 7, hy - 0, hx + 21, hy + 0, BLK);
            // 枪托：朱红，向后（修正原 hx-10 → x=-2 越界问题，改为 hx-7）
            FillRect(hx - 7, hy - 1, hx - 4, hy + 1, RED);
            // 瞄具：炭黑小方块
            FillRect(hx - 1, hy + 3, hx + 2, hy + 4, BLK);
        }

        // 1 重型爆裂炮：朱红粗炮管 + 炭黑支架（32×32 画布）
        private void BuildHeavyCannon()
        {
            const byte RED = 1, BLK = 5;
            int hx = HandleOrigin.x, hy = HandleOrigin.y; // (8,8)

            // 支架/握把：炭黑
            FillRect(hx - 2, hy - 4, hx + 2, hy - 1, BLK);
            // 炮管主体：朱红粗管（5 格厚）
            FillRect(hx + 2, hy - 2, hx + 18, hy + 2, RED);
            // 炮口加强环：炭黑
            FillRect(hx + 18, hy - 3, hx + 20, hy + 3, BLK);
            // 后部配重：炭黑
            FillRect(hx - 5, hy - 2, hx + 1, hy + 2, BLK);
            // 顶面散热条
            FillRect(hx + 4, hy + 3, hx + 16, hy + 3, RED);
        }

        // 2 精准长狙：钴蓝细长枪管 + 瞄准镜（32×32 画布）
        private void BuildPrecisionSniper()
        {
            const byte BLU = 2, BLK = 5;
            int hx = HandleOrigin.x, hy = HandleOrigin.y; // (8,8)

            // 握把：炭黑
            FillRect(hx - 2, hy - 4, hx + 1, hy - 1, BLK);
            // 机匣：钴蓝小方块
            FillRect(hx - 1, hy - 1, hx + 3, hy + 2, BLU);
            // 超长细枪管（单格宽！）— 极细长，断枪神器
            // 修正原 hx+27 → x=35 越界问题，改为 hx+22（x: 11~30，合法），
            // 脚架 FillRect(hx+6~7, hy-3) 仍在枪管下方 x=14~15 处，枪身与脚架连通
            FillRect(hx + 3, hy - 0, hx + 22, hy + 0, BLU);
            // 瞄准镜：炭黑，置于机匣上方
            FillRect(hx + 1, hy + 3, hx + 5, hy + 5, BLK);
            // 镜身钴蓝镶条
            FillRect(hx + 2, hy + 4, hx + 4, hy + 4, BLU);
            // 枪托
            FillRect(hx - 8, hy - 0, hx - 1, hy + 2, BLU);
            // 脚架：细炭黑线
            FillRect(hx + 6, hy - 3, hx + 7, hy - 3, BLK);
            FillRect(hx + 6, hy - 5, hx + 6, hy - 4, BLK);
        }

        // 3 弹跳冲锋枪：明黄紧凑机身 + 短管（32×32 画布）
        private void BuildBounceSMG()
        {
            const byte YEL = 3, BLK = 5;
            int hx = HandleOrigin.x, hy = HandleOrigin.y; // (8,8)

            // 紧凑机身：明黄
            FillRect(hx - 4, hy - 2, hx + 4, hy + 2, YEL);
            // 握把：炭黑
            FillRect(hx - 2, hy - 4, hx + 1, hy - 1, BLK);
            // 短管
            FillRect(hx + 4, hy - 0, hx + 14, hy + 0, YEL);
            // 弹匣
            FillRect(hx - 3, hy - 5, hx + 0, hy - 3, BLK);
            // 小型枪托
            FillRect(hx - 7, hy - 0, hx - 5, hy + 1, YEL);
        }

        // 4 腐蚀霰弹枪：翠绿宽口喇叭枪管（32×32 画布）
        private void BuildCorrosionShotgun()
        {
            const byte GRN = 4, BLK = 5;
            int hx = HandleOrigin.x, hy = HandleOrigin.y; // (8,8)

            // 握把：炭黑
            FillRect(hx - 2, hy - 4, hx + 1, hy - 1, BLK);
            // 机匣：翠绿
            FillRect(hx - 3, hy - 1, hx + 4, hy + 2, GRN);
            // 喇叭枪管：从窄到宽
            FillRect(hx + 4, hy - 0, hx + 10, hy + 0, GRN);
            FillRect(hx + 10, hy - 1, hx + 14, hy + 1, GRN);
            FillRect(hx + 14, hy - 2, hx + 18, hy + 2, GRN);
            FillRect(hx + 18, hy - 3, hx + 22, hy + 3, GRN);
            // 喇叭口黑边
            FillRect(hx + 22, hy - 3, hx + 23, hy + 3, BLK);
            // 枪托
            FillRect(hx - 7, hy - 0, hx - 4, hy + 1, GRN);
        }

        #endregion
    }
}
