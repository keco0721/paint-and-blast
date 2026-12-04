using System;
using System.IO;
using UnityEngine;

namespace PaintBlast.Config
{
    /// <summary>
    /// CombatConfig.json 的 player 段。
    /// 字段名必须与 JSON 键逐字一致（JsonUtility 按字段名匹配，JSON 里没有的键会被静默丢弃）。
    /// </summary>
    [Serializable]
    public class PlayerDef
    {
        /// <summary>最大生命值。</summary>
        public int maxHealth;

        /// <summary>基础移动速度（米/秒）。</summary>
        public float moveSpeed;

        /// <summary>跳跃高度（米）。</summary>
        public float jumpHeight;

        /// <summary>鼠标灵敏度（度/像素）。</summary>
        public float mouseSensitivity;

        /// <summary>俯仰角上限（度），防止视角翻转。</summary>
        public float pitchLimitDegrees;

        /// <summary>重力倍率（1 = 标准重力）。</summary>
        public float gravityScale;

        /// <summary>死亡后重生等待（秒）。</summary>
        public float respawnDelaySeconds;

        /// <summary>死亡后是否进入观战。</summary>
        public bool spectatorAfterDeath;

        /// <summary>受到伤害的倍率。</summary>
        public float damageTakenMultiplier;

        /// <summary>伤害衰减起始距离（米）。</summary>
        public float falloffStartMeters;

        /// <summary>伤害衰减结束距离（米）。</summary>
        public float falloffEndMeters;

        /// <summary>伤害衰减下限倍率。</summary>
        public float falloffMinMultiplier;

        /// <summary>爆头伤害倍率。</summary>
        public float headshotMultiplier;
    }

    /// <summary>
    /// CombatConfig.json 的 knockback 段：后坐力推飞、爆炸击退、蹦床与摩擦。
    /// </summary>
    [Serializable]
    public class KnockbackDef
    {
        /// <summary>自身后坐力倍率。</summary>
        public float selfRecoilScale;

        /// <summary>后坐力（力）→ 自身弹射速度（米/秒）的换算系数。</summary>
        public float selfRecoilToSpeed;

        /// <summary>爆炸击退倍率。</summary>
        public float explosionKnockbackScale;

        /// <summary>自身最大弹射速度（米/秒）。</summary>
        public float maxLaunchSpeed;

        /// <summary>弹射时向上分量占比。</summary>
        public float launchUpBias;

        /// <summary>地面摩擦（外力水平衰减速度）。</summary>
        public float groundFriction;

        /// <summary>冰面摩擦（钴蓝滑冰区）。</summary>
        public float iceFriction;

        /// <summary>空中摩擦。</summary>
        public float airFriction;
    }

    /// <summary>
    /// CombatConfig.json 的 paintEffects 段：6 种颜料的世界效果参数。
    /// </summary>
    [Serializable]
    public class PaintEffectDef
    {
        /// <summary>爆炸伤害倍率。</summary>
        public float explosionDamageMultiplier;

        /// <summary>爆炸伤害距离衰减指数。</summary>
        public float explosionFalloffExponent;

        /// <summary>腐蚀跳伤间隔（秒）。</summary>
        public float corrosionTickIntervalSeconds;

        /// <summary>冰面减速持续时间（秒）。</summary>
        public float iceSlowDurationSeconds;

        /// <summary>蹦床弹飞力度（米/秒）。</summary>
        public float bouncePadForce;

        /// <summary>临时掩体存活时间（秒）。</summary>
        public float coverBlockLifetimeSeconds;

        /// <summary>橡皮擦地板格存活时间（秒）。</summary>
        public float eraserTileLifetimeSeconds;

        /// <summary>弹丸最大存活时间（秒）。</summary>
        public float projectileMaxLifetimeSeconds;

        /// <summary>弹丸重力加速度（米/秒²）。</summary>
        public float projectileGravity;

        /// <summary>弹丸碰撞半径（米）。</summary>
        public float projectileRadius;
    }

    /// <summary>
    /// CombatConfig.json 的 scoring 段：击杀与连击计分。
    /// </summary>
    [Serializable]
    public class ScoringDef
    {
        /// <summary>击杀得分。</summary>
        public int killScore;

        /// <summary>助攻判定窗口（秒）。</summary>
        public float assistWindowSeconds;

        /// <summary>助攻得分。</summary>
        public int assistScore;

        /// <summary>回合胜利得分。</summary>
        public int roundWinScore;

        /// <summary>每次击杀的连击加成。</summary>
        public float comboBonusPerKill;

        /// <summary>连击加成上限。</summary>
        public float maxComboBonus;
    }

    /// <summary>
    /// CombatConfig.json 根对象。
    /// 用 Unity 原生 JsonUtility 读取，查询入口：Instance / Reload / LoadFromStreamingAssets。
    /// </summary>
    [Serializable]
    public class CombatConfig
    {
        public const string ConfigFileRelativePath = "Configs/CombatConfig.json";

        /// <summary>Resources 里的配置路径（WebGL 唯一可用来源，不含扩展名）。</summary>
        public const string ResourceConfigPath = "Configs/CombatConfig";

        public string version;
        public PlayerDef player;
        public KnockbackDef knockback;
        public PaintEffectDef paintEffects;
        public ScoringDef scoring;

        private static CombatConfig _instance;
        private static bool _loaded;

        /// <summary>
        /// 全局唯一实例，首次访问时从 StreamingAssets 加载。
        /// </summary>
        public static CombatConfig Instance
        {
            get
            {
                if (!_loaded)
                {
                    _loaded = true;
                    _instance = LoadFromStreamingAssets();
                }

                return _instance;
            }
        }

        /// <summary>
        /// 开发期热重载。
        /// </summary>
        public static void Reload()
        {
            _loaded = true;
            _instance = LoadFromStreamingAssets();
        }

        /// <summary>
        /// 读取配置：Resources（WebGL 可用）→ StreamingAssets 文件（非 WebGL）→ 内置兜底。
        ///
        /// WebGL 下 <c>Application.streamingAssetsPath</c> 是一个 http 地址，
        /// <c>File.Exists / File.ReadAllText</c> 全部不可用，
        /// 因此必须优先走 <c>Resources.Load&lt;TextAsset&gt;</c>。
        /// 无论哪条路径失败都不抛异常，退回内置兜底配置。
        /// </summary>
        public static CombatConfig LoadFromStreamingAssets()
        {
            CombatConfig config = LoadFromResources();
            if (config != null)
            {
                return config;
            }

#if !UNITY_WEBGL || UNITY_EDITOR
            config = LoadFromFile();
            if (config != null)
            {
                return config;
            }
#endif

            Debug.LogError("[CombatConfig] 未能读取配置文件（Resources 与 StreamingAssets 均不可用），改用内置兜底配置。");
            return CreateFallback();
        }

        /// <summary>从 Resources/Configs/CombatConfig.json 读取（WebGL 走这条路）。</summary>
        private static CombatConfig LoadFromResources()
        {
            TextAsset asset = Resources.Load<TextAsset>(ResourceConfigPath);
            if (asset == null)
            {
                return null;
            }

            try
            {
                CombatConfig config = JsonUtility.FromJson<CombatConfig>(asset.text);
                if (config == null || config.player == null || config.knockback == null
                    || config.paintEffects == null || config.scoring == null)
                {
                    Debug.LogError("[CombatConfig] Resources 配置内容非法：" + ResourceConfigPath);
                    return null;
                }

                return config;
            }
            catch (Exception e)
            {
                Debug.LogError("[CombatConfig] 解析 Resources 配置异常: " + e.Message);
                return null;
            }
        }

        /// <summary>从 StreamingAssets/Configs/CombatConfig.json 读取（非 WebGL 走这条路）。</summary>
        private static CombatConfig LoadFromFile()
        {
            string path = Path.Combine(Application.streamingAssetsPath, ConfigFileRelativePath);

            try
            {
                if (!File.Exists(path))
                {
                    Debug.LogError("[CombatConfig] 配置文件不存在: " + path);
                    return null;
                }

                CombatConfig config = JsonUtility.FromJson<CombatConfig>(File.ReadAllText(path));
                if (config == null || config.player == null || config.knockback == null
                    || config.paintEffects == null || config.scoring == null)
                {
                    Debug.LogError("[CombatConfig] 配置文件内容非法: " + path);
                    return null;
                }

                return config;
            }
            catch (Exception e)
            {
                Debug.LogError("[CombatConfig] 读取配置异常: " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// 内置兜底配置：值与 CombatConfig.json v0.4.0 一致，
        /// 仅在配置文件缺失或非法时使用，保证游戏不崩。
        /// </summary>
        private static CombatConfig CreateFallback()
        {
            PlayerDef player = new PlayerDef
            {
                maxHealth = 100,
                moveSpeed = 6.0f,
                jumpHeight = 1.2f,
                mouseSensitivity = 2.0f,
                pitchLimitDegrees = 89.0f,
                gravityScale = 1.0f,
                respawnDelaySeconds = 0.0f,
                spectatorAfterDeath = true,
                damageTakenMultiplier = 1.0f,
                falloffStartMeters = 30.0f,
                falloffEndMeters = 55.0f,
                falloffMinMultiplier = 0.6f,
                headshotMultiplier = 2.0f
            };

            KnockbackDef knockback = new KnockbackDef
            {
                selfRecoilScale = 1.0f,
                selfRecoilToSpeed = 1.2f,
                explosionKnockbackScale = 1.0f,
                maxLaunchSpeed = 18.0f,
                launchUpBias = 0.35f,
                groundFriction = 8.0f,
                iceFriction = 0.6f,
                airFriction = 0.6f
            };

            PaintEffectDef paintEffects = new PaintEffectDef
            {
                explosionDamageMultiplier = 1.0f,
                explosionFalloffExponent = 1.0f,
                corrosionTickIntervalSeconds = 0.5f,
                iceSlowDurationSeconds = 2.5f,
                bouncePadForce = 14.0f,
                coverBlockLifetimeSeconds = 5.0f,
                eraserTileLifetimeSeconds = 0.0f,
                projectileMaxLifetimeSeconds = 5.0f,
                projectileGravity = 3.0f,
                projectileRadius = 0.08f
            };

            ScoringDef scoring = new ScoringDef
            {
                killScore = 1,
                assistWindowSeconds = 5.0f,
                assistScore = 0,
                roundWinScore = 1,
                comboBonusPerKill = 0.1f,
                maxComboBonus = 0.5f
            };

            return new CombatConfig
            {
                version = "0.4.0-fallback",
                player = player,
                knockback = knockback,
                paintEffects = paintEffects,
                scoring = scoring
            };
        }
    }
}
