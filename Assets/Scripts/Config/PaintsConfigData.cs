using System;
using System.IO;
using UnityEngine;

namespace PaintBlast.Config
{
    /// <summary>
    /// PaintsConfig.json 的 globalFormulas 段。
    /// 字段名必须与 JSON 键逐字一致（JsonUtility 按字段名匹配）。
    /// </summary>
    [Serializable]
    public class GlobalFormulas
    {
        public float voxelSize;
        public float extrudeDepth;
        public int minValidPixels;
        public int fragileNeckThreshold;
        public int fragileLengthThreshold;
        public float baseDamagePerPixel;
        public float damagePixelExponent;
        public float maxDamagePerShot;
        public float recoilPerPixel;
        public float maxRecoilForce;
        public float moveSpeedPenaltyPerPixel;
        public float minMoveSpeedMultiplier;
        public float baseFireRatePerSecond;
        public float fireRatePerPixelPenalty;
        public float minFireRatePerSecond;
        public float baseDurability;
        public float durabilityPerPixel;
        public int fragileBreakShots;
        public float maxDurability;
        public float baseSpreadDegrees;
        public float spreadPerPixel;
        public float lengthSpreadReduction;
        public float minSpreadDegrees;
        public float maxSpreadDegrees;
        public float minRangeMeters;
        public float rangePerPixel;
        public float rangePerColumn;
        public float maxRangeMeters;
        public float minMuzzleSpeed;
        public float muzzleSpeedPerPixel;
        public float maxMuzzleSpeed;
        public float breakChunkLifetimeSeconds;
        public float breakChunkForwardSpeed;
        public float breakChunkUpwardSpeed;
        public float breakChunkAngularSpeed;
        public float breakChunkMassPerPixel;
    }

    /// <summary>
    /// 单种颜料定义（对应 paints[] 中的一项，id 1~6）。
    /// </summary>
    [Serializable]
    public class PaintDef
    {
        public int id;
        public string key;
        public string nameZh;
        public string hexColor;
        public float damageMultiplier;
        public float recoilMultiplier;
        public float fireRateMultiplier;
        public float projectileSpeed;
        public string effectType;
        public float effectRadius;
        public float knockbackForce;
        public int bounceCount;
        public int pierceCount;
        public float dotDamagePerSecond;
        public float dotDurationSeconds;
        public float dotMaxTotalDamage;
        public float slowMultiplier;
        public float slowDurationSeconds;
        public float surfaceLifetimeSeconds;
        public float surfaceSpeedMultiplier;
        public float surfaceFriction;
        public float selfDamageRatio;
        public float falloffMinMultiplier;
        public float coverAbsorbRatio;
    }

    /// <summary>
    /// PaintsConfig.json 根对象。
    /// 用 Unity 原生 JsonUtility 读取，查询入口：GetPaintById(byte) / GetColor32ById(byte)。
    /// </summary>
    [Serializable]
    public class PaintsConfig
    {
        public const string ConfigFileRelativePath = "Configs/PaintsConfig.json";

        /// <summary>Resources 里的配置路径（WebGL 唯一可用来源，不含扩展名）。</summary>
        public const string ResourceConfigPath = "Configs/PaintsConfig";

        public const int MaxPaintId = 6;

        public string version;
        public GlobalFormulas globalFormulas;
        public PaintDef[] paints;

        private static PaintsConfig _instance;
        private static bool _loaded;

        // 惰性建表（JsonUtility 反序列化不会执行字段初始化，故这里按需创建）
        private PaintDef[] _paintById;
        private Color32[] _colorById;

        /// <summary>
        /// 全局唯一实例，首次访问时从 StreamingAssets 加载。
        /// </summary>
        public static PaintsConfig Instance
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
        public static PaintsConfig LoadFromStreamingAssets()
        {
            PaintsConfig config = LoadFromResources();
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

            Debug.LogError("[PaintsConfig] 未能读取配置文件（Resources 与 StreamingAssets 均不可用），改用内置兜底配置。");
            return CreateFallback();
        }

        /// <summary>从 Resources/Configs/PaintsConfig.json 读取（WebGL 走这条路）。</summary>
        private static PaintsConfig LoadFromResources()
        {
            TextAsset asset = Resources.Load<TextAsset>(ResourceConfigPath);
            if (asset == null)
            {
                return null;
            }

            try
            {
                PaintsConfig config = JsonUtility.FromJson<PaintsConfig>(asset.text);
                if (config == null || config.globalFormulas == null || config.paints == null || config.paints.Length == 0)
                {
                    Debug.LogError("[PaintsConfig] Resources 配置内容非法：" + ResourceConfigPath);
                    return null;
                }

                return config;
            }
            catch (Exception e)
            {
                Debug.LogError("[PaintsConfig] 解析 Resources 配置异常: " + e.Message);
                return null;
            }
        }

        /// <summary>从 StreamingAssets/Configs/PaintsConfig.json 读取（非 WebGL 走这条路）。</summary>
        private static PaintsConfig LoadFromFile()
        {
            string path = Path.Combine(Application.streamingAssetsPath, ConfigFileRelativePath);

            try
            {
                if (!File.Exists(path))
                {
                    Debug.LogError("[PaintsConfig] 配置文件不存在: " + path);
                    return null;
                }

                PaintsConfig config = JsonUtility.FromJson<PaintsConfig>(File.ReadAllText(path));
                if (config == null || config.globalFormulas == null || config.paints == null || config.paints.Length == 0)
                {
                    Debug.LogError("[PaintsConfig] 配置文件内容非法: " + path);
                    return null;
                }

                return config;
            }
            catch (Exception e)
            {
                Debug.LogError("[PaintsConfig] 读取配置异常: " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// 按颜料编号（1~6）取颜料定义。找不到返回 null。
        /// </summary>
        public PaintDef GetPaintById(byte id)
        {
            EnsureLookup();
            if (id > MaxPaintId)
            {
                return null;
            }

            return _paintById[id];
        }

        /// <summary>
        /// 按颜料编号（1~6）取颜色。找不到返回全透明（id=0 表示空画布）。
        /// </summary>
        public Color32 GetColor32ById(byte id)
        {
            EnsureLookup();
            if (id > MaxPaintId)
            {
                return new Color32(0, 0, 0, 0);
            }

            return _colorById[id];
        }

        private void EnsureLookup()
        {
            if (_paintById != null)
            {
                return;
            }

            _paintById = new PaintDef[MaxPaintId + 1];
            _colorById = new Color32[MaxPaintId + 1];

            if (paints == null)
            {
                return;
            }

            for (int i = 0; i < paints.Length; i++)
            {
                PaintDef paint = paints[i];
                if (paint == null || paint.id < 0 || paint.id > MaxPaintId)
                {
                    continue;
                }

                _paintById[paint.id] = paint;
                _colorById[paint.id] = ParseHexColor(paint.hexColor);
            }
        }

        private static Color32 ParseHexColor(string hex)
        {
            if (string.IsNullOrEmpty(hex))
            {
                return new Color32(0, 0, 0, 0);
            }

            string s = hex.StartsWith("#") ? hex.Substring(1) : hex;
            if (s.Length != 6)
            {
                return new Color32(0, 0, 0, 0);
            }

            try
            {
                byte r = Convert.ToByte(s.Substring(0, 2), 16);
                byte g = Convert.ToByte(s.Substring(2, 2), 16);
                byte b = Convert.ToByte(s.Substring(4, 2), 16);
                return new Color32(r, g, b, 255);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PaintsConfig] 颜色解析失败: " + hex + " (" + e.Message + ")");
                return new Color32(0, 0, 0, 0);
            }
        }

        /// <summary>
        /// 内置兜底配置：值与 PaintsConfig.json v0.4.0 一致，
        /// 仅在配置文件缺失或非法时使用，保证游戏不崩。
        /// </summary>
        private static PaintsConfig CreateFallback()
        {
            GlobalFormulas formulas = new GlobalFormulas
            {
                voxelSize = 0.03f,
                extrudeDepth = 0.06f,
                minValidPixels = 5,
                fragileNeckThreshold = 2,
                fragileLengthThreshold = 20,
                baseDamagePerPixel = 1.0f,
                damagePixelExponent = 0.62f,
                maxDamagePerShot = 55.0f,
                recoilPerPixel = 0.18f,
                maxRecoilForce = 26.0f,
                moveSpeedPenaltyPerPixel = 0.0025f,
                minMoveSpeedMultiplier = 0.35f,
                baseFireRatePerSecond = 5.0f,
                fireRatePerPixelPenalty = 0.006f,
                minFireRatePerSecond = 0.8f,
                baseDurability = 400.0f,
                durabilityPerPixel = 1.0f,
                fragileBreakShots = 6,
                maxDurability = 900.0f,
                baseSpreadDegrees = 1.2f,
                spreadPerPixel = 0.006f,
                lengthSpreadReduction = 0.04f,
                minSpreadDegrees = 0.05f,
                maxSpreadDegrees = 9.0f,
                minRangeMeters = 12.0f,
                rangePerPixel = 0.05f,
                rangePerColumn = 0.9f,
                maxRangeMeters = 60.0f,
                minMuzzleSpeed = 12.0f,
                muzzleSpeedPerPixel = 0.05f,
                maxMuzzleSpeed = 55.0f,
                breakChunkLifetimeSeconds = 6.0f,
                breakChunkForwardSpeed = 6.0f,
                breakChunkUpwardSpeed = 2.5f,
                breakChunkAngularSpeed = 6.0f,
                breakChunkMassPerPixel = 0.02f
            };

            PaintDef[] paints = new PaintDef[6]
            {
                new PaintDef
                {
                    id = 1, key = "crimson_blast", nameZh = "朱红·爆裂", hexColor = "#FF3B30",
                    damageMultiplier = 1.35f, recoilMultiplier = 1.8f, fireRateMultiplier = 0.75f,
                    projectileSpeed = 28.0f, effectType = "Explosion", effectRadius = 3.5f,
                    knockbackForce = 14.0f, bounceCount = 0, pierceCount = 0,
                    dotDamagePerSecond = 0.0f, dotDurationSeconds = 0.0f, dotMaxTotalDamage = 0.0f,
                    slowMultiplier = 1.0f, slowDurationSeconds = 0.0f,
                    surfaceLifetimeSeconds = 0.0f, surfaceSpeedMultiplier = 1.0f, surfaceFriction = 1.0f,
                    selfDamageRatio = 0.5f, falloffMinMultiplier = 0.3f, coverAbsorbRatio = 0.0f
                },
                new PaintDef
                {
                    id = 2, key = "cobalt_slide", nameZh = "钴蓝·滑冰", hexColor = "#007AFF",
                    damageMultiplier = 0.85f, recoilMultiplier = 0.8f, fireRateMultiplier = 1.25f,
                    projectileSpeed = 34.0f, effectType = "IceSurface", effectRadius = 2.5f,
                    knockbackForce = 4.0f, bounceCount = 0, pierceCount = 0,
                    dotDamagePerSecond = 0.0f, dotDurationSeconds = 0.0f, dotMaxTotalDamage = 0.0f,
                    slowMultiplier = 1.0f, slowDurationSeconds = 0.0f,
                    surfaceLifetimeSeconds = 8.0f, surfaceSpeedMultiplier = 1.35f, surfaceFriction = 0.6f,
                    selfDamageRatio = 0.0f, falloffMinMultiplier = 1.0f, coverAbsorbRatio = 0.0f
                },
                new PaintDef
                {
                    id = 3, key = "lemon_bounce", nameZh = "明黄·弹跳", hexColor = "#FFCC00",
                    damageMultiplier = 0.95f, recoilMultiplier = 1.0f, fireRateMultiplier = 1.15f,
                    projectileSpeed = 32.0f, effectType = "BouncePad", effectRadius = 2.2f,
                    knockbackForce = 8.0f, bounceCount = 2, pierceCount = 0,
                    dotDamagePerSecond = 0.0f, dotDurationSeconds = 0.0f, dotMaxTotalDamage = 0.0f,
                    slowMultiplier = 1.0f, slowDurationSeconds = 0.0f,
                    surfaceLifetimeSeconds = 6.0f, surfaceSpeedMultiplier = 1.0f, surfaceFriction = 1.0f,
                    selfDamageRatio = 0.0f, falloffMinMultiplier = 1.0f, coverAbsorbRatio = 0.0f
                },
                new PaintDef
                {
                    id = 4, key = "acid_green", nameZh = "翠绿·腐蚀", hexColor = "#34C759",
                    damageMultiplier = 0.7f, recoilMultiplier = 0.9f, fireRateMultiplier = 1.3f,
                    projectileSpeed = 26.0f, effectType = "CorrosionDot", effectRadius = 2.8f,
                    knockbackForce = 3.0f, bounceCount = 0, pierceCount = 0,
                    dotDamagePerSecond = 6.0f, dotDurationSeconds = 4.0f, dotMaxTotalDamage = 30.0f,
                    slowMultiplier = 0.55f, slowDurationSeconds = 4.0f,
                    surfaceLifetimeSeconds = 6.0f, surfaceSpeedMultiplier = 0.55f, surfaceFriction = 1.0f,
                    selfDamageRatio = 0.0f, falloffMinMultiplier = 1.0f, coverAbsorbRatio = 0.0f
                },
                new PaintDef
                {
                    id = 5, key = "charcoal_heavy", nameZh = "炭黑·重击", hexColor = "#2C2C2E",
                    damageMultiplier = 1.5f, recoilMultiplier = 1.4f, fireRateMultiplier = 0.65f,
                    projectileSpeed = 45.0f, effectType = "HeavyKnockback", effectRadius = 1.5f,
                    knockbackForce = 20.0f, bounceCount = 0, pierceCount = 2,
                    dotDamagePerSecond = 0.0f, dotDurationSeconds = 0.0f, dotMaxTotalDamage = 0.0f,
                    slowMultiplier = 1.0f, slowDurationSeconds = 0.0f,
                    surfaceLifetimeSeconds = 0.0f, surfaceSpeedMultiplier = 1.0f, surfaceFriction = 1.0f,
                    selfDamageRatio = 0.0f, falloffMinMultiplier = 1.0f, coverAbsorbRatio = 0.6f
                },
                new PaintDef
                {
                    id = 6, key = "eraser_white", nameZh = "纯白·橡皮擦", hexColor = "#F2F2F7",
                    damageMultiplier = 0.5f, recoilMultiplier = 0.7f, fireRateMultiplier = 1.0f,
                    projectileSpeed = 30.0f, effectType = "EraseFloorTile", effectRadius = 2.0f,
                    knockbackForce = 5.0f, bounceCount = 0, pierceCount = 0,
                    dotDamagePerSecond = 0.0f, dotDurationSeconds = 0.0f, dotMaxTotalDamage = 0.0f,
                    slowMultiplier = 1.0f, slowDurationSeconds = 0.0f,
                    surfaceLifetimeSeconds = 0.0f, surfaceSpeedMultiplier = 1.0f, surfaceFriction = 1.0f,
                    selfDamageRatio = 0.0f, falloffMinMultiplier = 1.0f, coverAbsorbRatio = 0.0f
                }
            };

            return new PaintsConfig
            {
                version = "0.4.0-fallback",
                globalFormulas = formulas,
                paints = paints
            };
        }
    }
}
