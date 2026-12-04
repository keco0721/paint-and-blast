using System;
using System.IO;
using UnityEngine;

namespace PaintBlast.Config
{
    /// <summary>单个可选角色配置（由 CharactersConfig.json 驱动，零硬编码）。</summary>
    [Serializable]
    public class CharacterDef
    {
        public string id;
        public string displayName;
        public string subtitle;
        public string accentHex;
        public bool isGlb;
        public string glbResourcePath;
        public float modelScale;
        public float yOffset;
        public float yawOffset;

        public Color GetAccentColor()
        {
            if (!string.IsNullOrEmpty(accentHex) && ColorUtility.TryParseHtmlString(accentHex, out Color c))
            {
                return c;
            }
            return new Color(0.37f, 0.39f, 0.62f, 1f);
        }
    }

    /// <summary>CharactersConfig.json 根对象（原生 JsonUtility 解析，兼容 PC 与 WebGL）。</summary>
    [Serializable]
    public class CharactersConfig
    {
        public const string ConfigFileRelativePath = "Configs/CharactersConfig.json";
        public const string ResourceConfigPath = "Configs/CharactersConfig";

        public string version;
        public string defaultCharacterId;
        public CharacterDef[] characters;

        private static CharactersConfig _instance;
        private static bool _loaded;

        public static CharactersConfig Instance
        {
            get
            {
                if (!_loaded)
                {
                    _loaded = true;
                    _instance = Load();
                }
                return _instance;
            }
        }

        public CharacterDef GetById(string id)
        {
            if (characters == null || characters.Length == 0) return null;
            if (!string.IsNullOrEmpty(id))
            {
                for (int i = 0; i < characters.Length; i++)
                {
                    if (characters[i] != null && characters[i].id == id)
                    {
                        return characters[i];
                    }
                }
            }
            return characters[0];
        }

        public int GetIndexById(string id)
        {
            if (characters == null || characters.Length == 0) return 0;
            for (int i = 0; i < characters.Length; i++)
            {
                if (characters[i] != null && characters[i].id == id)
                {
                    return i;
                }
            }
            return 0;
        }

        private static CharactersConfig Load()
        {
            string json = null;

#if !UNITY_WEBGL || UNITY_EDITOR
            string fullPath = Path.Combine(Application.streamingAssetsPath, ConfigFileRelativePath);
            if (File.Exists(fullPath))
            {
                try { json = File.ReadAllText(fullPath); }
                catch (Exception e) { Debug.LogWarning("[CharactersConfig] StreamingAssets 读取失败: " + e.Message); }
            }
#endif
            if (string.IsNullOrEmpty(json))
            {
                TextAsset ta = Resources.Load<TextAsset>(ResourceConfigPath);
                if (ta != null) json = ta.text;
            }

            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var cfg = JsonUtility.FromJson<CharactersConfig>(json);
                    if (cfg != null && cfg.characters != null && cfg.characters.Length > 0)
                    {
                        return cfg;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError("[CharactersConfig] JSON 解析失败: " + e.Message);
                }
            }

            // 兜底默认配置（绝不返回 null）
            return new CharactersConfig
            {
                version = "1.0.0",
                defaultCharacterId = "default_mochi",
                characters = new[]
                {
                    new CharacterDef
                    {
                        id = "default_mochi",
                        displayName = "软萌团子",
                        subtitle = "经典画室小团子",
                        accentHex = "#FF5A7E",
                        isGlb = false,
                        glbResourcePath = "",
                        modelScale = 1f
                    }
                }
            };
        }
    }

    /// <summary>全局当前已选角色状态（跨大厅与战斗共享，自动持久化到 PlayerPrefs）。</summary>
    public static class CharacterSelectionState
    {
        private const string PrefKey = "PB_SelectedCharacterId";
        private static string _selectedId;
        private static bool _initialized;

        public static event Action<string> OnCharacterSelected;

        public static string SelectedCharacterId
        {
            get
            {
                EnsureInit();
                return _selectedId;
            }
        }

        public static CharacterDef SelectedCharacter => CharactersConfig.Instance.GetById(SelectedCharacterId);

        public static void Select(string characterId)
        {
            EnsureInit();
            var def = CharactersConfig.Instance.GetById(characterId);
            if (def == null) return;
            if (_selectedId == def.id) return;

            _selectedId = def.id;
            PlayerPrefs.SetString(PrefKey, _selectedId);
            PlayerPrefs.Save();
            OnCharacterSelected?.Invoke(_selectedId);
        }

        private static void EnsureInit()
        {
            if (_initialized) return;
            _initialized = true;

            var cfg = CharactersConfig.Instance;
            string saved = PlayerPrefs.GetString(PrefKey, cfg.defaultCharacterId);
            var def = cfg.GetById(saved);
            _selectedId = def != null ? def.id : "default_mochi";
        }
    }
}
