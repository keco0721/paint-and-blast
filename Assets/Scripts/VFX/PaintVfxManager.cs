using UnityEngine;
using PaintBlast.Config;
using PaintBlast.Core;

namespace PaintBlast.VFX
{
    [DefaultExecutionOrder(-50)]
    public class PaintVfxManager : MonoBehaviour
    {
        public static PaintVfxManager Instance { get; private set; }

        [Header("贴花池")]
        [SerializeField] private int _decalCount = 40;
        [SerializeField] private float _decalOffset = 0.015f;
        [SerializeField] private float _decalSize = 1.1f; // 基础尺寸 0.9~1.4m

        private Texture2D _splatTex;
        private Texture2D _particleDropletTex;
        private Material _decalMat;
        private Material _particleMat;
        private GameObject[] _decals;
        private MeshRenderer[] _decalRenderers;
        private MaterialPropertyBlock _decalBlock;
        private int _decalCursor;

        private ParticleSystem _impactSystem;
        private ParticleSystem.EmitParams _impactParams;

        private ParticleSystem _muzzleSystem;
        private ParticleSystem.EmitParams _muzzleParams;

        private const int ShaderPropBaseColor = 0;

#if UNITY_EDITOR
        [UnityEditor.MenuItem("PaintBlast/Add Paint VFX System")]
        private static void AddToScene()
        {
            GameObject go = GameObject.Find("PaintVfxManager");
            if (go == null)
            {
                go = new GameObject("PaintVfxManager");
                UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Create PaintVfxManager");
            }
            if (go.GetComponent<PaintVfxManager>() == null)
            {
                UnityEditor.Undo.AddComponent<PaintVfxManager>(go);
            }
            UnityEditor.Selection.activeGameObject = go;
        }
#endif

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            _splatTex = GenerateSplatTexture();
            _particleDropletTex = GenerateParticleDropletTexture();

            // 贴花材质：Lit + Alpha 混合透明
            // （安全工厂：Shader 找不到时返回 null，绝不 new Material(null) 抛 ArgumentNullException）
            _decalMat = SafeMaterialFactory.CreateLitMaterial("PaintDecalMaterial");
            if (_decalMat != null)
            {
                SafeMaterialFactory.ApplyTransparent(_decalMat);
                if (_decalMat.HasProperty("_Smoothness")) _decalMat.SetFloat("_Smoothness", 0.3f);
                if (_decalMat.HasProperty("_BaseMap")) _decalMat.SetTexture("_BaseMap", _splatTex);
                if (_decalMat.HasProperty("_MainTex")) _decalMat.SetTexture("_MainTex", _splatTex);
                _decalMat.enableInstancing = false;
                _decalMat.renderQueue = 3000;
            }

            // ★ 粒子材质：改用 Sprites/Default（URP Unlit 不吃 ParticleSystem 的 startColor 顶点色，
            // 换 Sprites/Default 后 6 种颜色命中爆裂粒子会立刻鲜艳显示）
            var spriteMat = new Material(Shader.Find("Sprites/Default"));
            if (spriteMat != null)
            {
                _particleMat = spriteMat;
                if (_particleMat.HasProperty("_MainTex"))
                {
                    _particleMat.SetTexture("_MainTex", _particleDropletTex);
                    _particleMat.SetTexture("_BaseMap", _particleDropletTex);
                }
                _particleMat.renderQueue = 3000;
            }
            else
            {
                // 兜底：如果 Sprites/Default 找不到
                _particleMat = SafeMaterialFactory.CreateTransparentMaterial("PaintParticleMaterial");
                if (_particleMat != null)
                {
                    if (_particleMat.HasProperty("_BaseMap")) _particleMat.SetTexture("_BaseMap", _particleDropletTex);
                    if (_particleMat.HasProperty("_MainTex")) _particleMat.SetTexture("_MainTex", _particleDropletTex);
                    _particleMat.renderQueue = 3000;
                }
            }

            BuildDecalPool();
            BuildImpactSystem();
            BuildMuzzleSystem();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            // 切场景 / 退出时先停掉所有协程，防止 SpawnShockwave 等协程被中断时 mat 泄漏
            StopAllCoroutines();
            if (_splatTex != null) Destroy(_splatTex);
            if (_particleDropletTex != null) Destroy(_particleDropletTex);
            if (_decalMat != null) Destroy(_decalMat);
            if (_particleMat != null) Destroy(_particleMat);
        }

        // ======================== 公开 API ========================

        public void SpawnSplatterDecal(Vector3 pos, Vector3 normal, Color32 color, float scale)
        {
            if (_decals == null || _decalRenderers == null) return;

            int idx = _decalCursor % _decalCount;
            _decalCursor++;

            GameObject d = _decals[idx];
            d.SetActive(true);

            // Quad.fbx 的本地法线是 +Z（forward），不是 +Y（up）。
            // 用 FromToRotation(Vector3.forward, normal) 才能让贴花正确贴平地面/墙面，
            // 原来用 Vector3.up 会导致贴花像草一样竖直插在地里。
            Quaternion rot = Quaternion.FromToRotation(Vector3.forward, normal);
            rot *= Quaternion.AngleAxis(Random.Range(0f, 360f), normal);
            d.transform.SetPositionAndRotation(pos + normal * _decalOffset, rot);

            // 基础尺寸 0.9~1.4m
            float baseScale = Mathf.Clamp(scale, 0.9f, 1.4f);
            d.transform.localScale = Vector3.one * baseScale;

            Color c = new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f);
            // 提高饱和度显示
            c = BoostSaturation(c, 0.25f);
            // 炭黑颜料额外加亮灰边缘，避免纯黑脏点
            if (color.r < 30 && color.g < 30 && color.b < 30)
            {
                c = new Color(Mathf.Clamp01(c.r + 0.18f), Mathf.Clamp01(c.g + 0.18f), Mathf.Clamp01(c.b + 0.18f), c.a);
            }

            _decalBlock.SetColor("_BaseColor", c);
            _decalBlock.SetColor("_Color", c);
            _decalRenderers[idx].SetPropertyBlock(_decalBlock);
        }

        private static void EmitSpread(ParticleSystem ps, ref ParticleSystem.EmitParams ep, int count, float speed, float angleSpread, bool upwardBias = false)
        {
            ep.position = Vector3.zero;
            ep.applyShapeToPosition = false;
            float halfAngle = Mathf.Clamp(angleSpread * 0.5f, 0f, 180f);
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = halfAngle >= 179f
                    ? UnityEngine.Random.onUnitSphere
                    : Quaternion.Euler(
                        UnityEngine.Random.Range(-halfAngle, halfAngle),
                        UnityEngine.Random.Range(-halfAngle, halfAngle),
                        0f) * Vector3.forward;
                float s = speed * UnityEngine.Random.Range(0.65f, 1.35f);
                Vector3 vel = dir.normalized * s;
                if (upwardBias) vel += Vector3.up * 2.2f;
                ep.velocity = vel;
                ps.Emit(ep, 1);
            }
        }

        public void PlayImpactBurst(Vector3 pos, Vector3 normal, Color32 color, string effectType)
        {
            if (_impactSystem == null) return;

            _impactSystem.transform.SetPositionAndRotation(pos,
                Quaternion.FromToRotation(Vector3.forward, normal));

            Color c = new Color(color.r / 255f, color.g / 255f, color.b / 255f, 1f);
            _impactParams.startColor = c;
            _impactParams.startSize = 0.06f;
            _impactParams.startLifetime = 0.55f;
            EmitSpread(_impactSystem, ref _impactParams, 18, 6f, 100f);

            if (string.IsNullOrEmpty(effectType)) return;

            switch (effectType)
            {
                case "Explosion":
                    // 亮红扩张冲击波球 + 28颗大液滴爆裂
                    _impactParams.startColor = new Color(1f, 0.12f, 0.08f, 1f);
                    _impactParams.startSize = 0.18f;
                    _impactParams.startLifetime = 0.5f;
                    EmitSpread(_impactSystem, ref _impactParams, 28, 15f, 180f);
                    StartCoroutine(SpawnShockwave(pos, new Color(1f, 0.15f, 0.1f, 0.88f)));
                    break;

                case "IceSurface":
                    // 冰蓝薄雾粒子 + 偏大扁平反光贴花（贴花在调用侧处理scale放大）
                    _impactParams.startColor = new Color(0.7f, 0.9f, 1f, 0.85f);
                    _impactParams.startSize = 0.1f;
                    _impactParams.startLifetime = 1.0f;
                    EmitSpread(_impactSystem, ref _impactParams, 16, 3f, 360f);
                    break;

                case "BouncePad":
                    // 明黄扩散光环粒子
                    _impactParams.startColor = new Color(1f, 0.95f, 0.15f, 1f);
                    _impactParams.startSize = 0.14f;
                    _impactParams.startLifetime = 0.5f;
                    EmitSpread(_impactSystem, ref _impactParams, 20, 4f, 360f);
                    break;

                case "CorrosionDot":
                    // 向上飘起的翠绿毒液气泡粒子
                    _impactParams.startColor = new Color(0.3f, 0.95f, 0.3f, 0.9f);
                    _impactParams.startSize = 0.08f;
                    _impactParams.startLifetime = 1.5f;
                    EmitSpread(_impactSystem, ref _impactParams, 14, 1.2f, 25f, true);
                    break;

                case "EraseFloorTile":
                    // 柔和白色橡皮擦粉尘消散
                    _impactParams.startColor = new Color(1f, 1f, 1f, 0.85f);
                    _impactParams.startSize = 0.07f;
                    _impactParams.startLifetime = 0.8f;
                    EmitSpread(_impactSystem, ref _impactParams, 16, 2.5f, 360f);
                    break;
            }
        }

        public void PlayMuzzleSplash(Vector3 pos, Vector3 dir, Color32 color)
        {
            if (_muzzleSystem == null) return;

            Quaternion rot = dir.sqrMagnitude > 1e-6f
                ? Quaternion.FromToRotation(Vector3.forward, dir)
                : Quaternion.identity;
            _muzzleSystem.transform.SetPositionAndRotation(pos, rot);

            Color c = new Color(color.r / 255f, color.g / 255f, color.b / 255f, 1f);
            _muzzleParams.startColor = c;
            _muzzleParams.startSize = 0.06f;
            _muzzleParams.startLifetime = 0.3f;
            EmitSpread(_muzzleSystem, ref _muzzleParams, 10, 5f, 45f);
        }

        // ======================== 构建 ========================

        private void BuildDecalPool()
        {
            _decalBlock = new MaterialPropertyBlock();
            _decals = new GameObject[_decalCount];
            _decalRenderers = new MeshRenderer[_decalCount];

            Mesh quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

            for (int i = 0; i < _decalCount; i++)
            {
                GameObject d = new GameObject("Splatter_" + i);
                d.transform.SetParent(transform, false);
                d.SetActive(false);

                MeshFilter mf = d.AddComponent<MeshFilter>();
                mf.sharedMesh = quad;

                MeshRenderer mr = d.AddComponent<MeshRenderer>();
                if (_decalMat != null) mr.sharedMaterial = _decalMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.sortingOrder = 10;

                _decals[i] = d;
                _decalRenderers[i] = mr;
            }
        }

        private void BuildImpactSystem()
        {
            GameObject go = new GameObject("ImpactBurst");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 120;
            main.duration = 1f;
            main.gravityModifier = 1.2f; // 轻微重力，颜料飞溅抛物线

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.05f;
            shape.arc = 360;
            shape.normalOffset = 1f;

            var emission = ps.emission;
            emission.enabled = false;

            // Size over Lifetime：从 1.0 平滑缩至 0
            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, 0f);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            if (_particleMat != null) renderer.sharedMaterial = _particleMat;
            _impactSystem = ps;
        }

        private void BuildMuzzleSystem()
        {
            GameObject go = new GameObject("MuzzleSplash");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 32;
            main.duration = 0.3f;
            main.gravityModifier = 0.8f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 20;
            shape.radius = 0.02f;

            var emission = ps.emission;
            emission.enabled = false;

            // Size over Lifetime：从 1.0 平滑缩至 0
            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, 0f);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            if (_particleMat != null) renderer.sharedMaterial = _particleMat;
            _muzzleSystem = ps;
        }

        // ======================== 颜色工具 ========================

        private static Color BoostSaturation(Color c, float amount)
        {
            float gray = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
            return new Color(
                Mathf.Clamp01(gray + (c.r - gray) * (1f + amount)),
                Mathf.Clamp01(gray + (c.g - gray) * (1f + amount)),
                Mathf.Clamp01(gray + (c.b - gray) * (1f + amount)),
                c.a);
        }

        // ======================== 贴图生成 ========================

        /// <summary>程序化生成 64×64 软边圆形高光液滴 Texture2D</summary>
        private static Texture2D GenerateParticleDropletTexture()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var pixels = new Color32[size * size];
            int cx = size / 2, cy = size / 2;
            float radius = size * 0.38f;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                byte a;
                if (d <= radius)
                {
                    float t = d / radius;
                    a = (byte)(255 * Mathf.SmoothStep(0f, 1f, 1f - t * t));
                }
                else if (d <= radius + 4f)
                {
                    float t = (d - radius) / 4f;
                    a = (byte)(255 * (1f - t) * (1f - t));
                }
                else
                {
                    a = 0;
                }
                pixels[y * size + x] = new Color32(255, 255, 255, a);
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        private static Texture2D GenerateSplatTexture()
        {
            const int size = 128;
            // Alpha8 在 URP+WebGL2 下某些 shader 会把 alpha-only 纹理当成"全透明黑色"——
            // 因为 GLSL sampling 的是 color.rgb，单通道 alpha 纹理 RGB=0 采样成黑。
            // 改用 RGBA32，RGB 全填 255，只在 A 通道写 alpha 值。
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var rng = new System.Random(42);
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 0);

            int cx = size / 2, cy = size / 2;
            // 中心实心圆
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                float r = 40f + (float)rng.NextDouble() * 8f;
                if (d < r) pixels[y * size + x] = new Color32(255, 255, 255, 255);
                else if (d < r + 6f)
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * (1f - (d - r) / 6f)));
            }

            // 随机飞溅液滴
            int blobs = 16;
            for (int b = 0; b < blobs; b++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = 40f + (float)rng.NextDouble() * 35f;
                int bx = cx + (int)(Mathf.Cos(ang) * dist);
                int by = cy + (int)(Mathf.Sin(ang) * dist);
                int br = 4 + rng.Next(0, 8);
                for (int y = Mathf.Max(0, by - br); y < Mathf.Min(size, by + br); y++)
                for (int x = Mathf.Max(0, bx - br); x < Mathf.Min(size, bx + br); x++)
                {
                    float d = Mathf.Sqrt((x - bx) * (x - bx) + (y - by) * (y - by));
                    if (d < br) pixels[y * size + x] = new Color32(255, 255, 255, 255);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        // ======================== 冲击波协程 ========================

        private System.Collections.IEnumerator SpawnShockwave(Vector3 pos, Color shockColor)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.transform.SetPositionAndRotation(pos, Quaternion.identity);
            Object.Destroy(go.GetComponent<Collider>());
            var mr = go.GetComponent<MeshRenderer>();
            // 安全工厂：找不到 Shader 时返回 null，此时跳过材质赋值（用引擎默认材质），绝不抛异常
            var mat = SafeMaterialFactory.CreateTransparentMaterial("PaintShockwaveMaterial");
            if (mat != null)
            {
                SafeMaterialFactory.ApplyColor(mat, (Color32)shockColor);
                mat.renderQueue = 3000;
                if (mr != null) mr.sharedMaterial = mat;
            }

            float t = 0, dur = 0.28f;
            Vector3 start = Vector3.one * 0.15f;
            Vector3 end = Vector3.one * 3f;
            Color sc = shockColor;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = t / dur;
                go.transform.localScale = Vector3.Lerp(start, end, k);
                sc.a = shockColor.a * (1f - k);
                if (mat != null) SafeMaterialFactory.ApplyColor(mat, (Color32)sc);
                yield return null;
            }
            if (mat != null) Destroy(mat);
            Destroy(go);
        }
    }
}
