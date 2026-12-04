using System;
using System.IO;
using UnityEngine;

namespace PaintBlast.Config
{
    /// <summary>
    /// RoundRulesConfig.json — 单局/九局规则、Phase 定义、搞笑颁奖称号。
    /// 字段名必须与 JSON 键逐字一致（JsonUtility 按字段名匹配）。
    /// </summary>
    [Serializable]
    public class RoundRulesConfig
    {
        public string version;
        public MatchDef match;
        public PhaseDef[] phases;
        public PaintBudgetDef paintBudget;
        public CatchUpDef catchUp;
        public VariantDef[] variants;
        public AwardDef[] awards;

        [Serializable] public class MatchDef
        {
            public string format;
            public int winsToTakeMatch;
            public int maxRounds;
            public int minPlayersToStart;
            public int maxPlayers;
            public string roundWinnerRule;
            public string drawRule;
        }

        [Serializable] public class PhaseDef
        {
            public int id;
            public string key;
            public string nameZh;
            public float durationSeconds;
            public bool allowEarlyExit;
        }

        [Serializable] public class PaintBudgetDef
        {
            public int basePixelsPerRound;
            public int minPixelsPerRound;
            public int maxPixelsPerRound;
            public int pixelsPerPaintSecond;
            public float eraserRefundRatio;
        }

        [Serializable] public class CatchUpDef
        {
            public bool enabled;
            public int roundsBehindThreshold;
            public float extraPaintRatio;
            public float extraDrawingSeconds;
        }

        [Serializable] public class VariantDef
        {
            public int id;
            public string key;
            public string nameZh;
            public int weight;
            public float gravityScale;
            public float recoilScale;
            public float damageScale;
            public float weaponScale;
            public string canvasMode;
            public bool giftExchange;
            public float blindFlashSeconds;
            public int oneStrokeLimit;
        }

        [Serializable] public class AwardDef
        {
            public int id;
            public string key;
            public string nameZh;
            public string metric;
            public string compare;
        }

        // ──── 运行时加载 ────
        private const string ResourceConfigPath = "Configs/RoundRulesConfig";
        private const string StreamingAssetPath = "Configs/RoundRulesConfig.json";
        private static RoundRulesConfig _instance;

        public static RoundRulesConfig Instance
        {
            get
            {
                if (_instance == null) _instance = Load();
                return _instance;
            }
        }

        public static void Reload() { _instance = Load(); }

        private static RoundRulesConfig Load()
        {
            // 优先 Resources.Load —— 所有平台（含 WebGL）都能稳定读到。
            // 注意：文件必须放在 Assets/Resources/Configs/RoundRulesConfig.json
            var asset = Resources.Load<TextAsset>(ResourceConfigPath);
            if (asset != null)
            {
                var cfg = JsonUtility.FromJson<RoundRulesConfig>(asset.text);
                if (cfg != null && cfg.phases != null && cfg.phases.Length > 0) return cfg;
            }

            // 非 WebGL 平台再回退 StreamingAssets（WebGL 下 File.Exists / File.ReadAllText 不支持）
#if !UNITY_WEBGL
            string full = Path.Combine(Application.streamingAssetsPath, StreamingAssetPath);
            try
            {
                if (File.Exists(full))
                {
                    var cfg = JsonUtility.FromJson<RoundRulesConfig>(File.ReadAllText(full));
                    if (cfg != null && cfg.phases != null && cfg.phases.Length > 0) return cfg;
                }
            }
            catch (IOException) { }
#endif

            // 兜底：硬编码标准 6-phase 配置（保证 WebGL 编译路径不会因空引用崩）
            return Default();
        }

        private static RoundRulesConfig Default()
        {
            return new RoundRulesConfig
            {
                version = "fallback",
                phases = new[]
                {
                    new PhaseDef { id = 0, key = "RuleSelect", durationSeconds = 5f, allowEarlyExit = false },
                    new PhaseDef { id = 1, key = "Drawing", durationSeconds = 15f, allowEarlyExit = true },
                    new PhaseDef { id = 2, key = "Showcase", durationSeconds = 3f, allowEarlyExit = false },
                    new PhaseDef { id = 3, key = "Combat", durationSeconds = 35f, allowEarlyExit = true },
                    new PhaseDef { id = 4, key = "RoundEnd", durationSeconds = 5f, allowEarlyExit = true },
                    new PhaseDef { id = 5, key = "GalleryEnd", durationSeconds = 10f, allowEarlyExit = true },
                }
            };
        }

        /// <summary>按 key 找 PhaseDef，找不到返回 null。</summary>
        public PhaseDef FindPhase(string key)
        {
            if (phases == null) return null;
            for (int i = 0; i < phases.Length; i++)
                if (phases[i].key == key) return phases[i];
            return null;
        }
    }
}
