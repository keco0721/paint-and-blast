using UnityEngine;
using PaintBlast.UI;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace PaintBlast.Audio
{
    [DefaultExecutionOrder(-50)]
    public class SimpleAudioBootstrap : MonoBehaviour
    {
        [Header("可替换槽位（空则程序化生成）")]
        [SerializeField] AudioClip _customBgm;
        [SerializeField] AudioClip _customShoot;
        [SerializeField] AudioClip _customKnife;
        [SerializeField] AudioClip _customGrenadeThrow;
        [SerializeField] AudioClip _customPaintClick;
        [SerializeField] AudioClip _customButtonClick;

        [Header("音量")]
        [SerializeField] float _bgmVolume = 0.25f;
        [SerializeField] float _sfxVolume = 0.8f;

        const int FREQ = 44100;
        const int SFX_POOL_SIZE = 9; // 扩大到 9 槽位（枪声/刀/投掷/画笔/按钮 + 脚步/落地/命中/终结）

        AudioClip _confirmClip, _impactClip, _knockbackClip, _warningClip;
        AudioClip _footstepClip, _landingClip, _hitClip, _finisherClip;  // ★ 新音效

        // ★ 双 AudioSource 交叉淡入淡出（Crossfade BGM）
        private AudioSource _bgmA, _bgmB;
        private AudioSource _activeBgm;        // 当前正在播放的那个
        private const float BgmDefaultVolume = 0.32f;
        private const float BgmCrossfadeDuration = 0.8f;
        private float _crossfadeTimer;         // >0 表示正在交叉淡化
        private float _crossfadeTotal = BgmCrossfadeDuration;
        private AudioSource _fadeOutSource;   // 淡出那个
        private AudioSource _fadeInSource;     // 淡入那个

        // ★ 三阶段 BGM 资源（从 Resources 加载）
        private AudioClip _clipLobby, _clipCanvas, _clipBattle;
        public enum BgmStage { Lobby, Canvas, Battle, None }
        private BgmStage _currentStage = BgmStage.None;

        // ★ 战斗冲刺 pitch：剩余 ≤20s 时 1.0 → 1.12f
        private const float BattleSprintPitch = 1.12f;
        private bool _battlePitchBoost;

        AudioSource[] _sfxPool;
        int _sfxIdx;

        // ★ 命中音高递增状态（2 秒内连续命中 pitch 递增 1.0 → 1.25）
        private static float _comboPitch = 1f;
        private static float _comboPitchResetTimer;

        static SimpleAudioBootstrap _instance;

        // ========== 生命周期 ==========

        void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;

            // ★ 双 AudioSource：A / B 都做循环播放，crossfade 时一个淡出一个淡入
            _bgmA = gameObject.AddComponent<AudioSource>();
            _bgmA.playOnAwake = false;
            _bgmA.loop = true;
            _bgmA.volume = 0f;   // 初始静音，等 Start 加载 clip 后再激活

            _bgmB = gameObject.AddComponent<AudioSource>();
            _bgmB.playOnAwake = false;
            _bgmB.loop = true;
            _bgmB.volume = 0f;

            _activeBgm = _bgmA;
            _fadeOutSource = _bgmA;
            _fadeInSource = _bgmB;

            // SFX 轮询池（9 槽位）
            _sfxPool = new AudioSource[SFX_POOL_SIZE];
            for (int i = 0; i < SFX_POOL_SIZE; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.volume = _sfxVolume;
                _sfxPool[i] = s;
            }
        }

        void Start()
        {
            // —— SFX 加载（Resources 程序化生成优先）——
            if (_customShoot == null) _customShoot = LoadSfx("weapon_shot");
            if (_customPaintClick == null) _customPaintClick = LoadSfx("brush_tap");
            if (_customButtonClick == null) _customButtonClick = LoadSfx("ui_select");
            _confirmClip = LoadSfx("brush_confirm");
            _impactClip = LoadSfx("impact_splat");
            _knockbackClip = LoadSfx("knockback_boing");
            _warningClip = LoadSfx("zone_warning");

            if (_customBgm == null) _customBgm = GenerateBgm();
            if (_customShoot == null) _customShoot = GenerateShoot();
            if (_customKnife == null) _customKnife = GenerateKnife();
            if (_customGrenadeThrow == null) _customGrenadeThrow = GenerateGrenadeThrow();
            if (_customPaintClick == null) _customPaintClick = GenerateClick();
            if (_customButtonClick == null) _customButtonClick = GenerateClick();

            // ★ 新音效：脚步 / 落地 / 命中 / 终结
            _footstepClip = GenerateFootstep();
            _landingClip  = GenerateLanding();
            _hitClip      = GenerateHit();
            _finisherClip = GenerateFinisher();

            // ★ 三首 BGM 从 Resources/Audio/BGM/ 加载
            _clipLobby  = Resources.Load<AudioClip>("Audio/BGM/BGM_Lobby");
            _clipCanvas = Resources.Load<AudioClip>("Audio/BGM/BGM_Canvas");
            _clipBattle = Resources.Load<AudioClip>("Audio/BGM/BGM_Battle");

            // 兜底：如果 Resources 没加载到（Unity 还没导入），退回程序化单 BGM
            if (_clipLobby == null && _clipCanvas == null && _clipBattle == null)
            {
                Debug.LogWarning("[SimpleAudioBootstrap] BGM Resources 未找到，回退到程序化单 BGM。");
                _clipLobby = _customBgm;
                _clipCanvas = _customBgm;
                _clipBattle = _customBgm;
            }
        }

        void Update()
        {
            // ★ 命中音高递增冷却
            if (_comboPitchResetTimer > 0f)
            {
                _comboPitchResetTimer -= Time.unscaledDeltaTime;
                if (_comboPitchResetTimer <= 0f) { _comboPitch = 1f; }
            }

            // ★ Crossfade 推进（用 unscaledDeltaTime，暂停时不卡）
            if (_crossfadeTimer > 0f)
            {
                _crossfadeTimer -= Time.unscaledDeltaTime;
                float t = 1f - Mathf.Clamp01(_crossfadeTimer / _crossfadeTotal);
                // 线性交叉：out 从 vol → 0，in 从 0 → vol
                _fadeOutSource.volume = Mathf.Lerp(BgmDefaultVolume, 0f, t);
                _fadeInSource.volume = Mathf.Lerp(0f, BgmDefaultVolume, t);
                if (_crossfadeTimer <= 0f)
                {
                    // 收尾：完全停止淡出那个，把淡入的变成 active
                    _fadeOutSource.Stop();
                    _fadeOutSource.volume = 0f;
                    _fadeInSource.volume = BgmDefaultVolume;
                    _activeBgm = _fadeInSource;
                    _crossfadeTimer = 0f;
                }
            }

            // ★ 战斗冲刺 pitch 平滑（剩余时间外部设置了 _battlePitchBoost）
            if (_currentStage == BgmStage.Battle)
            {
                float targetPitch = _battlePitchBoost ? BattleSprintPitch : 1.0f;
                if (_activeBgm != null)
                {
                    _activeBgm.pitch = Mathf.MoveTowards(_activeBgm.pitch, targetPitch, 0.4f * Time.unscaledDeltaTime);
                }
            }

            // ★ WebGL 自动播放限制兜底：首次鼠标/按键时确保 BGM 开始
            if (_currentStage != BgmStage.None && _activeBgm != null && !_activeBgm.isPlaying)
            {
                if (Input.GetMouseButtonDown(0) || Input.anyKeyDown)
                {
                    _activeBgm.Play();
                    if (_crossfadeTimer <= 0f) _activeBgm.volume = BgmDefaultVolume;
                }
            }
        }

        // ========== ★ BGM Crossfade 核心 API ==========

        /// <summary>★ 切换 BGM（0.8s 交叉淡入淡出，unscaled 不受时间缩放影响）。</summary>
        private void CrossfadeTo(AudioClip newClip, BgmStage newStage)
        {
            if (newClip == null) return;

            // 如果当前正在 crossfade，先收尾（让旧源彻底停）
            if (_crossfadeTimer > 0f)
            {
                _fadeOutSource.Stop();
                _fadeOutSource.volume = 0f;
            }

            // 确定谁是淡出源、谁是淡入源
            if (_activeBgm == _bgmA || !_bgmA.isPlaying)
            {
                _fadeOutSource = _bgmA;
                _fadeInSource = _bgmB;
            }
            else
            {
                _fadeOutSource = _bgmB;
                _fadeInSource = _bgmA;
            }

            // 给淡入源赋新 clip 并启动
            _fadeInSource.clip = newClip;
            _fadeInSource.pitch = 1.0f;  // pitch 重置
            _fadeInSource.volume = 0f;
            _fadeInSource.Play();

            _crossfadeTotal = BgmCrossfadeDuration;
            _crossfadeTimer = BgmCrossfadeDuration;
            _currentStage = newStage;

            // 同步 activeBgm 引用（Update 末尾 crossfade 收尾会确认）
            _activeBgm = _fadeInSource;
        }

        /// <summary>★ 战斗冲刺 pitch 控制：剩余时间 ≤20s 时外部调用，提升到 1.12f。</summary>
        public static void SetBattleSprintBoost(bool enabled)
        {
            if (_instance != null) _instance._battlePitchBoost = enabled;
        }

        /// <summary>★ 内部：外部静态入口调用的实际切换。</summary>
        public static void PlayBgmStage(BgmStage stage)
        {
            if (_instance == null) return;
            AudioClip clip = null;
            switch (stage)
            {
                case BgmStage.Lobby:  clip = _instance._clipLobby;  break;
                case BgmStage.Canvas: clip = _instance._clipCanvas; break;
                case BgmStage.Battle: clip = _instance._clipBattle; break;
            }
            if (clip != null) _instance.CrossfadeTo(clip, stage);
        }

        // ========== 静态入口（由游戏阶段切换调用） ==========

        /// <summary>封面/大厅显示时调用 → 轻快大厅曲。</summary>
        public static void PlayBgmLobby()  { PlayBgmStage(BgmStage.Lobby);  }

        /// <summary>进入画枪阶段调用 → 柔和 Lo-Fi 画坊曲。</summary>
        public static void PlayBgmCanvas() { PlayBgmStage(BgmStage.Canvas); }

        /// <summary>进入战斗阶段调用 → 活力 Electro-Funk 战斗曲。</summary>
        public static void PlayBgmBattle() { PlayBgmStage(BgmStage.Battle); _instance._battlePitchBoost = false; }

        /// <summary>结算面板弹出时调用 → 切回大厅曲 + 播放欢快结算小号。</summary>
        public static void PlayBgmFinisher()
        {
            PlayBgmStage(BgmStage.Lobby);
            PlayFinisher();  // 结算音效（用现有终结音效合成，清脆咚咔！）
        }

        // ========== 静态 API（由战斗事件直接调用） ==========

        public static void PlayShoot()          { if (_instance) _instance.PlayInternal(_instance._customShoot); }
        public static void PlayKnifeSlash()     { if (_instance) _instance.PlayInternal(_instance._customKnife); }
        public static void PlayGrenadeThrow()   { if (_instance) _instance.PlayInternal(_instance._customGrenadeThrow); }
        public static void PlayPaintClick()     { if (_instance) _instance.PlayInternal(_instance._customPaintClick); }
        public static void PlayButtonClick()    { if (_instance) _instance.PlayInternal(_instance._customButtonClick); }

        static AudioClip LoadSfx(string key)
        {
            return Resources.Load<AudioClip>("ChromaParty/SFX/PB_SFX_" + key + "_v01");
        }

        public static void PlayConfirm() { if (_instance) _instance.PlayInternal(_instance._confirmClip); }
        public static void PlayImpact() { if (_instance) _instance.PlayInternal(_instance._impactClip); }
        public static void PlayKnockback() { if (_instance) _instance.PlayInternal(_instance._knockbackClip); }
        public static void PlayZoneWarning() { if (_instance) _instance.PlayInternal(_instance._warningClip); }

        // ========== ★ 新 Game Feel API ==========

        /// <summary>
        /// 命中音（带音高递增爽感）：
        /// 2 秒内连续命中时 pitch 逐发递增 1.0 → 1.08 → 1.16 → 1.25。
        /// </summary>
        public static void PlayHit()
        {
            if (_instance == null || _instance._hitClip == null) return;
            float pitch = _comboPitch;
            _instance.PlayInternal(_instance._hitClip, pitch);
            // 递增：1.0 → 1.08 → 1.16 → 1.25（上限）
            _comboPitch = Mathf.Min(1.25f, _comboPitch + 0.08f);
            _comboPitchResetTimer = 2f;  // 2 秒没新命中就重置
        }

        /// <summary>终结音效（击杀/轰出界时调用，清脆"咚咔！"）</summary>
        public static void PlayFinisher()
        {
            if (_instance == null || _instance._finisherClip == null) return;
            _instance.PlayInternal(_instance._finisherClip);
            _comboPitch = 1f;  // 终结后重置 combo
        }

        /// <summary>沉重落地音效（FirstPersonPlayerController 刚落地时调用，峰值落速越大音越低沉）</summary>
        public static void PlayLandingFootstep(float peakSpeed)
        {
            if (_instance == null || _instance._landingClip == null) return;
            // 落速越快 pitch 越低（越沉），限幅 0.85~1.15
            float pitch = Mathf.Lerp(1.15f, 0.85f, Mathf.Clamp01(Mathf.InverseLerp(3f, 15f, peakSpeed)));
            _instance.PlayInternal(_instance._landingClip, pitch);
        }

        /// <summary>轻脆脚步声（WeaponRecoilMotion 走路正弦波到波谷时调用）</summary>
        public static void PlayFootstep()
        {
            if (_instance == null || _instance._footstepClip == null) return;
            float pitch = Random.Range(0.92f, 1.08f);  // 随机音高，避免机械重复
            _instance.PlayInternal(_instance._footstepClip, pitch);
        }

        public static void SetBgmVolume(float v)
        {
            if (_instance == null) return;
            float clamped = Mathf.Clamp01(v);
            _instance._bgmVolume = clamped;
            if (_instance._activeBgm != null) _instance._activeBgm.volume = clamped;
        }

        public static void SetSfxVolume(float v)
        {
            if (_instance == null || _instance._sfxPool == null) return;
            float clamped = Mathf.Clamp01(v);
            foreach (var s in _instance._sfxPool) s.volume = clamped;
        }

        void PlayInternal(AudioClip clip)
        {
            if (clip == null) return;
            int idx = _sfxIdx;
            _sfxPool[idx].clip = clip;
            _sfxPool[idx].pitch = 1f;
            _sfxPool[idx].PlayOneShot(clip, _sfxVolume);
            _sfxIdx = (_sfxIdx + 1) % SFX_POOL_SIZE;
        }

        /// <summary>带音高的播放（命中音/落地音等需要 pitch 动态变化的场景）。</summary>
        void PlayInternal(AudioClip clip, float pitch)
        {
            if (clip == null) return;
            int idx = _sfxIdx;
            _sfxPool[idx].clip = clip;
            _sfxPool[idx].pitch = Mathf.Clamp(pitch, 0.5f, 2f);
            _sfxPool[idx].PlayOneShot(clip, _sfxVolume);
            _sfxIdx = (_sfxIdx + 1) % SFX_POOL_SIZE;
        }

        // ========== 程序化合成 ==========

        static AudioClip GenerateBgm()
        {
            const int secs = 4;
            int samples = FREQ * secs;
            var data = new float[samples];

            // C 大调琶音 C-E-G-C 循环，每 0.5s 一个音（8 拍 / 4s）
            float[] arpFreqs = { 261.63f, 329.63f, 392.00f, 523.25f,
                                 392.00f, 329.63f, 293.66f, 261.63f }; // C-E-G-C-G-E-D-C
            const float stepSec = 0.5f;
            int stepSamps = Mathf.RoundToInt(FREQ * stepSec);

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / FREQ;
                int stepIdx = Mathf.Clamp(i / stepSamps, 0, arpFreqs.Length - 1);
                float f = arpFreqs[stepIdx];
                float env = Mathf.Exp(-3f * ((i % stepSamps) / (float)stepSamps));
                float tone = Mathf.Sin(2f * Mathf.PI * f * t) * 0.6f
                           + Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * t)) * 0.25f;
                tone *= env;

                int beatStart = (i % stepSamps);
                if (beatStart < 1500)
                {
                    float bt = beatStart / (float)FREQ;
                    float kickEnv = Mathf.Exp(-120f * bt);
                    float kickF = Mathf.Lerp(80f, 40f, beatStart / 1500f);
                    tone += Mathf.Sin(2f * Mathf.PI * kickF * bt) * kickEnv * 0.9f;
                }

                data[i] = Mathf.Clamp(tone, -1f, 1f) * 0.85f;
            }

            var clip = AudioClip.Create("ProceduralBGM", samples, 1, FREQ, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip GenerateShoot()
        {
            const float dur = 0.15f;
            int samples = Mathf.RoundToInt(FREQ * dur);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / FREQ;
                float k = i / (float)samples;
                float f = Mathf.Lerp(1500f, 500f, k);
                float env = Mathf.Exp(-18f * t);
                float s = Mathf.Sin(2f * Mathf.PI * f * t) * 0.7f
                        + Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * t)) * 0.25f;
                s += Mathf.Sin(2f * Mathf.PI * (f * 2.1f) * t) * 0.15f * env;
                data[i] = Mathf.Clamp(s * env, -1f, 1f);
            }
            var clip = AudioClip.Create("ProceduralShoot", samples, 1, FREQ, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip GenerateKnife()
        {
            // 金属挥砍感：高频 "嗖" + 低频震颤，0.12s 短促
            const float dur = 0.12f;
            int samples = Mathf.RoundToInt(FREQ * dur);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / FREQ;
                float k = i / (float)samples;
                // 高频下滑：3200Hz → 800Hz
                float f = Mathf.Lerp(3200f, 800f, k);
                float env = Mathf.Exp(-25f * t);
                float high = Mathf.Sin(2f * Mathf.PI * f * t) * 0.5f;
                // 金属震颤（方波 + 正弦混声）
                float sq = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 1800f * t)) * 0.25f;
                // 初始冲击噪声
                float noise = i < 200 ? (Random.value * 2f - 1f) * 0.6f : 0f;
                data[i] = Mathf.Clamp((high + sq + noise) * env, -1f, 1f);
            }
            var clip = AudioClip.Create("ProceduralKnife", samples, 1, FREQ, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip GenerateGrenadeThrow()
        {
            // 投掷出手感：低频 "嗖" 上滑 + 短促释放声，0.25s
            const float dur = 0.25f;
            int samples = Mathf.RoundToInt(FREQ * dur);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / FREQ;
                float k = i / (float)samples;
                // 频率上滑：200Hz → 600Hz
                float f = Mathf.Lerp(200f, 600f, k);
                float env = Mathf.Exp(-6f * t);
                float tone = Mathf.Sin(2f * Mathf.PI * f * t) * 0.7f;
                // 中后段加方波 "咔" 感（释放）
                float click = (k > 0.7f && k < 0.75f)
                    ? Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 1200f * t)) * 0.6f
                    : 0f;
                data[i] = Mathf.Clamp((tone + click) * env, -1f, 1f);
            }
            var clip = AudioClip.Create("ProceduralGrenadeThrow", samples, 1, FREQ, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip GenerateClick()
        {
            const float dur = 0.06f;
            int samples = Mathf.RoundToInt(FREQ * dur);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / FREQ;
                float env = Mathf.Exp(-70f * t);
                float sq = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 800f * t)) * 0.6f;
                float lo = Mathf.Sin(2f * Mathf.PI * 220f * t) * 0.3f;
                float noise = i < 80 ? (Random.value * 2f - 1f) * 0.4f : 0f;
                data[i] = Mathf.Clamp((sq + lo + noise) * env, -1f, 1f);
            }
            var clip = AudioClip.Create("ProceduralClick", samples, 1, FREQ, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ========== ★ 新 Game Feel 音效程序化合成 ==========

        /// <summary>轻脆脚步声（短噪声 burst + 高频衰减）。</summary>
        static AudioClip GenerateFootstep()
        {
            const float dur = 0.10f;
            int samples = Mathf.RoundToInt(FREQ * dur);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / FREQ;
                // 噪声 burst + 包络快速衰减
                float env = Mathf.Exp(-45f * t);
                float noise = (Random.value * 2f - 1f) * 0.5f;
                // 高频瞬态：短促"咔"
                float highF = Mathf.Sin(2f * Mathf.PI * 1800f * t) * Mathf.Exp(-60f * t) * 0.3f;
                data[i] = Mathf.Clamp((noise + highF) * env * 0.7f, -1f, 1f);
            }
            var clip = AudioClip.Create("ProceduralFootstep", samples, 1, FREQ, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>沉重落地音效（低频闷响 + 噪声冲击）。</summary>
        static AudioClip GenerateLanding()
        {
            const float dur = 0.22f;
            int samples = Mathf.RoundToInt(FREQ * dur);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / FREQ;
                // 慢衰减包络（落地沉感：0.22s）
                float env = Mathf.Exp(-18f * t);
                // 低频 60Hz 基音 + 中频 180Hz 辅助
                float lowF = Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.7f;
                float midF = Mathf.Sin(2f * Mathf.PI * 180f * t) * Mathf.Exp(-25f * t) * 0.3f;
                // 噪声冲击（前 40ms）
                float noise = i < samples * 0.2f ? (Random.value * 2f - 1f) * 0.4f : 0f;
                data[i] = Mathf.Clamp((lowF + midF + noise) * env * 0.85f, -1f, 1f);
            }
            var clip = AudioClip.Create("ProceduralLanding", samples, 1, FREQ, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>命中音效（尖锐"叮/啪"，支持音高递增）。</summary>
        static AudioClip GenerateHit()
        {
            const float dur = 0.08f;
            int samples = Mathf.RoundToInt(FREQ * dur);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / FREQ;
                float env = Mathf.Exp(-55f * t);
                // 基频 520Hz（中音 E5）+ 三次谐波产生金属感
                float f0 = 520f;
                float tone = Mathf.Sin(2f * Mathf.PI * f0 * t) * 0.7f
                           + Mathf.Sin(2f * Mathf.PI * f0 * 3f * t) * 0.25f;
                // 高频瞬态：短促"啪"
                float high = Mathf.Sin(2f * Mathf.PI * 1400f * t) * Mathf.Exp(-80f * t) * 0.35f;
                data[i] = Mathf.Clamp((tone + high) * env * 0.9f, -1f, 1f);
            }
            var clip = AudioClip.Create("ProceduralHit", samples, 1, FREQ, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>终结音效（清脆"咚咔！"——两段音：先低后高）。</summary>
        static AudioClip GenerateFinisher()
        {
            const float dur = 0.35f;
            int samples = Mathf.RoundToInt(FREQ * dur);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / FREQ;
                // 第一段：咚（0~0.12s，低频 180Hz）
                float env1 = t < 0.12f ? Mathf.Exp(-25f * t) : 0f;
                float low = Mathf.Sin(2f * Mathf.PI * 180f * t) * env1 * 0.7f;

                // 第二段：咔（0.12~0.35s，高频 880Hz）
                float env2 = t >= 0.12f ? Mathf.Exp(-14f * (t - 0.12f)) : 0f;
                float high = Mathf.Sin(2f * Mathf.PI * 880f * t) * env2 * 0.5f;
                float high3 = Mathf.Sin(2f * Mathf.PI * 880f * 2f * t) * env2 * 0.25f;

                data[i] = Mathf.Clamp((low + high + high3) * 0.9f, -1f, 1f);
            }
            var clip = AudioClip.Create("ProceduralFinisher", samples, 1, FREQ, false);
            clip.SetData(data, 0);
            return clip;
        }

#if UNITY_EDITOR
        [MenuItem("PaintBlast/Add Audio System")]
        static void AddAudioSystem()
        {
            var existing = GameObject.Find("AudioSystem");
            GameObject go;
            if (existing != null)
            {
                go = existing;
            }
            else
            {
                go = new GameObject("AudioSystem");
                Undo.RegisterCreatedObjectUndo(go, "Create AudioSystem");
            }
            if (go.GetComponent<SimpleAudioBootstrap>() == null)
            {
                Undo.AddComponent<SimpleAudioBootstrap>(go);
            }
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
        }
#endif
    }
}
