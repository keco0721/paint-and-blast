using System;
using System.IO;
using UnityEngine;

namespace PaintBlast.Config
{
    /// <summary>单个玩法模式定义（由 GameModesConfig.json 驱动，零硬编码）。</summary>
    [Serializable]
    public class GameModeDef
    {
        public string id;
        public string displayName;
        public string subtitle;
        public string description;
        public string accentHex;
        public int sortOrder;
        public GameModeRules rules;

        public Color GetAccentColor()
        {
            if (!string.IsNullOrEmpty(accentHex) && ColorUtility.TryParseHtmlString(accentHex, out Color c))
                return c;
            return new Color(1f, 0x3B / 255f, 0x30 / 255f, 1f);
        }
    }

    /// <summary>玩法规则参数（全可选，缺省值 = 标准三环推人派对）。</summary>
    [Serializable]
    public class GameModeRules
    {
        // ─── 缩圈 ───
        public bool shrinkEnabled = true;
        public float initialSafeRadius = 120f;
        public float shrinkSpeedMultiplier = 1f;

        // ─── 物理系数（全局倍率，覆盖 CombatConfig.json） ───
        public float gravityMultiplier = 1f;
        public float recoilMultiplier = 1f;
        public float knockbackScale = 1f;
        public float explosionScale = 1f;
        public float bouncePadMultiplier = 1f;
        public float weaponScale = 1f;

        // ─── 灯塔抢冠王专属 ───
        public GameModeVec3 kingPlatformCenter;
        public float kingPlatformRadius = 7f;
        public float kingScoreInterval = 2f;
        public int kingScorePerTick = 2;

        // ─── 积分 ───
        public int scorePerKill = 1;
        public int scorePerPush = 3;
    }

    [Serializable]
    public struct GameModeVec3
    {
        public float x;
        public float y;
        public float z;
        public Vector3 ToVector3() => new Vector3(x, y, z);
    }

    /// <summary>GameModesConfig.json 根对象（原生 JsonUtility，PC + WebGL 兼容）。</summary>
    [Serializable]
    public class GameModesConfig
    {
        public const string ConfigFileRelativePath = "Configs/GameModesConfig.json";
        public const string ResourceConfigPath = "Configs/GameModesConfig";

        public string version;
        public string defaultModeId;
        public GameModeDef[] modes;

        private static GameModesConfig _instance;
        private static bool _loaded;

        public static GameModesConfig Instance
        {
            get
            {
                if (!_loaded) { _loaded = true; _instance = Load(); }
                return _instance;
            }
        }

        public GameModeDef GetById(string id)
        {
            if (modes == null || modes.Length == 0) return null;
            for (int i = 0; i < modes.Length; i++)
                if (modes[i] != null && modes[i].id == id) return modes[i];
            return modes[0];
        }

        private static GameModesConfig Load()
        {
            string json = null;
#if !UNITY_WEBGL || UNITY_EDITOR
            string fullPath = Path.Combine(Application.streamingAssetsPath, ConfigFileRelativePath);
            if (File.Exists(fullPath))
            {
                try { json = File.ReadAllText(fullPath); }
                catch (Exception e) { Debug.LogWarning("[GameModesConfig] StreamingAssets 失败: " + e.Message); }
            }
#endif
            if (string.IsNullOrEmpty(json))
            {
                var ta = Resources.Load<TextAsset>(ResourceConfigPath);
                if (ta != null) json = ta.text;
            }
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var cfg = JsonUtility.FromJson<GameModesConfig>(json);
                    if (cfg != null && cfg.modes != null && cfg.modes.Length > 0) return cfg;
                }
                catch (Exception e) { Debug.LogError("[GameModesConfig] JSON 解析失败: " + e.Message); }
            }
            // 兜底单模式（绝不返回 null）
            return new GameModesConfig
            {
                version = "1.0.0",
                defaultModeId = "knockout_party",
                modes = new[]
                {
                    new GameModeDef { id = "knockout_party", displayName = "三环推人派对",
                        subtitle = "标准缩圈 · 推人 +3", description = "5 分钟自由乱斗",
                        accentHex = "#FF3B30", sortOrder = 0, rules = new GameModeRules() }
                }
            };
        }
    }

    /// <summary>全局当前已选玩法模式（跨大厅与战斗共享，PlayerPrefs 持久化）。</summary>
    public static class GameModeSelectionState
    {
        private const string PrefKey = "PB_SelectedGameMode";
        private static string _selectedId;
        private static bool _initialized;

        public static event Action<string> OnModeChanged;

        public static string SelectedModeId
        {
            get { EnsureInit(); return _selectedId; }
        }

        public static GameModeDef SelectedMode => GameModesConfig.Instance.GetById(SelectedModeId);

        public static void Select(string modeId)
        {
            EnsureInit();
            var def = GameModesConfig.Instance.GetById(modeId);
            if (def == null || _selectedId == def.id) return;
            _selectedId = def.id;
            PlayerPrefs.SetString(PrefKey, _selectedId);
            PlayerPrefs.Save();
            OnModeChanged?.Invoke(_selectedId);
        }

        public static int Cycle(int delta)
        {
            EnsureInit();
            var all = GameModesConfig.Instance.modes;
            if (all == null || all.Length == 0) return 0;
            int idx = 0;
            for (int i = 0; i < all.Length; i++) if (all[i] != null && all[i].id == _selectedId) { idx = i; break; }
            idx = (idx + delta + all.Length) % all.Length;
            Select(all[idx].id);
            return idx;
        }

        private static void EnsureInit()
        {
            if (_initialized) return;
            _initialized = true;
            var cfg = GameModesConfig.Instance;
            string saved = PlayerPrefs.GetString(PrefKey, cfg.defaultModeId);
            var def = cfg.GetById(saved);
            _selectedId = def != null ? def.id : "knockout_party";
        }
    }
}
