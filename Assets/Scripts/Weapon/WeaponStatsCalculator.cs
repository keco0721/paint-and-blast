using UnityEngine;
using PaintBlast.Canvas;
using PaintBlast.Config;

namespace PaintBlast.Weapon
{
    /// <summary>
    /// 武器属性计算结果。
    ///
    /// 字段为 public 字段（不用属性），与项目内其它配置数据类保持一致。
    /// 计算口径唯一来源：docs/specs/02_NetworkSync.md §1.6，
    /// 所有系数取自 PaintsConfig.json 的 globalFormulas，C# 内不写死任何数值。
    /// </summary>
    [System.Serializable]
    public struct WeaponStats
    {
        /// <summary>N：有效像素总数（决定伤害、后坐力、移速惩罚、射速惩罚）。</summary>
        public int ValidPixelCount;

        /// <summary>L：枪管长度 = 最右非空列 - 握把列（决定散布、射程）。</summary>
        public int BarrelLength;

        /// <summary>枪口 3D 发射点（武器本地坐标，握把点为原点，+X 为枪口方向）。</summary>
        public Vector3 MuzzleLocalPos;

        /// <summary>握把到枪口之间最细处的连续列高（决定结构耐久度）。</summary>
        public int MinNeckWidth;

        /// <summary>最细处所在的列（断裂面）；无有效像素时为 -1。</summary>
        public int BreakColumnX;

        /// <summary>是否易断：最细处 ≤ fragileNeckThreshold 且枪管长度 > fragileLengthThreshold。</summary>
        public bool IsFragile;

        /// <summary>耐久：易断武器为 fragileBreakShots 发；否则按像素数给一个打不断的厚值。</summary>
        public int MaxDurability;

        /// <summary>主颜料 ID（占比最高者，决定子弹类型）。</summary>
        public byte DominantPaintId;

        /// <summary>单发伤害。</summary>
        public float Damage;

        /// <summary>后坐力（力）。</summary>
        public float RecoilForce;

        /// <summary>射击间隔（秒）。</summary>
        public float FireInterval;

        /// <summary>射速（发/秒）。</summary>
        public float FireRatePerSecond;

        /// <summary>子弹散布（度）。枪管越长散布越小。</summary>
        public float SpreadDegrees;

        /// <summary>移速倍率。下限 minMoveSpeedMultiplier（0.35），保证玩家不会被自己的枪锁死。</summary>
        public float MoveSpeedMultiplier;

        /// <summary>弹丸初速（米/秒）。</summary>
        public float ProjectileSpeed;

        /// <summary>有效射程（米）。</summary>
        public float RangeMeters;

        // ============ ★ 配件系统扩展字段 ============
        /// <summary>单发弹丸数：默认 1，鸭嘴喷嘴为 5。</summary>
        public int PelletCount;

        /// <summary>最大反弹次数：默认 0，弹跳塞为 2。</summary>
        public int MaxBounces;

        /// <summary>反向后坐力倍率（火箭跳喷口时 1.8f，影响玩家被崩飞的力度）。</summary>
        public float SelfRecoilMultiplier;
    }

    /// <summary>
    /// 形状 → 武器属性计算器（纯静态、纯确定性）。
    ///
    /// 输入是 32×32 画作（byte[1024]），输出是一份 <see cref="WeaponStats"/>。
    /// 全部系数来自 PaintsConfig.json，函数内部不出现魔数，
    /// 且不调用 UnityEngine.Random —— 联机时各端必须算出完全一致的数值。
    ///
    /// 形状语义：
    /// - 像素越多 → 伤害越高、后坐力越猛、走得越慢（移速下限 35%）；
    /// - 枪管越长 → 散布越小；
    /// - 占比最多的颜料 → 主颜料，决定子弹类型；
    /// - 握把到枪口之间最细的那一列 → 潜在断裂面。
    ///
    /// 性能：全程零分配（颜料计数与列高用静态预分配缓冲），可在开火后重算时安全调用。
    /// </summary>
    public static class WeaponStatsCalculator
    {
        // 预分配缓冲：颜料计数（0~6）与列高（0~31），避免每次重算产生垃圾
        private static readonly int[] _paintCount = new int[PaintsConfig.MaxPaintId + 1];
        private static readonly int[] _columnHeight = new int[PaintCanvasData.GridSize];

        /// <summary>最近一次计算的武器属性快照，供 WeaponLoadoutController 读取 MoveSpeedMultiplier。</summary>
        public static WeaponStats LatestWeaponStats { get; private set; }

        /// <summary>
        /// 依据画作像素计算武器属性。
        /// </summary>
        /// <param name="pixels">长度 1024 的画作像素（0 = 空，1~6 = 颜料 ID）。</param>
        /// <param name="config">颜料配置（globalFormulas 提供全部系数）。</param>
        /// <returns>武器属性；入参非法或画布为空时返回一份全零的安全结果，不抛异常。</returns>
        public static WeaponStats Calculate(byte[] pixels, PaintsConfig config)
        {
            WeaponStats stats = new WeaponStats();
            stats.BreakColumnX = -1;
            stats.MuzzleLocalPos = Vector3.zero;
            stats.DominantPaintId = 0;
            stats.MoveSpeedMultiplier = 1f; // 中性默认：空/非法画布不惩罚移速，不会把玩家钉在原地

            if (pixels == null || config == null || config.globalFormulas == null)
            {
                Debug.LogError("[WeaponStatsCalculator] 像素或颜料配置为空，返回默认属性。");
                return stats;
            }

            if (pixels.Length != PaintCanvasData.PixelCount)
            {
                Debug.LogError("[WeaponStatsCalculator] 像素数组长度应为 " + PaintCanvasData.PixelCount
                               + "，实际 " + pixels.Length + "，返回默认属性。");
                return stats;
            }

            GlobalFormulas g = config.globalFormulas;

            // ---------- 1. 有效像素数 / 最右非空列 / 各颜料计数 ----------
            System.Array.Clear(_paintCount, 0, _paintCount.Length);

            int total = 0;
            int maxX = -1;

            for (int y = 0; y < PaintCanvasData.GridSize; y++)
            {
                int rowBase = y * PaintCanvasData.GridSize;
                for (int x = 0; x < PaintCanvasData.GridSize; x++)
                {
                    byte paintId = pixels[rowBase + x];
                    if (paintId == 0)
                    {
                        continue;
                    }

                    total++;
                    if (paintId <= PaintsConfig.MaxPaintId)
                    {
                        _paintCount[paintId]++;
                    }

                    if (x > maxX)
                    {
                        maxX = x;
                    }
                }
            }

            stats.ValidPixelCount = total;
            if (total == 0)
            {
                // 空画布：保持默认值（全零伤害 / 1 倍移速 / 不脆弱）
                return stats;
            }

            int handleX = PaintCanvasData.HandleOrigin.x;
            int handleY = PaintCanvasData.HandleOrigin.y;

            // ---------- 2. 枪管长度 ----------
            int barrelLength = Mathf.Max(1, maxX - handleX);
            stats.BarrelLength = barrelLength;

            // ---------- 3. 枪口 3D 发射点 ----------
            // 最右列非空像素的平均行 → 枪口高度；X 取该列右边缘（子弹出膛点）
            int muzzleSumY = 0;
            int muzzleCount = 0;
            for (int y = 0; y < PaintCanvasData.GridSize; y++)
            {
                if (pixels[y * PaintCanvasData.GridSize + maxX] != 0)
                {
                    muzzleSumY += y;
                    muzzleCount++;
                }
            }

            float averageY = muzzleCount > 0
                ? (float)muzzleSumY / muzzleCount
                : (float)handleY;

            float voxelSize = g.voxelSize;
            stats.MuzzleLocalPos = new Vector3(
                (maxX - handleX + 1) * voxelSize,
                (averageY - handleY + 0.5f) * voxelSize,
                0f);

            // ---------- 4. 最细颈宽与断裂列 ----------
            int minNeckWidth = int.MaxValue;
            int breakColumnX = -1;

            for (int x = handleX; x <= maxX; x++)
            {
                int run = 0;
                int best = 0;

                for (int y = 0; y < PaintCanvasData.GridSize; y++)
                {
                    if (pixels[y * PaintCanvasData.GridSize + x] != 0)
                    {
                        run++;
                        if (run > best)
                        {
                            best = run;
                        }
                    }
                    else
                    {
                        run = 0;
                    }
                }

                _columnHeight[x] = best;

                // 相同最细值时取最靠左的一列（握把方向先断），保证全端判定一致
                if (best < minNeckWidth)
                {
                    minNeckWidth = best;
                    breakColumnX = x;
                }
            }

            if (minNeckWidth == int.MaxValue)
            {
                minNeckWidth = 0;
            }

            stats.MinNeckWidth = minNeckWidth;

            if (breakColumnX >= 0 && breakColumnX <= handleX && maxX > handleX)
            {
                // 断裂面至少要让握把列留在左手边，否则断裂后玩家手里什么都不剩
                breakColumnX = handleX + 1;
            }

            stats.BreakColumnX = breakColumnX;

            // ---------- 5. 主颜料（并列时取编号小者，保证确定性） ----------
            int dominantPaintId = 0;
            int dominantCount = -1;
            for (int id = 1; id <= PaintsConfig.MaxPaintId; id++)
            {
                if (_paintCount[id] > dominantCount)
                {
                    dominantCount = _paintCount[id];
                    dominantPaintId = id;
                }
            }

            stats.DominantPaintId = (byte)dominantPaintId;

            PaintDef paint = dominantPaintId > 0 ? config.GetPaintById((byte)dominantPaintId) : null;

            // 无主颜料时退化为中性系数（1 倍），保证数值仍然合法
            float damageMultiplier = paint != null ? paint.damageMultiplier : 1f;
            float recoilMultiplier = paint != null ? paint.recoilMultiplier : 1f;
            float fireRateMultiplier = paint != null ? paint.fireRateMultiplier : 1f;
            float paintProjectileSpeed = paint != null ? paint.projectileSpeed : 0f;

            // ---------- 6. 武器属性 ----------
            float n = total;

            // 像素越多伤害越高（幂律），满画布也不会一击秒杀
            stats.Damage = Mathf.Clamp(
                g.baseDamagePerPixel * Mathf.Pow(n, g.damagePixelExponent) * damageMultiplier,
                0f, g.maxDamagePerShot);

            stats.FireRatePerSecond = Mathf.Clamp(
                g.baseFireRatePerSecond * fireRateMultiplier - g.fireRatePerPixelPenalty * n,
                g.minFireRatePerSecond, 999f);

            stats.FireInterval = stats.FireRatePerSecond > 0f ? 1f / stats.FireRatePerSecond : 0f;

            stats.RecoilForce = Mathf.Clamp(
                g.recoilPerPixel * n * recoilMultiplier,
                0f, g.maxRecoilForce);

            // 走得越慢，但下限 35%，玩家不会被自己的画枪锁死在原地
            stats.MoveSpeedMultiplier = Mathf.Clamp(
                1f - g.moveSpeedPenaltyPerPixel * n,
                g.minMoveSpeedMultiplier, 1f);

            // 枪管越长散布越小
            stats.SpreadDegrees = Mathf.Clamp(
                g.baseSpreadDegrees + g.spreadPerPixel * n - g.lengthSpreadReduction * barrelLength,
                g.minSpreadDegrees, g.maxSpreadDegrees);

            stats.RangeMeters = Mathf.Clamp(
                g.minRangeMeters + g.rangePerPixel * n + g.rangePerColumn * barrelLength,
                g.minRangeMeters, g.maxRangeMeters);

            stats.ProjectileSpeed = Mathf.Clamp(
                paintProjectileSpeed + g.muzzleSpeedPerPixel * n,
                g.minMuzzleSpeed, g.maxMuzzleSpeed);

            // ---------- 7. 易断判定与耐久 ----------
            bool isFragile = stats.MinNeckWidth <= g.fragileNeckThreshold
                             && barrelLength > g.fragileLengthThreshold;

            stats.IsFragile = isFragile;
            stats.MaxDurability = isFragile
                ? g.fragileBreakShots
                : Mathf.Clamp(
                    Mathf.RoundToInt(g.baseDurability + g.durabilityPerPixel * n),
                    1, Mathf.RoundToInt(g.maxDurability));

            // ---------- 8. 配件乘算（枪口 + 底部握把，统一顺序） ----------
            stats.PelletCount = WeaponAttachments.GetPelletCount(WeaponAttachments.CurrentMuzzle);
            stats.MaxBounces = WeaponAttachments.GetMaxBounces(WeaponAttachments.CurrentMuzzle);
            stats.SelfRecoilMultiplier = WeaponAttachments.GetSelfRecoilMul(WeaponAttachments.CurrentUnder);

            stats.Damage *= WeaponAttachments.GetDamageMul(WeaponAttachments.CurrentMuzzle);
            stats.SpreadDegrees *= WeaponAttachments.GetSpreadMul(WeaponAttachments.CurrentMuzzle);
            stats.ProjectileSpeed *= WeaponAttachments.GetProjectileSpeedMul(WeaponAttachments.CurrentMuzzle);
            stats.RecoilForce *= WeaponAttachments.GetRecoilMul(WeaponAttachments.CurrentUnder);

            stats.IsFragile = WeaponAttachments.OverrideIsFragile(WeaponAttachments.CurrentUnder, stats.IsFragile);
            stats.MaxDurability = Mathf.RoundToInt(stats.MaxDurability * WeaponAttachments.GetMaxDurabilityMul(WeaponAttachments.CurrentUnder));

            LatestWeaponStats = stats;
            return stats;
        }
    }
}
