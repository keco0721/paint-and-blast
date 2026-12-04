using UnityEngine;

namespace PaintBlast.Weapon
{
    /// <summary>
    /// 手绘武器配件系统（枪口 + 底部握把）：
    /// - 枚举定义（无 GC，纯值类型）
    /// - PlayerPrefs 持久化（键名稳定，WebGL/PC 通用）
    /// - 属性乘算辅助方法（给 WeaponStatsCalculator 调用）
    /// </summary>
    public enum MuzzleAttachment
    {
        None = 0,
        DuckbillShotgun = 1,   // 鸭嘴扩散喷嘴：5 发扇形霰弹，单颗伤害 ×0.35，散布扩大
        RicochetCap = 2,       // 弹跳橡胶塞：子弹碰墙/地板可反弹 2 次，初速 ×1.12
        SpongeSuppressor = 3   // 海绵精准管：散布 ×0.45，初速 ×1.25
    }

    public enum UnderbarrelAttachment
    {
        None = 0,
        ReinforcedSplint = 1,  // 骨架加固夹板：消除 IsFragile 易断惩罚，MaxDurability ×3
        SpringGrip = 2,        // 弹簧减震握把：RecoilForce ×0.45，连射极稳
        MiniThruster = 3       // 火箭跳反推喷口：反向后坐力 ×1.8，向下开火可起飞
    }

    /// <summary>配件状态运行时容器（静态字段 PlayerPrefs 持久化，零 GC 读取）。</summary>
    public static class WeaponAttachments
    {
        private const string PrefsKey_Muzzle = "PB_Attach_Muzzle";
        private const string PrefsKey_Under  = "PB_Attach_Under";

        // 运行时缓存（避免每帧 Read PlayerPrefs）
        private static MuzzleAttachment _muzzle = MuzzleAttachment.None;
        private static UnderbarrelAttachment _under = UnderbarrelAttachment.None;
        private static bool _loaded;

        /// <summary>静态构造：首次访问时从 PlayerPrefs 读一次，零 GC。</summary>
        static WeaponAttachments() { Reload(); }

        public static void Reload()
        {
            _muzzle = (MuzzleAttachment)PlayerPrefs.GetInt(PrefsKey_Muzzle, (int)MuzzleAttachment.None);
            _under  = (UnderbarrelAttachment)PlayerPrefs.GetInt(PrefsKey_Under,  (int)UnderbarrelAttachment.None);
            _loaded = true;
        }

        public static MuzzleAttachment CurrentMuzzle { get { if (!_loaded) Reload(); return _muzzle; } }
        public static UnderbarrelAttachment CurrentUnder { get { if (!_loaded) Reload(); return _under; } }

        public static void SetMuzzle(MuzzleAttachment a)
        {
            _muzzle = a;
            PlayerPrefs.SetInt(PrefsKey_Muzzle, (int)a);
        }

        public static void SetUnder(UnderbarrelAttachment a)
        {
            _under = a;
            PlayerPrefs.SetInt(PrefsKey_Under, (int)a);
        }

        public static void Save() { PlayerPrefs.Save(); }

        // ============ 配件效果名称/描述（UI 用） ============

        public static string DisplayName(MuzzleAttachment a)
        {
            switch (a)
            {
                case MuzzleAttachment.DuckbillShotgun: return "鸭嘴扩散喷嘴";
                case MuzzleAttachment.RicochetCap:     return "弹跳橡胶塞";
                case MuzzleAttachment.SpongeSuppressor: return "海绵精准管";
                default: return "标准枪口";
            }
        }

        public static string DisplayName(UnderbarrelAttachment a)
        {
            switch (a)
            {
                case UnderbarrelAttachment.ReinforcedSplint: return "骨架加固夹板";
                case UnderbarrelAttachment.SpringGrip:       return "弹簧减震握把";
                case UnderbarrelAttachment.MiniThruster:    return "火箭跳反推喷口";
                default: return "无配件";
            }
        }

        public static string Tooltip(MuzzleAttachment a)
        {
            switch (a)
            {
                case MuzzleAttachment.DuckbillShotgun:  return "5 发扇形霰弹，单发 ×0.35 伤害";
                case MuzzleAttachment.RicochetCap:      return "碰墙/地板反弹 2 次，初速 +12%";
                case MuzzleAttachment.SpongeSuppressor: return "散布 ×0.45，初速 +25%";
                default: return "标准枪口，无额外效果";
            }
        }

        public static string Tooltip(UnderbarrelAttachment a)
        {
            switch (a)
            {
                case UnderbarrelAttachment.ReinforcedSplint: return "消除易断，耐久 ×3";
                case UnderbarrelAttachment.SpringGrip:       return "后坐力 ×0.45";
                case UnderbarrelAttachment.MiniThruster:     return "反向后坐力 ×1.8";
                default: return "无配件";
            }
        }

        // ============ 属性乘算（WeaponStatsCalculator 调用） ============

        /// <summary>鸭嘴喷嘴：5 发扇形霰弹。</summary>
        public static int GetPelletCount(MuzzleAttachment a) => a == MuzzleAttachment.DuckbillShotgun ? 5 : 1;

        /// <summary>弹跳橡胶塞：反弹 2 次。</summary>
        public static int GetMaxBounces(MuzzleAttachment a) => a == MuzzleAttachment.RicochetCap ? 2 : 0;

        /// <summary>鸭嘴喷嘴：单颗伤害 ×0.35。</summary>
        public static float GetDamageMul(MuzzleAttachment a)
        {
            switch (a)
            {
                case MuzzleAttachment.DuckbillShotgun: return 0.35f;
                default: return 1f;
            }
        }

        /// <summary>散布修正：海绵管收紧，鸭嘴扩大。</summary>
        public static float GetSpreadMul(MuzzleAttachment a)
        {
            switch (a)
            {
                case MuzzleAttachment.SpongeSuppressor: return 0.45f;
                case MuzzleAttachment.DuckbillShotgun:  return 1.6f;  // 扇形散布扩大
                default: return 1f;
            }
        }

        /// <summary>初速修正：弹跳塞 +12%，海绵管 +25%。</summary>
        public static float GetProjectileSpeedMul(MuzzleAttachment a)
        {
            switch (a)
            {
                case MuzzleAttachment.RicochetCap:     return 1.12f;
                case MuzzleAttachment.SpongeSuppressor: return 1.25f;
                default: return 1f;
            }
        }

        /// <summary>后坐力修正：弹簧握把 ×0.45。</summary>
        public static float GetRecoilMul(UnderbarrelAttachment a)
        {
            return a == UnderbarrelAttachment.SpringGrip ? 0.45f : 1f;
        }

        /// <summary>反向后坐力修正：火箭跳喷口 ×1.8。</summary>
        public static float GetSelfRecoilMul(UnderbarrelAttachment a)
        {
            return a == UnderbarrelAttachment.MiniThruster ? 1.8f : 1f;
        }

        /// <summary>最大耐久修正：加固夹板 ×3。</summary>
        public static float GetMaxDurabilityMul(UnderbarrelAttachment a)
        {
            return a == UnderbarrelAttachment.ReinforcedSplint ? 3f : 1f;
        }

        /// <summary>易断消除：加固夹板直接禁用 IsFragile。</summary>
        public static bool OverrideIsFragile(UnderbarrelAttachment a, bool original)
        {
            if (a == UnderbarrelAttachment.ReinforcedSplint) return false;
            return original;
        }
    }
}
