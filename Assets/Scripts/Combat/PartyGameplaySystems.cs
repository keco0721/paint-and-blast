using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using PaintBlast.Core;
using PaintBlast.UI;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 派对积分 / 皇冠 / 空投 / 全场整活事件 —— 4 大娱乐系统一体化承载。
    /// 单例模式，在 RoundFlowController 进入 Combat 阶段时自动启动。
    /// 所有运行时材质走 SafeMaterialFactory，绝不用 DontSave。
    /// </summary>
    public class PartyGameplaySystems : MonoBehaviour
    {
        public static PartyGameplaySystems Instance { get; private set; }

        // ─── 积分表：玩家 + 所有 AI ───
        public Dictionary<string, int> Scores = new Dictionary<string, int>();
        public string CurrentChampion { get; private set; }
        public int CurrentChampionScore { get; private set; }
        public const int ScoreForKoOut = 3;       // 轰出擂台 +3
        public const int ScoreForKill = 1;        // 普通击败 +1
        public const int ScoreForAirdrop = 2;     // 抢空投 +2
        public const int ScoreForCenterTick = 1;  // 中心高台每 3 秒 +1

        // ─── 皇冠 ───
        private GameObject _crownGO;
        private Transform _crownFollow;

        // ─── 空投 ───
        private Coroutine _airdropLoop;
        private List<GameObject> _activeAirdrops = new List<GameObject>();
        public const float AirdropInterval = 45f;

        // ─── 全场整活事件 ───
        private Coroutine _eventLoop;
        public const float EventInterval = 60f;
        public const float EventDuration = 20f;
        public enum ChaosEvent { None, LowGravity, DoubleKnockback, StrongWind }
        public ChaosEvent ActiveEvent { get; private set; } = ChaosEvent.None;
        public float ActiveEventRemaining { get; private set; }
        public Vector3 WindDirection { get; private set; } = Vector3.zero;

        // —— 生命周期 ——

        public static void Ensure()
        {
            if (Instance != null) return;
            var go = new GameObject("PartyGameplaySystems");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<PartyGameplaySystems>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        // —— 启动 / 停止（由 RoundFlowController 调用）——

        public void StartSystems()
        {
            Scores.Clear();
            CurrentChampion = null;
            CurrentChampionScore = 0;
            ActiveEvent = ChaosEvent.None;
            foreach (var a in _activeAirdrops) if (a != null) Destroy(a);
            _activeAirdrops.Clear();
            DestroyCrown();

            // 收集所有参与者
            var player = FindObjectOfType<FirstPersonPlayerController>();
            if (player != null && !Scores.ContainsKey(player.gameObject.name)) Scores[player.gameObject.name] = 0;
            foreach (var ai in FindObjectsOfType<SimpleAvatarCharacter>())
            {
                if (!Scores.ContainsKey(ai.PlayerName)) Scores[ai.PlayerName] = 0;
            }

            // 中心高台积分协程
            StartCoroutine(CenterZoneScoringLoop());

            _airdropLoop = StartCoroutine(AirdropLoop());
            _eventLoop = StartCoroutine(ChaosEventLoop());
        }

        public void StopSystems()
        {
            foreach (var c in new[] { _airdropLoop, _eventLoop }) if (c != null) StopCoroutine(c);
            StopAllCoroutines();
            foreach (var a in _activeAirdrops) if (a != null) Destroy(a);
            _activeAirdrops.Clear();
            DestroyCrown();
            ActiveEvent = ChaosEvent.None;
        }

        // —— 积分接口（由 Combat/AHUD 调用）——

        public void AddScore(string playerName, int amount)
        {
            if (string.IsNullOrEmpty(playerName)) return;
            if (!Scores.ContainsKey(playerName)) Scores[playerName] = 0;
            Scores[playerName] += amount;
            UpdateChampion();
        }

        public IReadOnlyList<(string name, int score)> GetTop3()
        {
            var list = new List<KeyValuePair<string, int>>(Scores);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            var result = new List<(string, int)>();
            for (int i = 0; i < Mathf.Min(3, list.Count); i++) result.Add((list[i].Key, list[i].Value));
            return result;
        }

        private void UpdateChampion()
        {
            string top = null; int topScore = -1;
            foreach (var kv in Scores) if (kv.Value > topScore) { top = kv.Key; topScore = kv.Value; }
            if (top == CurrentChampion && topScore == CurrentChampionScore) return;
            CurrentChampion = top;
            CurrentChampionScore = topScore;
            UpdateCrown();
        }

        // —— 中心高台每 3 秒 +1 ——

        private IEnumerator CenterZoneScoringLoop()
        {
            float timer = 0f;
            while (true)
            {
                timer += Time.deltaTime;
                if (timer >= 3f)
                {
                    timer = 0f;
                    var fp = FindObjectOfType<FirstPersonPlayerController>();
                    if (fp != null && fp.IsAlive)
                    {
                        float dist = Vector3.Distance(fp.transform.position, Vector3.zero);
                        if (dist < 14f) AddScore(fp.gameObject.name, ScoreForCenterTick);
                    }
                    foreach (var ai in FindObjectsOfType<SimpleAvatarCharacter>())
                    {
                        if (ai == null || !ai.IsAlive) continue;
                        float dist = Vector3.Distance(ai.transform.position, Vector3.zero);
                        if (dist < 14f) AddScore(ai.PlayerName, ScoreForCenterTick);
                    }
                }
                yield return null;
            }
        }

        // ────────────────────────────────────────────────────────────────
        // 金皇冠（程序化几何体，挂在当前积分第一的角色 HeadNode 上方）
        // ────────────────────────────────────────────────────────────────

        private void UpdateCrown()
        {
            if (string.IsNullOrEmpty(CurrentChampion)) { DestroyCrown(); return; }

            // 找目标
            Transform target = null;
            var fp = FindObjectOfType<FirstPersonPlayerController>();
            if (fp != null && fp.gameObject.name == CurrentChampion) target = fp.transform;
            if (target == null)
            {
                foreach (var ai in FindObjectsOfType<SimpleAvatarCharacter>())
                {
                    if (ai != null && ai.PlayerName == CurrentChampion)
                    {
                        target = ai.HeadNode != null ? ai.HeadNode : ai.transform;
                        break;
                    }
                }
            }

            if (target == null) { DestroyCrown(); return; }

            if (_crownGO == null) _crownGO = BuildCrown();
            _crownFollow = target;
        }

        private void LateUpdate()
        {
            if (_crownGO != null && _crownFollow != null)
            {
                _crownGO.transform.position = _crownFollow.position + Vector3.up * 1.1f;
                _crownGO.transform.rotation = Quaternion.identity;
                _crownGO.transform.Rotate(0f, Time.time * 60f, 0f);
            }
            if (ActiveEvent == ChaosEvent.StrongWind) ApplyWindTick();
            if (ActiveEventRemaining > 0f) ActiveEventRemaining -= Time.deltaTime;
        }

        private void DestroyCrown()
        {
            if (_crownGO != null) { Destroy(_crownGO); _crownGO = null; }
            _crownFollow = null;
        }

        private static GameObject BuildCrown()
        {
            var crown = new GameObject("ChampionCrown");
            // 底座圆环（3 个 Sphere 拼成三角形）
            Color gold = new Color(1f, 0.85f, 0.15f);
            var mat = SafeMaterialFactory.CreateLitMaterial("Crown_Gold");
            if (mat != null) mat.SetColor("_BaseColor", gold);

            for (int i = 0; i < 3; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                b.transform.SetParent(crown.transform, false);
                float a = i * 120f * Mathf.Deg2Rad;
                b.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.08f, 0f, Mathf.Sin(a) * 0.08f);
                b.transform.localScale = new Vector3(0.12f, 0.12f, 0.12f);
                if (mat != null) b.GetComponent<MeshRenderer>().sharedMaterial = mat;
                Object.Destroy(b.GetComponent<Collider>());
            }
            // 顶部小珠
            var top = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            top.transform.SetParent(crown.transform, false);
            top.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            top.transform.localScale = new Vector3(0.1f, 0.1f, 0.1f);
            if (mat != null) top.GetComponent<MeshRenderer>().sharedMaterial = mat;
            Object.Destroy(top.GetComponent<Collider>());
            return crown;
        }

        // ────────────────────────────────────────────────────────────────
        // 空投礼盒（每 45 秒在当前安全区随机降落）
        // ────────────────────────────────────────────────────────────────

        private IEnumerator AirdropLoop()
        {
            yield return new WaitForSeconds(15f); // 开局 15s 热身才开始投放
            while (true)
            {
                yield return new WaitForSeconds(AirdropInterval);
                float radius = RoundFlowController.Instance != null
                    ? RoundFlowController.Instance.CurrentSafeZoneRadius : 40f;
                float r = Random.Range(6f, Mathf.Max(8f, radius - 6f));
                float angle = Random.Range(0f, 360f);
                Vector3 target = new Vector3(Mathf.Cos(angle * Mathf.Deg2Rad) * r, 0f,
                                             Mathf.Sin(angle * Mathf.Deg2Rad) * r);
                var drop = SpawnAirdrop(target);
                _activeAirdrops.Add(drop);

                // 横幅提示
                var hud = GameFrontendHUD.Instance;
                if (hud != null) hud.ShowAirdropBanner("🎁 彩虹空投已降落！");
            }
        }

        private GameObject SpawnAirdrop(Vector3 target)
        {
            var go = new GameObject("Airdrop_" + Random.Range(0, 999));
            go.transform.position = target + Vector3.up * 25f;

            // 光柱（高 18m 半透明彩柱）
            var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pillar.name = "Beam";
            pillar.transform.SetParent(go.transform, false);
            pillar.transform.localPosition = new Vector3(0f, -12.5f, 0f);
            pillar.transform.localScale = new Vector3(1.4f, 25f, 1.4f);
            pillar.GetComponent<MeshRenderer>().sharedMaterial = SafeMaterialFactory.CreateTransparentMaterial("Airdrop_Beam");
            Object.Destroy(pillar.GetComponent<Collider>());

            // 礼盒本体（Cube + Collider + Trigger）
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Box";
            box.transform.SetParent(go.transform, false);
            box.transform.localScale = new Vector3(0.8f, 0.8f, 0.8f);
            var boxMr = box.GetComponent<MeshRenderer>();
            var boxMat = SafeMaterialFactory.CreateLitMaterial("Airdrop_Box");
            if (boxMat != null) boxMat.SetColor("_BaseColor", new Color(1f, 0.4f, 0.6f));
            boxMr.sharedMaterial = boxMat;
            var boxCol = box.GetComponent<BoxCollider>();
            boxCol.isTrigger = true;
            var pickup = box.AddComponent<AirdropPickup>();
            pickup.owner = go;
            pickup.OnPicked += () =>
            {
                _activeAirdrops.Remove(go);
                Destroy(go);
                var hud = GameFrontendHUD.Instance;
                if (hud != null) hud.ShowAirdropBanner("🎁 抢到空投！+2 分 + Buff！");
            };

            // 降落 + 上下浮动动画
            StartCoroutine(AirdropAnim(go, target));
            return go;
        }

        private IEnumerator AirdropAnim(GameObject go, Vector3 target)
        {
            float fall = 10f;
            while (fall > 0f)
            {
                fall -= Time.deltaTime;
                go.transform.position = Vector3.Lerp(target + Vector3.up * 25f, target + Vector3.up * 1.2f, 1f - fall / 10f);
                yield return null;
            }
            float t = 0f;
            while (go != null)
            {
                t += Time.deltaTime;
                go.transform.position = target + Vector3.up * (1.2f + 0.12f * Mathf.Sin(t * 3f));
                go.transform.Rotate(0f, 60f * Time.deltaTime, 0f);
                yield return null;
            }
        }

        // —— 空投 Buff（一次性随机 3 选 1，持续 15 秒）——

        public enum AirdropBuff { GatlingFrenzy, Bulldozer, SuperSpring }
        public static AirdropBuff RollBuff() => (AirdropBuff)Random.Range(0, 3);

        // ────────────────────────────────────────────────────────────────
        // 全场整活事件（每 60s 轮换，持续 20s）
        // ────────────────────────────────────────────────────────────────

        private IEnumerator ChaosEventLoop()
        {
            yield return new WaitForSeconds(30f); // 开局 30s 热身
            var events = new ChaosEvent[] { ChaosEvent.LowGravity, ChaosEvent.DoubleKnockback, ChaosEvent.StrongWind };
            int idx = 0;
            while (true)
            {
                yield return new WaitForSeconds(EventInterval);
                var e = events[idx % events.Length];
                idx++;
                yield return StartCoroutine(RunChaosEvent(e));
            }
        }

        private IEnumerator RunChaosEvent(ChaosEvent e)
        {
            ActiveEvent = e;
            ActiveEventRemaining = EventDuration;
            ApplyEventStart(e);
            var hud = GameFrontendHUD.Instance;
            if (hud != null)
            {
                string msg = e switch
                {
                    ChaosEvent.LowGravity => "🌙 月球低重力派对！",
                    ChaosEvent.DoubleKnockback => "💥 双倍击飞狂欢！",
                    ChaosEvent.StrongWind => "💨 强风预警！小心被吹下岛！",
                    _ => ""
                };
                hud.ShowShrinkBanner(msg);
            }
            yield return new WaitForSeconds(EventDuration);
            ApplyEventEnd(e);
            ActiveEvent = ChaosEvent.None;
        }

        private void ApplyEventStart(ChaosEvent e)
        {
            switch (e)
            {
                case ChaosEvent.LowGravity:
                    Physics.gravity *= 0.45f;
                    break;
                case ChaosEvent.StrongWind:
                    WindDirection = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)).normalized;
                    break;
            }
        }

        private void ApplyEventEnd(ChaosEvent e)
        {
            switch (e)
            {
                case ChaosEvent.LowGravity:
                    Physics.gravity = new Vector3(0f, -20f, 0f);
                    break;
                case ChaosEvent.StrongWind:
                    WindDirection = Vector3.zero;
                    break;
            }
        }

        public float GetKnockbackMultiplier()
        {
            return ActiveEvent == ChaosEvent.DoubleKnockback ? 2f : 1f;
        }

        private void ApplyWindTick()
        {
            if (WindDirection.sqrMagnitude < 0.01f) return;
            Vector3 force = WindDirection * 1.8f * Time.deltaTime;
            var fp = FindObjectOfType<FirstPersonPlayerController>();
            if (fp != null) fp.AddImpulse(force);
            foreach (var ai in FindObjectsOfType<SimpleAvatarCharacter>())
            {
                var motor = ai.GetComponent<AvatarCombatMotor>();
                if (motor != null) motor.ApplyKnockback(force);
            }
        }
    }

    /// <summary>空投拾取组件（Trigger + 触发 Buff）——挂在空投 Box 上。</summary>
    public class AirdropPickup : MonoBehaviour
    {
        public GameObject owner;
        public System.Action OnPicked;
        private bool _picked;

        private void OnTriggerEnter(Collider other)
        {
            if (_picked) return;
            bool isPlayer = other.GetComponentInParent<FirstPersonPlayerController>() != null;
            bool isAI = other.GetComponentInParent<SimpleAvatarCharacter>() != null;
            if (!isPlayer && !isAI) return;
            _picked = true;
            OnPicked?.Invoke();

            var systems = PartyGameplaySystems.Instance;
            if (systems == null) return;

            // 给拾取者 +2 分
            string name = null;
            var fp = other.GetComponentInParent<FirstPersonPlayerController>();
            if (fp != null) name = fp.gameObject.name;
            else
            {
                var ai = other.GetComponentInParent<SimpleAvatarCharacter>();
                if (ai != null) name = ai.PlayerName;
            }
            if (name != null) systems.AddScore(name, PartyGameplaySystems.ScoreForAirdrop);

            // 随机 Buff
            var buff = PartyGameplaySystems.RollBuff();
            ApplyBuffTo(fp, buff);
            if (fp == null) ApplyBuffTo(other.GetComponentInParent<SimpleAvatarCharacter>(), buff);
        }

        private static void ApplyBuffTo(object target, PartyGameplaySystems.AirdropBuff buff)
        {
            if (target == null) return;
            var go = target is MonoBehaviour mb ? mb.gameObject : target as GameObject;
            if (go == null) return;
            var buffer = go.GetComponent<AirBuffHolder>() ?? go.AddComponent<AirBuffHolder>();
            buffer.Apply(buff, 15f);
        }
    }

    /// <summary>空投 Buff 持有组件：加特林 / 推土机 / 弹簧鞋，持续 15 秒自动恢复。</summary>
    public class AirBuffHolder : MonoBehaviour
    {
        public PartyGameplaySystems.AirdropBuff Buff { get; private set; }
        public float Remaining { get; private set; }
        public bool Active => Remaining > 0f;

        public void Apply(PartyGameplaySystems.AirdropBuff buff, float duration)
        {
            Buff = buff; Remaining = duration;
        }

        private void Update()
        {
            if (Remaining > 0f) Remaining -= Time.deltaTime;
        }

        // 便捷查询（武器系统 / 跳跃系统 每帧读）
        public bool IsGatling => Active && Buff == PartyGameplaySystems.AirdropBuff.GatlingFrenzy;
        public bool IsBulldozer => Active && Buff == PartyGameplaySystems.AirdropBuff.Bulldozer;
        public bool IsSuperSpring => Active && Buff == PartyGameplaySystems.AirdropBuff.SuperSpring;
    }
}
