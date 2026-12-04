using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using PaintBlast.Combat;

namespace PaintBlast.Editor
{
    /// <summary>
    /// 《天空画城 v5 · 直径 240m 开放巨构大地图》派对地图构建器。
    /// ✅ 所有材质走 AssetDatabase.CreateAsset 真正落盘到 Assets/Materials/Arena/*.mat
    /// ✅ 删组件统一用 Object.DestroyImmediate
    /// ✅ 所有 Cylinder 自带 CapsuleCollider → MeshCollider（ReplaceAllCylinderCapsuleColliders）
    /// 入口：PaintBlast/Build Sky Palace Island v5 Arena
    /// </summary>
    public static class ValorantArenaBuilder
    {
        // ═══════════════════════════════════════════════════════════════
        // ★ v5 全部尺寸集中声明（零硬编码）
        // ═══════════════════════════════════════════════════════════════
        const string ROOT = "Sky_Palace_Island_v5";
        const string MatDir = "Assets/Materials/Arena";

        const float SafeZoneInitialRadius = 120f;
        const float IslandRadius = 115f;              // 总直径 240m

        // 三环立体擂台
        const float InnerRingR = 40f;                 // 0→40m 稳固高台 y=+3m
        const float InnerRingY = 3f;
        const float MidRingInner = 40f;               // 40→75m 可擦除方格 y=0
        const float MidRingOuter = 75f;
        const float MidRingY = 0f;
        const float MidRingTileSize = 7f;
        const float OuterRingR = 115f;                // 75→115m 稳固平台 y=0
        const float OuterRingInner = 75f;
        const float OuterRingOuterR = 115f;
        const float OuterRingY = 0f;
        const float RingCubeHeight = 0.8f;
        const float InnerRingCylinderHeight = 1.0f;
        const float BridgeWidth = 5f;

        // 外围悬浮跑酷岛
        const float ParkourDistance = 135f;
        const float ParkourRadius = 10f;
        const float ParkourHeight = 7f;

        // 中央颜料灯塔（拔高至 32m 最高制高点）
        const float LighthouseTotalH = 32f;           // 塔身 4 段：0→8 / 8→16 / 16→24 / 24→32
        const float LighthouseBaseW = 8f;             // 底层 8×8m 四向大拱门
        const float LighthouseShaftW = 5f;            // 塔身柱体 5m 直径
        const float LighthouseTopPlatSize = 6f;       // 顶层皇冠占点台 6m 见方
        const float LighthouseArchW = 5f;             // 拱门宽
        const float LighthouseArchH = 5f;             // 拱门高
        const float LighthouseSpiralRampW = 3f;       // 螺旋坡道宽

        // 北区画架拱门
        const float NorthArchWidth = 36f;
        const float NorthArchDepth = 26f;
        const float NorthArchHeight = 18f;
        const float NorthArchBridgeY = 14f;           // 中层空中廊桥

        // 东区书堡
        const float CastleBaseSize = 22f;
        const float CastleStepH = 4f;                 // 每层 4m 高
        const float CastleStepOffset = 3f;            // 每层阶梯 3m 偏移

        // 西区颜料管滑道谷
        const float PaintTubeValleyW = 42f;
        const float PaintTubeValleyD = 18f;
        const float PitSideDepthY = -4f;              // 两侧下沉坑 Y=-4m
        const float PitBounceForce = 15f;

        // 南区画廊
        const float GallerySize = 16f;
        const float GalleryElevY = 6f;                // 高架栈桥 Y=6m

        // 运动板块
        const float ElevatorTopY = 16f;
        const float ElevatorPeriod = 10f;
        const float LinearBridgeLen = 30f;
        const float LinearPeriod = 8f;
        const float TurntableDiameter = 20f;
        const float TurntableSpeed = 20f;

        // 雾效
        const float FogStart = 130f;
        const float FogEnd = 340f;

        // 运行时材质缓存
        static Material m_paperWarm, m_paperWhite, m_sketchGray, m_dark, m_cloudWhite;
        static Material m_candyRed, m_candyBlue, m_candyYellow, m_candyGreen, m_candyPink;
        static Material m_woodLight, m_woodGray, m_ropeRed, m_bounceYellow, m_stoneGray, m_plaster;
        static Material m_bannerBlue, m_bannerRed;
        static Material m_lighthouseRed, m_lighthouseBlue, m_lighthouseYellow, m_lighthouseGreen;

        // ═══════════════════════════════════════════════════════════════
        // ★ 入口（PaintBlast/Build Sky Palace Island v5 Arena）
        // ═══════════════════════════════════════════════════════════════
        [MenuItem("PaintBlast/Build Sky Palace Island v5 Arena")]
        public static void Build()
        {
            // 1. 销毁旧根
            var oldRoot = GameObject.Find(ROOT);
            if (oldRoot) Object.DestroyImmediate(oldRoot);
            HideIfExists("Sky_Palette_Island"); HideIfExists("Valorant_Arena");

            // 2. 天空 & 雾（线性雾 130→340m）
            ConfigureSkyAndFog();

            // 3. 材质工厂
            EnsureMats();

            var rootGo = new GameObject(ROOT);

            // 4. 外环稳固平台 75→115m y=0（8 扇形 Cube）
            BuildOuterRing(rootGo.transform);

            // 5. 中环可擦除方格 40→75m y=0（DestructibleFloorGrid）
            BuildMidRingEraseable(rootGo.transform);

            // 6. 内环稳固高台 0→40m y=+3m（Cylinder + 换 Collider）
            BuildInnerRing(rootGo.transform);

            // 7. 中央 28m 巨型颜料灯塔 ★ 核心建筑
            BuildCentralLighthouse(rootGo.transform);

            // 8. 北区巨型画架拱门 36×26m 高 18m + 空中廊桥 + 钟摆
            BuildNorthArchWay(rootGo.transform);

            // 9. 东区 22m 错位叠放素描书堡
            BuildEastSketchbookCastle(rootGo.transform);

            // 10. 西区颜料管滑道谷 + 两侧下沉坑
            BuildWestPaintTubeValley(rootGo.transform);

            // 11. 南区 16m 空中画廊高架栈桥 + 立柱掩体群
            BuildSouthGalleryElevated(rootGo.transform);

            // 12. ★ 运动板块（新增）：4 桥 + 4 电梯 + 2 转盘
            BuildMovingPlatforms(rootGo.transform);

            // 13. 外围 4 座浮岛推到 135m + 斜坡桥
            BuildParkourIslands(rootGo.transform);
            BuildSlopeBridges(rootGo.transform);

            // 14. 安全区视觉墙环（同步 SafeZoneInitialRadius=120）
            BuildSafeZoneVisuals(rootGo.transform);

            // 14.5 ★ 新增天际线扩建：4 座蜡笔尖塔 + 3 条高空天桥 + 北区双子塔 + 南区双塔
            BuildPaintbrushSpires(rootGo.transform);
            BuildSkyBridges(rootGo.transform);
            BuildNorthDuoTowers(rootGo.transform);
            BuildSouthTwinTowers(rootGo.transform);

            // 15. 出生点（玩家灯塔北侧 + 8 个 AI 标记点，AI 由 ArenaAvatarSpawner 自行 Spawn）
            BuildSpawnPoints(rootGo.transform);

            // 16. Cylinder → MeshCollider 最终保险
            ReplaceAllCylinderCapsuleColliders(rootGo.transform);

            // 17. 玩家位置：灯塔北侧稳固地面
            var player = GameObject.Find("Player");
            if (player)
            {
                player.transform.position = new Vector3(0f, 5.5f, -18f);
                player.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
            }

            // 18. 同步 RoundFlowController 安全区 + 保存 + 标脏
            var rfc = Object.FindObjectOfType<PaintBlast.Combat.RoundFlowController>();
            if (rfc != null) rfc.ForceSetInitialRadius(SafeZoneInitialRadius);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[ValorantArenaBuilder] ✔ Sky Palace Island v5 (240m 开放巨构) built. Mat saved to " + MatDir);
        }

        private static void HideIfExists(string n) { var go = GameObject.Find(n); if (go) go.SetActive(false); }

        // ═══════════════════════════════════════════════════════════════
        // 天空 & 雾（线性雾 130→340m）
        // ═══════════════════════════════════════════════════════════════
        private static void ConfigureSkyAndFog()
        {
            var cam = Camera.main;
            if (cam != null) { cam.backgroundColor = new Color32(0xB0, 0xD8, 0xF5, 255); cam.clearFlags = CameraClearFlags.SolidColor; }

            var dl = GameObject.Find("Directional Light");
            if (dl == null) { dl = new GameObject("Directional Light"); dl.AddComponent<Light>().type = LightType.Directional; }
            var light = dl.GetComponent<Light>();
            if (light != null)
            {
                light.intensity = 1.3f;
                light.color = new Color32(0xFF, 0xF5, 0xE0, 255);
                light.transform.rotation = Quaternion.Euler(50f, 210f, 0f);
                light.shadows = LightShadows.Soft;
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.85f, 0.90f, 0.96f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color32(0xCF, 0xE6, 0xF8, 255);
            RenderSettings.fogStartDistance = FogStart;
            RenderSettings.fogEndDistance = FogEnd;
        }

        // ═══════════════════════════════════════════════════════════════
        // 外环稳固平台 75→115m y=0 —— 8 扇形 Cube
        // ═══════════════════════════════════════════════════════════════
        private static void BuildOuterRing(Transform root)
        {
            int segs = 8;
            float arc = 360f / segs;
            float ringWidth = OuterRingOuterR - OuterRingInner;  // 40m
            float midRadius = (OuterRingInner + OuterRingOuterR) * 0.5f;  // 95m

            for (int i = 0; i < segs; i++)
            {
                float angle = i * arc + arc * 0.5f;
                float rad = angle * Mathf.Deg2Rad;
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"OuterRing_Seg_{i}";
                seg.transform.SetParent(root, false);
                seg.transform.position = new Vector3(Mathf.Cos(rad) * midRadius, OuterRingY, Mathf.Sin(rad) * midRadius);
                seg.transform.rotation = Quaternion.Euler(0f, -angle, 0f);
                float chord = Mathf.Sin(arc * 0.5f * Mathf.Deg2Rad) * 2f * midRadius;
                // ★ rotation Y=-angle 让 local X=径向、local Z=切向 → scale 必须写 (ringWidth, height, chord)
                seg.transform.localScale = new Vector3(ringWidth, RingCubeHeight, chord);
                seg.GetComponent<MeshRenderer>().sharedMaterial = m_paperWarm;
                Object.DestroyImmediate(seg.GetComponent<Collider>());
                seg.AddComponent<MeshCollider>().convex = false;
            }

            // 外环 4 段警示条纹（浅冰蓝）
            Color32 iceColor = new Color32(173, 216, 230, 255);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f + 45f;
                float rad = a * Mathf.Deg2Rad;
                var slide = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slide.name = $"OuterRing_Stripe_{i}";
                slide.transform.SetParent(root, false);
                slide.transform.position = new Vector3(Mathf.Cos(rad) * midRadius, OuterRingY + 0.02f, Mathf.Sin(rad) * midRadius);
                slide.transform.rotation = Quaternion.Euler(0f, -a, 0f);
                slide.transform.localScale = new Vector3(50f, 0.04f, 8f);
                slide.GetComponent<MeshRenderer>().sharedMaterial = GetSavedMat(iceColor);
                Object.DestroyImmediate(slide.GetComponent<Collider>());
                slide.AddComponent<MeshCollider>().convex = false;
            }

            Debug.Log("[ValorantArenaBuilder] BuildOuterRing: 8 扇形 Cube (75→115m) + 4 警示条纹");
        }

        // ═══════════════════════════════════════════════════════════════
        // 中环可擦除方格 40→75m y=0 —— DestructibleFloorGrid
        // ═══════════════════════════════════════════════════════════════
        private static void BuildMidRingEraseable(Transform root)
        {
            const int maxTiles = 48;
            int tilesBuilt = 0;
            var grid = new GameObject("MidRing_DestructibleGrid");
            grid.transform.SetParent(root, false);
            var dgrid = grid.AddComponent<DestructibleFloorGrid>();
            dgrid.Initialize(MidRingTileSize, new Vector2(0f, MidRingY), MidRingInner, MidRingOuter);

            for (float r = MidRingInner + MidRingTileSize * 0.5f; r < MidRingOuter; r += MidRingTileSize)
            {
                int count = Mathf.Max(6, Mathf.CeilToInt(2f * Mathf.PI * r / MidRingTileSize));
                for (int i = 0; i < count; i++)
                {
                    float angle = (i / (float)count) * Mathf.PI * 2f;
                    Vector3 pos = new Vector3(Mathf.Cos(angle) * r, MidRingY, Mathf.Sin(angle) * r);

                    var tileGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    tileGo.name = $"MidRingTile_{tilesBuilt}";
                    tileGo.transform.SetParent(grid.transform, false);
                    tileGo.transform.position = pos;
                    tileGo.transform.localScale = new Vector3(MidRingTileSize * 0.96f, 0.4f, MidRingTileSize * 0.96f);
                    tileGo.GetComponent<MeshRenderer>().sharedMaterial = m_paperWarm;
                    Object.DestroyImmediate(tileGo.GetComponent<Collider>());
                    tileGo.AddComponent<MeshCollider>().convex = true;

                    dgrid.RegisterTile(tileGo, tilesBuilt);
                    tilesBuilt++;
                    if (tilesBuilt >= maxTiles) break;
                }
                if (tilesBuilt >= maxTiles) break;
            }
            Debug.Log($"[ValorantArenaBuilder] BuildMidRingEraseable: {tilesBuilt}/{maxTiles} 块可擦除方格（40→75m）。");
        }

        // ═══════════════════════════════════════════════════════════════
        // 内环稳固高台 0→40m y=+3m —— Cylinder + 换 Collider
        // ═══════════════════════════════════════════════════════════════
        private static void BuildInnerRing(Transform root)
        {
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "InnerRing_HighPlatform";
            ring.transform.SetParent(root, false);
            ring.transform.position = new Vector3(0f, InnerRingY - InnerRingCylinderHeight * 0.5f, 0f);
            // ★ Unity Cylinder 高度默认 = 2 * localScale.y（center 在 scale.y 处）→ 必须 × 0.5 才是期望高度
            ring.transform.localScale = new Vector3(InnerRingR * 2f, InnerRingCylinderHeight * 0.5f, InnerRingR * 2f);
            ring.GetComponent<MeshRenderer>().sharedMaterial = m_paperWarm;
            ReplaceCylinderCollider(ring);

            // 顶面装饰（素描方格）
            float topY = InnerRingY + 0.02f;
            for (int i = 1; i <= 7; i++)
            {
                var h = GameObject.CreatePrimitive(PrimitiveType.Cube);
                h.name = $"InnerGridH_{i}"; h.transform.SetParent(root, false);
                h.transform.position = new Vector3(0f, topY, -30f + i * 10f);
                h.transform.localScale = new Vector3(InnerRingR * 2f - 2f, 0.02f, 0.15f);
                h.GetComponent<MeshRenderer>().sharedMaterial = m_sketchGray;
                Object.DestroyImmediate(h.GetComponent<Collider>());
            }
            for (int i = 1; i <= 7; i++)
            {
                var v = GameObject.CreatePrimitive(PrimitiveType.Cube);
                v.name = $"InnerGridV_{i}"; v.transform.SetParent(root, false);
                v.transform.position = new Vector3(-30f + i * 10f, topY, 0f);
                v.transform.localScale = new Vector3(0.15f, 0.02f, InnerRingR * 2f - 2f);
                v.GetComponent<MeshRenderer>().sharedMaterial = m_sketchGray;
                Object.DestroyImmediate(v.GetComponent<Collider>());
            }

            // 内环 → 中环 4 向缓坡连接（东西南北）
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f;
                float rad = angle * Mathf.Deg2Rad;
                Vector3 innerEdge = new Vector3(Mathf.Cos(rad) * InnerRingR, InnerRingY, Mathf.Sin(rad) * InnerRingR);
                Vector3 midEdge   = new Vector3(Mathf.Cos(rad) * (MidRingInner + 2f), MidRingY, Mathf.Sin(rad) * (MidRingInner + 2f));
                Vector3 center = (innerEdge + midEdge) * 0.5f;
                float length = Vector3.Distance(innerEdge, midEdge);
                Quaternion rot = Quaternion.LookRotation(midEdge - innerEdge, Vector3.up);

                var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ramp.name = $"InnerRamp_{i}";
                ramp.transform.SetParent(root, false);
                ramp.transform.position = center;
                ramp.transform.rotation = rot;
                // ★ LookRotation 让 Z 轴沿坡道方向 → length 放 Z，BridgeWidth 放 X
                ramp.transform.localScale = new Vector3(BridgeWidth, 0.3f, length);
                ramp.GetComponent<MeshRenderer>().sharedMaterial = m_paperWarm;
                Object.DestroyImmediate(ramp.GetComponent<Collider>());
                ramp.AddComponent<MeshCollider>().convex = false;
            }

            // 中环 → 外环 4 向缓坡连接（斜对角错开）
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f + 45f;
                float rad = angle * Mathf.Deg2Rad;
                // ★ 用 73f → 77f 共 4m 宽衔接，避免 MidRingOuter == OuterRingInner 导致 length=0
                Vector3 midEdge   = new Vector3(Mathf.Cos(rad) * 73f, MidRingY, Mathf.Sin(rad) * 73f);
                Vector3 outerEdge = new Vector3(Mathf.Cos(rad) * 77f, OuterRingY, Mathf.Sin(rad) * 77f);
                Vector3 center = (midEdge + outerEdge) * 0.5f;
                float length = Vector3.Distance(midEdge, outerEdge);
                Quaternion rot = Quaternion.LookRotation(outerEdge - midEdge, Vector3.up);

                var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ramp.name = $"MidToOuterRamp_{i}";
                ramp.transform.SetParent(root, false);
                ramp.transform.position = center;
                ramp.transform.rotation = rot;
                // ★ LookRotation 让 Z 轴沿坡道方向 → length 放 Z
                ramp.transform.localScale = new Vector3(BridgeWidth, 0.3f, length);
                ramp.GetComponent<MeshRenderer>().sharedMaterial = m_paperWarm;
                Object.DestroyImmediate(ramp.GetComponent<Collider>());
                ramp.AddComponent<MeshCollider>().convex = false;
            }

            Debug.Log("[ValorantArenaBuilder] BuildInnerRing: 内环 Cylinder + 4 内环→中环缓坡 + 4 中环→外环缓坡");
        }

        // ═══════════════════════════════════════════════════════════════
        // ★ BuildCentralLighthouse —— 中央 28m 巨型颜料灯塔（核心建筑）
        //   底层四向大拱门 + 螺旋坡道 + 三段塔身 + 皇冠占点台 + PartyBouncyPad
        // ═══════════════════════════════════════════════════════════════
        private static void BuildCentralLighthouse(Transform root)
        {
            var group = new GameObject("CentralLighthouse").transform;
            group.SetParent(root, false);
            group.position = new Vector3(0f, InnerRingY, 0f); // 站在内环稳固高台中心

            // ── 底层四向大拱门（Cube 拼成十字通道，宽 5m 高 5m）──
            // 底层基座 8×8m
            var baseFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseFloor.name = "Lighthouse_BaseFloor";
            baseFloor.transform.SetParent(group, false);
            baseFloor.transform.localPosition = new Vector3(0f, -0.4f, 0f);
            baseFloor.transform.localScale = new Vector3(LighthouseBaseW, 0.2f, LighthouseBaseW);
            baseFloor.GetComponent<MeshRenderer>().sharedMaterial = m_stoneGray;

            // 4 根拱门立柱（支撑上方拱门梁）
            float pillarSize = 1.0f;
            Vector3[] pillarPos = {
                new Vector3(-LighthouseArchW * 0.5f - pillarSize * 0.5f, LighthouseArchH * 0.5f,  LighthouseArchW * 0.5f + pillarSize * 0.5f),
                new Vector3( LighthouseArchW * 0.5f + pillarSize * 0.5f, LighthouseArchH * 0.5f,  LighthouseArchW * 0.5f + pillarSize * 0.5f),
                new Vector3(-LighthouseArchW * 0.5f - pillarSize * 0.5f, LighthouseArchH * 0.5f, -LighthouseArchW * 0.5f - pillarSize * 0.5f),
                new Vector3( LighthouseArchW * 0.5f + pillarSize * 0.5f, LighthouseArchH * 0.5f, -LighthouseArchW * 0.5f - pillarSize * 0.5f),
            };
            for (int i = 0; i < pillarPos.Length; i++)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
                p.name = $"Lighthouse_Pillar_{i}";
                p.transform.SetParent(group, false);
                p.transform.localPosition = pillarPos[i];
                p.transform.localScale = new Vector3(pillarSize, LighthouseArchH, pillarSize);
                p.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;
            }

            // 4 根拱门横梁（东西南北各一条，形成四向通道）
            float beamH = 1.0f;
            Vector3[] beamPos = {
                new Vector3(0f, LighthouseArchH + beamH * 0.5f,  LighthouseArchW * 0.5f + pillarSize * 0.5f),   // 南
                new Vector3(0f, LighthouseArchH + beamH * 0.5f, -LighthouseArchW * 0.5f - pillarSize * 0.5f),   // 北
                new Vector3( LighthouseArchW * 0.5f + pillarSize * 0.5f, LighthouseArchH + beamH * 0.5f, 0f),   // 东
                new Vector3(-LighthouseArchW * 0.5f - pillarSize * 0.5f, LighthouseArchH + beamH * 0.5f, 0f),   // 西
            };
            Vector3[] beamScale = {
                new Vector3(LighthouseArchW + pillarSize * 2f, beamH, pillarSize),
                new Vector3(LighthouseArchW + pillarSize * 2f, beamH, pillarSize),
                new Vector3(pillarSize, beamH, LighthouseArchW + pillarSize * 2f),
                new Vector3(pillarSize, beamH, LighthouseArchW + pillarSize * 2f),
            };
            for (int i = 0; i < beamPos.Length; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.name = $"Lighthouse_ArchBeam_{i}";
                b.transform.SetParent(group, false);
                b.transform.localPosition = beamPos[i];
                b.transform.localScale = beamScale[i];
                b.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;
            }

            // ── 塔身主体（Cylinder ×4，分段不同颜色，自动适配 LighthouseTotalH=32m）──
            // 0~8m（红）/ 8~16m（蓝）/ 16~24m（黄）/ 24~32m（绿皇冠）
            const int Segments = 4;
            float segH = LighthouseTotalH / Segments;           // 8m per segment
            float[] segR = { LighthouseShaftW, LighthouseShaftW * 0.93f, LighthouseShaftW * 0.86f, LighthouseShaftW * 0.8f };
            Material[] segMats = { m_lighthouseRed, m_lighthouseBlue, m_lighthouseYellow, m_lighthouseGreen };
            for (int i = 0; i < Segments; i++)
            {
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                seg.name = $"Lighthouse_Shaft_{i}_{(i+1)*8}";
                seg.transform.SetParent(group, false);
                seg.transform.localPosition = new Vector3(0f, LighthouseArchH + beamH + i * segH + segH * 0.5f, 0f);
                seg.transform.localScale = new Vector3(segR[i], segH * 0.5f, segR[i]);
                seg.GetComponent<MeshRenderer>().sharedMaterial = segMats[i];
                ReplaceCylinderCollider(seg);
            }

            // ── 螺旋坡道（绕塔身 2 圈到顶，25° 斜坡）──
            // 简化实现：8 段 Cube 环绕塔身，每段倾斜上升
            float spiralStartY = LighthouseArchH + beamH; // 从拱门顶开始（约 6m）
            float spiralEndY = LighthouseArchH + beamH + LighthouseTotalH + 0.2f - 0.5f;  // 对齐皇冠台下方
            float spiralHeight = spiralEndY - spiralStartY;  // ~21m
            int spiralSegs = 24;                           // 24 段 = 2 圈
            float spiralRampLen = 8f;                      // 每段长度沿坡道方向
            float spiralAngleDelta = 360f * 2f / spiralSegs;  // 每段 +30°
            float spiralRadius = LighthouseShaftW * 0.5f + LighthouseSpiralRampW * 0.5f + 0.3f;
            float spiralPerRise = spiralHeight / spiralSegs; // 每段上升 ~0.875m

            for (int i = 0; i < spiralSegs; i++)
            {
                float yaw = i * spiralAngleDelta;
                float y = spiralStartY + i * spiralPerRise;
                Vector3 pos = Quaternion.Euler(0f, yaw, 0f) * new Vector3(spiralRadius, y, 0f);
                // 坡度角：arctan(上升/水平前进)
                float horizStep = (spiralAngleDelta * Mathf.Deg2Rad) * spiralRadius; // 沿圆周每段前进的水平距离
                float slopeDeg = Mathf.Atan2(spiralPerRise, horizStep) * Mathf.Rad2Deg;

                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"Lighthouse_Spiral_{i}";
                seg.transform.SetParent(group, false);
                seg.transform.localPosition = pos;
                // 旋转：yaw 对齐半径向外，x 轴倾斜上坡
                seg.transform.localRotation = Quaternion.Euler(-slopeDeg, -yaw, 0f);
                seg.transform.localScale = new Vector3(LighthouseSpiralRampW, 0.3f, spiralRampLen);
                seg.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;
                Object.DestroyImmediate(seg.GetComponent<Collider>());
                seg.AddComponent<MeshCollider>().convex = false;
            }

            // ── 顶层皇冠占点台（Y≈28m）──
            float crownTopY = LighthouseArchH + beamH + LighthouseTotalH; // 塔顶 + beam + 总高
            // 28m + 6m(arch+beam) + 0(offset) 不对——InnerRingY=3 + baseFloor-0.4 + 拱顶5+1 + 28m塔身顶端
            // 重新算：group.position.y = InnerRingY = 3（内环顶面）
            // 基座 top = 3 + (-0.4) + 0.1 = 2.7... 简化让 CrownTop 在 group 本地坐标 = LighthouseTotalH + 1
            float crownLocalY = LighthouseArchH + beamH + LighthouseTotalH + 0.2f;  // ★ 顶层皇冠台 Y=38.2f，绝对不埋在绿塔身里
            var crownPlat = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crownPlat.name = "Lighthouse_CrownPlat";
            crownPlat.transform.SetParent(group, false);
            crownPlat.transform.localPosition = new Vector3(0f, crownLocalY, 0f);
            crownPlat.transform.localScale = new Vector3(LighthouseTopPlatSize, 0.4f, LighthouseTopPlatSize);
            crownPlat.GetComponent<MeshRenderer>().sharedMaterial = m_paperWhite;

            // 皇冠装饰 Cube（四角 + 中央金色小方块）
            Vector3[] crownCorners = {
                new Vector3( LighthouseTopPlatSize * 0.4f, 0.8f,  LighthouseTopPlatSize * 0.4f),
                new Vector3(-LighthouseTopPlatSize * 0.4f, 0.8f,  LighthouseTopPlatSize * 0.4f),
                new Vector3( LighthouseTopPlatSize * 0.4f, 0.8f, -LighthouseTopPlatSize * 0.4f),
                new Vector3(-LighthouseTopPlatSize * 0.4f, 0.8f, -LighthouseTopPlatSize * 0.4f),
                new Vector3(0f, 1.2f, 0f),
            };
            Vector3[] crownSizes = {
                new Vector3(1.2f, 1.2f, 1.2f),
                new Vector3(1.2f, 1.2f, 1.2f),
                new Vector3(1.2f, 1.2f, 1.2f),
                new Vector3(1.2f, 1.2f, 1.2f),
                new Vector3(2.0f, 2.0f, 2.0f),
            };
            for (int i = 0; i < crownCorners.Length; i++)
            {
                var cn = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cn.name = $"Lighthouse_Crown_{i}";
                cn.transform.SetParent(crownPlat.transform, false);
                cn.transform.localPosition = crownCorners[i];
                cn.transform.localScale = crownSizes[i];
                cn.GetComponent<MeshRenderer>().sharedMaterial = m_candyYellow;
            }

            // ── PartyBouncyPad 登顶（中央塔底蹦床，直接弹到顶层台）──
            var bounce = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bounce.name = "Lighthouse_BouncePad";
            bounce.transform.SetParent(group, false);
            bounce.transform.localPosition = new Vector3(LighthouseArchW * 0.5f + pillarSize, 0.2f, 0f);
            bounce.transform.localScale = new Vector3(4f, 0.3f, 4f);
            bounce.GetComponent<MeshRenderer>().sharedMaterial = m_bounceYellow;
            Object.DestroyImmediate(bounce.GetComponent<Collider>());
            bounce.AddComponent<BoxCollider>();
            var bp = bounce.AddComponent<PaintBlast.Combat.PartyBouncyPad>();
            bp.bounceForce = 18f;

            Debug.Log("[ValorantArenaBuilder] BuildCentralLighthouse: 28m 四段颜料灯塔（拱门 + 24 段螺旋坡道 + 皇冠台 + 蹦床）");
        }

        // ═══════════════════════════════════════════════════════════════
        // ★ BuildNorthArchWay —— 北区巨型画架拱门 36×26m 高 18m + 空中廊桥 + 钟摆
        // ═══════════════════════════════════════════════════════════════
        private static void BuildNorthArchWay(Transform root)
        {
            // 位置：内环北侧，刚好在 MidRing 范围
            Vector3 center = new Vector3(0f, MidRingY, MidRingInner + 20f);
            var group = new GameObject("NorthArchWay").transform;
            group.SetParent(root, false);
            group.position = center;

            // 2 根巨型立柱（画架竖杆）
            float legW = 3f;
            Vector3[] legPos = {
                new Vector3(-NorthArchWidth * 0.5f, NorthArchHeight * 0.5f, 0f),
                new Vector3( NorthArchWidth * 0.5f, NorthArchHeight * 0.5f, 0f),
            };
            for (int i = 0; i < legPos.Length; i++)
            {
                var leg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                leg.name = $"NorthArch_Leg_{i}";
                leg.transform.SetParent(group, false);
                leg.transform.localPosition = legPos[i];
                leg.transform.localScale = new Vector3(legW, NorthArchHeight, NorthArchDepth);
                leg.GetComponent<MeshRenderer>().sharedMaterial = m_woodLight;
            }

            // 顶端横梁（画架顶杆）
            var topBeam = GameObject.CreatePrimitive(PrimitiveType.Cube);
            topBeam.name = "NorthArch_TopBeam";
            topBeam.transform.SetParent(group, false);
            topBeam.transform.localPosition = new Vector3(0f, NorthArchHeight + legW * 0.5f, 0f);
            topBeam.transform.localScale = new Vector3(NorthArchWidth + legW, legW, NorthArchDepth);
            topBeam.GetComponent<MeshRenderer>().sharedMaterial = m_woodGray;

            // 中层空中廊桥（Cube 桥长 26m，连接左右立柱间的上层）
            var bridge = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bridge.name = "NorthArch_MidBridge";
            bridge.transform.SetParent(group, false);
            bridge.transform.localPosition = new Vector3(0f, NorthArchBridgeY, 0f);
            bridge.transform.localScale = new Vector3(NorthArchWidth - legW * 2f, 0.4f, NorthArchDepth - 4f);
            bridge.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;
            Object.DestroyImmediate(bridge.GetComponent<Collider>());
            bridge.AddComponent<MeshCollider>().convex = false;

            // 廊桥 4 侧小立柱装饰
            for (int i = 0; i < 6; i++)
            {
                float x = -NorthArchWidth * 0.4f + i * (NorthArchWidth * 0.8f / 5f);
                for (int side = -1; side <= 1; side += 2)
                {
                    var sp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    sp.name = $"NorthArch_BridgePillar_{i}_{side}";
                    sp.transform.SetParent(group, false);
                    sp.transform.localPosition = new Vector3(x, NorthArchBridgeY + 1.0f, side * (NorthArchDepth * 0.5f - 1.0f));
                    sp.transform.localScale = new Vector3(0.3f, 2.0f, 0.3f);
                    sp.GetComponent<MeshRenderer>().sharedMaterial = m_woodGray;
                    Object.DestroyImmediate(sp.GetComponent<Collider>());
                }
            }

            // ── 2 组 SwingPendulum 巨型画笔钟摆（挂在廊桥下）──
            for (int i = 0; i < 2; i++)
            {
                var pendRoot = new GameObject($"NorthArch_Pendulum_{i}").transform;
                pendRoot.SetParent(group, false);
                pendRoot.localPosition = new Vector3((i == 0 ? -10f : 10f), NorthArchBridgeY - 0.5f, 0f);

                // 钟摆悬挂绳（细 Cylinder 当视觉）
                var rope = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                rope.name = "Pendulum_Rope";
                rope.transform.SetParent(pendRoot, false);
                rope.transform.localPosition = new Vector3(0f, -3f, 0f);
                rope.transform.localScale = new Vector3(0.1f, 6f, 0.1f);
                rope.GetComponent<MeshRenderer>().sharedMaterial = m_ropeRed;
                ReplaceCylinderCollider(rope);

                // 画笔头（大 Cube + 触发器）
                var brushHead = GameObject.CreatePrimitive(PrimitiveType.Cube);
                brushHead.name = "Pendulum_BrushHead";
                brushHead.transform.SetParent(pendRoot, false);
                brushHead.transform.localPosition = new Vector3(0f, -6f, 0f);
                brushHead.transform.localScale = new Vector3(2.0f, 2.0f, 2.0f);
                brushHead.GetComponent<MeshRenderer>().sharedMaterial = (i == 0) ? m_candyRed : m_candyBlue;
                Object.DestroyImmediate(brushHead.GetComponent<Collider>());
                var triggerCol = brushHead.AddComponent<BoxCollider>();
                triggerCol.isTrigger = true;

                var mp = pendRoot.gameObject.AddComponent<MovingArenaPlatform>();
                mp.mode = MovingArenaPlatform.PlatformMode.SwingPendulum;
                mp.swingAmplitudeDeg = 40f;
                mp.swingPeriod = 4f;
                mp.swingKnockbackForce = 20f;
            }

            // ── 画架拱门两侧下沉坑 + 蹦床 ──
            BuildPit(root, new Vector3(0f, MidRingY, MidRingInner + 20f - 30f), 10f, PitSideDepthY, PitBounceForce);
            BuildPit(root, new Vector3(0f, MidRingY, MidRingInner + 20f + 30f), 10f, PitSideDepthY, PitBounceForce);

            Debug.Log("[ValorantArenaBuilder] BuildNorthArchWay: 36×26m 画架拱门 + 14m 廊桥 + 2 SwingPendulum 钟摆");
        }

        // ═══════════════════════════════════════════════════════════════
        // ★ BuildEastSketchbookCastle —— 东区 22m 错位叠放素描书堡
        //   每层 4m 高，每层阶梯 3m 偏移 + 内部 4×4×3 藏身暗室 + 1m 入口遮挡
        // ═══════════════════════════════════════════════════════════════
        private static void BuildEastSketchbookCastle(Transform root)
        {
            Vector3 center = new Vector3(MidRingInner + 25f, MidRingY, 0f);  // 东区 x=65
            var group = new GameObject("EastSketchbookCastle").transform;
            group.SetParent(root, false);
            group.position = center;

            // 阶梯天台：底层最大，向上每层缩小并偏移
            int floors = 4;
            float floorY;
            float floorDepth = CastleBaseSize;
            float floorWidth = CastleBaseSize;
            Vector2 offsetAccum = Vector2.zero;

            for (int i = 0; i < floors; i++)
            {
                var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slab.name = $"Castle_Floor_{i}";
                slab.transform.SetParent(group, false);
                slab.transform.localPosition = new Vector3(offsetAccum.x, CastleStepH * 0.5f + i * CastleStepH, offsetAccum.y);
                slab.transform.localScale = new Vector3(floorWidth, CastleStepH, floorDepth);
                // 每层不同颜色的素描纸
                Material[] castleMats = { m_paperWhite, m_paperWarm, m_sketchGray, m_candyBlue };
                slab.GetComponent<MeshRenderer>().sharedMaterial = castleMats[i % castleMats.Length];

                // 层顶部的小矮墙掩体（每层 4 侧）
                float wallY = CastleStepH * 0.5f + i * CastleStepH + CastleStepH * 0.5f + 0.5f;
                float wallH = 1.2f;
                float wallThk = 0.3f;
                // 前后墙
                var wFront = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wFront.name = $"Castle_FrontWall_{i}";
                wFront.transform.SetParent(group, false);
                wFront.transform.localPosition = new Vector3(offsetAccum.x, wallY, offsetAccum.y + floorDepth * 0.5f - wallThk * 0.5f);
                wFront.transform.localScale = new Vector3(floorWidth, wallH, wallThk);
                wFront.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;

                var wBack = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wBack.name = $"Castle_BackWall_{i}";
                wBack.transform.SetParent(group, false);
                wBack.transform.localPosition = new Vector3(offsetAccum.x, wallY, offsetAccum.y - floorDepth * 0.5f + wallThk * 0.5f);
                wBack.transform.localScale = new Vector3(floorWidth, wallH, wallThk);
                wBack.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;

                // 左右墙（留 1m 入口缺口）
                float doorGap = 1.0f;
                var wL1 = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wL1.name = $"Castle_LeftWall1_{i}";
                wL1.transform.SetParent(group, false);
                wL1.transform.localPosition = new Vector3(offsetAccum.x - floorWidth * 0.5f + wallThk * 0.5f, wallY, offsetAccum.y);
                wL1.transform.localScale = new Vector3(wallThk, wallH, floorDepth * 0.5f - doorGap * 0.5f);
                wL1.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;

                var wL2 = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wL2.name = $"Castle_LeftWall2_{i}";
                wL2.transform.SetParent(group, false);
                wL2.transform.localPosition = new Vector3(offsetAccum.x - floorWidth * 0.5f + wallThk * 0.5f, wallY, offsetAccum.y - floorDepth * 0.25f - doorGap * 0.5f);
                wL2.transform.localScale = new Vector3(wallThk, wallH, floorDepth * 0.5f - doorGap * 0.5f);
                wL2.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;

                var wR1 = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wR1.name = $"Castle_RightWall1_{i}";
                wR1.transform.SetParent(group, false);
                wR1.transform.localPosition = new Vector3(offsetAccum.x + floorWidth * 0.5f - wallThk * 0.5f, wallY, offsetAccum.y);
                wR1.transform.localScale = new Vector3(wallThk, wallH, floorDepth * 0.5f - doorGap * 0.5f);
                wR1.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;

                var wR2 = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wR2.name = $"Castle_RightWall2_{i}";
                wR2.transform.SetParent(group, false);
                wR2.transform.localPosition = new Vector3(offsetAccum.x + floorWidth * 0.5f - wallThk * 0.5f, wallY, offsetAccum.y - floorDepth * 0.25f - doorGap * 0.5f);
                wR2.transform.localScale = new Vector3(wallThk, wallH, floorDepth * 0.5f - doorGap * 0.5f);
                wR2.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;

                // 入口遮挡 Cube（矮墙挡住从外面看到内部 4×4×3 暗室）
                var doorBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                doorBlock.name = $"Castle_DoorBlock_{i}";
                doorBlock.transform.SetParent(group, false);
                doorBlock.transform.localPosition = new Vector3(offsetAccum.x - floorWidth * 0.5f - 0.5f, CastleStepH * 0.5f + i * CastleStepH + 1.0f, offsetAccum.y);
                doorBlock.transform.localScale = new Vector3(1.0f, 2.0f, 2.0f);
                doorBlock.GetComponent<MeshRenderer>().sharedMaterial = m_sketchGray;

                // 向上偏移并缩小
                offsetAccum += new Vector2(CastleStepOffset, CastleStepOffset * 0.5f);
                floorWidth -= CastleStepOffset * 1.5f;
                floorDepth -= CastleStepOffset * 1.0f;
            }

            Debug.Log("[ValorantArenaBuilder] BuildEastSketchbookCastle: 22m 4 层错位书堡 + 每层掩体暗室");
        }

        // ═══════════════════════════════════════════════════════════════
        // ★ BuildWestPaintTubeValley —— 西区颜料管滑道谷 + 两侧下沉坑
        //   颜料管滑道（多个 Cylinder 斜放 20°）+ 两侧下沉坑 Y=-4m + 蹦床
        // ═══════════════════════════════════════════════════════════════
        private static void BuildWestPaintTubeValley(Transform root)
        {
            Vector3 center = new Vector3(-(MidRingInner + 25f), MidRingY, 0f);  // 西区 x=-65
            var group = new GameObject("WestPaintTubeValley").transform;
            group.SetParent(root, false);
            group.position = center;

            // 滑道谷地面（倾斜 20° 沿东西方向，让颜料管自然滚落）
            var slopeFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slopeFloor.name = "Valley_SlopeFloor";
            slopeFloor.transform.SetParent(group, false);
            slopeFloor.transform.localPosition = new Vector3(0f, -3f, 0f);
            slopeFloor.transform.localRotation = Quaternion.Euler(-20f, 0f, 0f);
            slopeFloor.transform.localScale = new Vector3(PaintTubeValleyW, 0.3f, PaintTubeValleyD);
            slopeFloor.GetComponent<MeshRenderer>().sharedMaterial = m_paperWarm;
            Object.DestroyImmediate(slopeFloor.GetComponent<Collider>());
            slopeFloor.AddComponent<MeshCollider>().convex = false;

            // 多个颜料管 Cylinder（斜放 20°，模拟颜料管滚落轨道）
            int tubeCount = 6;
            Material[] tubeMats = { m_candyRed, m_candyBlue, m_candyYellow, m_candyGreen, m_candyPink, m_lighthouseBlue };
            for (int i = 0; i < tubeCount; i++)
            {
                float z = -PaintTubeValleyD * 0.45f + i * (PaintTubeValleyD * 0.9f / (tubeCount - 1));
                var tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tube.name = $"Valley_PaintTube_{i}";
                tube.transform.SetParent(group, false);
                tube.transform.localPosition = new Vector3(0f, -2.8f, z);
                tube.transform.localRotation = Quaternion.Euler(20f, 0f, 90f);
                tube.transform.localScale = new Vector3(0.8f, 10f, 0.8f);
                tube.GetComponent<MeshRenderer>().sharedMaterial = tubeMats[i % tubeMats.Length];
                ReplaceCylinderCollider(tube);

                // 颜料管两侧护栏
                for (int side = -1; side <= 1; side += 2)
                {
                    var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    rail.name = $"Valley_PaintTubeRail_{i}_{side}";
                    rail.transform.SetParent(group, false);
                    rail.transform.localPosition = new Vector3(0f, -2.2f, z + side * 1.5f);
                    rail.transform.localRotation = Quaternion.Euler(-20f, 0f, 0f);
                    rail.transform.localScale = new Vector3(15f, 0.2f, 0.3f);
                    rail.GetComponent<MeshRenderer>().sharedMaterial = m_woodGray;
                    Object.DestroyImmediate(rail.GetComponent<Collider>());
                }
            }

            // 两侧下沉坑（西区滑道谷的南北两侧）
            BuildPit(root, new Vector3(-(MidRingInner + 25f), MidRingY, 15f), 12f, PitSideDepthY, PitBounceForce);
            BuildPit(root, new Vector3(-(MidRingInner + 25f), MidRingY, -15f), 12f, PitSideDepthY, PitBounceForce);

            Debug.Log("[ValorantArenaBuilder] BuildWestPaintTubeValley: 42×18m 颜料管滑道谷 + 6 Cylinder + 2 下沉坑");
        }

        // ═══════════════════════════════════════════════════════════════
        // ★ BuildSouthGalleryElevated —— 南区 16m 空中画廊高架栈桥 + 立柱掩体群
        // ═══════════════════════════════════════════════════════════════
        private static void BuildSouthGalleryElevated(Transform root)
        {
            Vector3 center = new Vector3(0f, MidRingY, -(MidRingInner + 25f));  // 南区 z=-65
            var group = new GameObject("SouthGalleryElevated").transform;
            group.SetParent(root, false);
            group.position = center;

            // 高架栈桥（16×3m 桥面，架在 6m 高空）
            var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.name = "Gallery_Deck";
            deck.transform.SetParent(group, false);
            deck.transform.localPosition = new Vector3(0f, GalleryElevY, 0f);
            deck.transform.localScale = new Vector3(GallerySize, 0.3f, GallerySize * 0.4f);
            deck.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;
            Object.DestroyImmediate(deck.GetComponent<Collider>());
            deck.AddComponent<MeshCollider>().convex = false;

            // 栈桥 4 根立柱（支撑到地面）
            Vector3[] colPos = {
                new Vector3(-GallerySize * 0.4f,  GalleryElevY * 0.5f, -GallerySize * 0.15f),
                new Vector3( GallerySize * 0.4f,  GalleryElevY * 0.5f, -GallerySize * 0.15f),
                new Vector3(-GallerySize * 0.4f,  GalleryElevY * 0.5f,  GallerySize * 0.15f),
                new Vector3( GallerySize * 0.4f,  GalleryElevY * 0.5f,  GallerySize * 0.15f),
            };
            for (int i = 0; i < colPos.Length; i++)
            {
                var col = GameObject.CreatePrimitive(PrimitiveType.Cube);
                col.name = $"Gallery_Column_{i}";
                col.transform.SetParent(group, false);
                col.transform.localPosition = colPos[i];
                col.transform.localScale = new Vector3(0.8f, GalleryElevY, 0.8f);
                col.GetComponent<MeshRenderer>().sharedMaterial = m_stoneGray;
            }

            // 桥面 4 侧小护栏（装饰）
            for (int side = -1; side <= 1; side += 2)
            {
                var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rail.name = $"Gallery_Rail_{side}";
                rail.transform.SetParent(group, false);
                rail.transform.localPosition = new Vector3(0f, GalleryElevY + 0.6f, side * (GallerySize * 0.2f + 0.15f));
                rail.transform.localScale = new Vector3(GallerySize - 1f, 1.0f, 0.15f);
                rail.GetComponent<MeshRenderer>().sharedMaterial = m_woodLight;
                Object.DestroyImmediate(rail.GetComponent<Collider>());
            }

            // ── 立柱掩体群（地面 6 个 Cube 掩体，散布在画廊下方）──
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad;
                var cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cover.name = $"Gallery_GroundCover_{i}";
                cover.transform.SetParent(group, false);
                cover.transform.localPosition = new Vector3(Mathf.Cos(a) * 10f, 1.0f, Mathf.Sin(a) * 10f - 3f);
                cover.transform.localScale = new Vector3(2.5f, 2.0f, 2.5f);
                Material[] coverMats = { m_candyRed, m_candyBlue, m_candyYellow, m_candyGreen, m_candyPink, m_bannerBlue };
                cover.GetComponent<MeshRenderer>().sharedMaterial = coverMats[i % coverMats.Length];
            }

            Debug.Log("[ValorantArenaBuilder] BuildSouthGalleryElevated: 16m 空中画廊 Y=6m + 4 立柱 + 6 地面掩体");
        }

        // ═══════════════════════════════════════════════════════════════
        // ★ BuildMovingPlatforms —— 4 LinearPingPong 桥 + 4 VerticalElevator + 2 RotateTurntable
        //   全部挂 MovingArenaPlatform 组件
        // ═══════════════════════════════════════════════════════════════
        private static void BuildMovingPlatforms(Transform root)
        {
            var mpRoot = new GameObject("MovingPlatforms").transform;
            mpRoot.SetParent(root, false);

            // ── 4 条 LinearPingPong 往返空中画板桥（主岛 ↔ 外围）──
            // 方向：东南西北
            Vector3[] bridgeDirs = {
                new Vector3(1f, 0f, 0f),   // 东
                new Vector3(-1f, 0f, 0f),  // 西
                new Vector3(0f, 0f, 1f),   // 北
                new Vector3(0f, 0f, -1f),  // 南
            };
            Vector3[] bridgeOrigins = {
                new Vector3(MidRingOuter + 2f, MidRingY + 1.5f, 0f),     // 东起点
                new Vector3(-(MidRingOuter + 2f), MidRingY + 1.5f, 0f),  // 西起点
                new Vector3(0f, MidRingY + 1.5f, MidRingOuter + 2f),     // 北起点
                new Vector3(0f, MidRingY + 1.5f, -(MidRingOuter + 2f)), // 南起点
            };

            for (int i = 0; i < 4; i++)
            {
                var bridge = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bridge.name = $"LinearBridge_{i}";
                bridge.transform.SetParent(mpRoot, false);
                bridge.transform.position = bridgeOrigins[i];
                // 方向：沿桥指向外侧（+X / -X / +Z / -Z）
                Vector3 lookTarget = bridgeOrigins[i] + bridgeDirs[i] * LinearBridgeLen * 0.5f;
                bridge.transform.rotation = Quaternion.LookRotation(bridgeDirs[i]);
                bridge.transform.localScale = new Vector3(BridgeWidth, 0.5f, LinearBridgeLen);
                bridge.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;
                Object.DestroyImmediate(bridge.GetComponent<Collider>());
                bridge.AddComponent<BoxCollider>();

                var mp = bridge.AddComponent<MovingArenaPlatform>();
                mp.mode = MovingArenaPlatform.PlatformMode.LinearPingPong;
                mp.linearAxis = bridgeDirs[i];  // 沿桥方向往返
                mp.linearAmplitude = LinearBridgeLen * 0.5f;
                mp.linearPeriod = LinearPeriod;
            }

            // ── 4 座 VerticalElevator 升降电梯柱（内环 4 象限 0→16m）──
            Vector3[] elevatorPoses = {
                new Vector3( InnerRingR * 0.6f, 0f,  InnerRingR * 0.6f),   // NE
                new Vector3(-InnerRingR * 0.6f, 0f,  InnerRingR * 0.6f),   // NW
                new Vector3( InnerRingR * 0.6f, 0f, -InnerRingR * 0.6f),   // SE
                new Vector3(-InnerRingR * 0.6f, 0f, -InnerRingR * 0.6f),   // SW
            };
            for (int i = 0; i < 4; i++)
            {
                var elev = GameObject.CreatePrimitive(PrimitiveType.Cube);
                elev.name = $"Elevator_{i}";
                elev.transform.SetParent(mpRoot, false);
                elev.transform.position = new Vector3(elevatorPoses[i].x, InnerRingY + 0.4f, elevatorPoses[i].z);
                elev.transform.localScale = new Vector3(3.0f, 0.8f, 3.0f);
                elev.GetComponent<MeshRenderer>().sharedMaterial = m_bounceYellow;
                Object.DestroyImmediate(elev.GetComponent<Collider>());
                elev.AddComponent<BoxCollider>();

                var mp = elev.AddComponent<MovingArenaPlatform>();
                mp.mode = MovingArenaPlatform.PlatformMode.VerticalElevator;
                mp.elevatorTopY = ElevatorTopY;
                mp.elevatorBottomY = 0f;  // 相对于 elevator 本地 position.y（已设在 InnerRingY+0.4）
                mp.elevatorPeriod = ElevatorPeriod;
            }

            // ── 2 座 RotateTurntable 自转调色盘转盘（东北 + 西南）──
            Vector3[] turntablePoses = {
                new Vector3(MidRingInner + 20f, MidRingY + 0.4f, MidRingInner + 20f),   // 东北 MidRing 区
                new Vector3(-(MidRingInner + 20f), MidRingY + 0.4f, -(MidRingInner + 20f)),  // 西南
            };
            Material[] ttMats = { m_candyRed, m_candyBlue };
            for (int i = 0; i < 2; i++)
            {
                var tt = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tt.name = $"Turntable_{i}";
                tt.transform.SetParent(mpRoot, false);
                tt.transform.position = turntablePoses[i];
                tt.transform.localScale = new Vector3(TurntableDiameter, 0.4f, TurntableDiameter);
                tt.GetComponent<MeshRenderer>().sharedMaterial = ttMats[i];
                ReplaceCylinderCollider(tt);

                var mp = tt.AddComponent<MovingArenaPlatform>();
                mp.mode = MovingArenaPlatform.PlatformMode.RotateTurntable;
                mp.turntableSpeedDeg = TurntableSpeed;
            }

            Debug.Log("[ValorantArenaBuilder] BuildMovingPlatforms: 4 LinearPingPong 桥 + 4 VerticalElevator + 2 RotateTurntable");
        }

        // ═══════════════════════════════════════════════════════════════
        // ★ BuildPit —— 通用下沉坑辅助（带 PartyBouncyPad）
        // ═══════════════════════════════════════════════════════════════
        private static void BuildPit(Transform root, Vector3 center, float size, float depthY, float bounceForce)
        {
            string name = $"Pit_{center.x:F0}_{center.z:F0}";
            var pitGroup = new GameObject(name).transform;
            pitGroup.SetParent(root, false);
            pitGroup.position = center;

            float wallThickness = 0.8f;
            float wallHeight = -depthY;  // 坑的深度 = 顶面 Y(0) - 底面 Y(depthY)

            // 4 侧斜挡墙（倾斜朝内）
            for (int i = 0; i < 4; i++)
            {
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = $"Pit_Wall_{i}";
                wall.transform.SetParent(pitGroup, false);

                if (i == 0)      // +X
                {
                    wall.transform.localPosition = new Vector3(size * 0.5f - wallThickness * 0.5f, depthY * 0.5f, 0f);
                    wall.transform.localRotation = Quaternion.Euler(0f, 0f, -25f);
                    wall.transform.localScale = new Vector3(wallThickness, wallHeight, size);
                }
                else if (i == 1) // -X
                {
                    wall.transform.localPosition = new Vector3(-size * 0.5f + wallThickness * 0.5f, depthY * 0.5f, 0f);
                    wall.transform.localRotation = Quaternion.Euler(0f, 0f, 25f);
                    wall.transform.localScale = new Vector3(wallThickness, wallHeight, size);
                }
                else if (i == 2) // +Z
                {
                    wall.transform.localPosition = new Vector3(0f, depthY * 0.5f, size * 0.5f - wallThickness * 0.5f);
                    wall.transform.localRotation = Quaternion.Euler(25f, 0f, 0f);
                    wall.transform.localScale = new Vector3(size, wallHeight, wallThickness);
                }
                else             // -Z
                {
                    wall.transform.localPosition = new Vector3(0f, depthY * 0.5f, -size * 0.5f + wallThickness * 0.5f);
                    wall.transform.localRotation = Quaternion.Euler(-25f, 0f, 0f);
                    wall.transform.localScale = new Vector3(size, wallHeight, wallThickness);
                }
                wall.GetComponent<MeshRenderer>().sharedMaterial = m_stoneGray;
            }

            // 坑底 PartyBouncyPad
            var bounce = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bounce.name = "Pit_BouncePad";
            bounce.transform.SetParent(pitGroup, false);
            bounce.transform.localPosition = new Vector3(0f, depthY + 0.15f, 0f);
            bounce.transform.localScale = new Vector3(3f, 0.3f, 3f);
            bounce.GetComponent<MeshRenderer>().sharedMaterial = m_bounceYellow;
            Object.DestroyImmediate(bounce.GetComponent<Collider>());
            bounce.AddComponent<BoxCollider>();
            var pb = bounce.AddComponent<PaintBlast.Combat.PartyBouncyPad>();
            pb.bounceForce = bounceForce;
        }

        // ═══════════════════════════════════════════════════════════════
        // 外围悬浮跑酷岛 135m / 7m 高
        // ═══════════════════════════════════════════════════════════════
        private static void BuildParkourIslands(Transform root)
        {
            Vector2[] poses = {
                new Vector2(ParkourDistance, 0f),
                new Vector2(-ParkourDistance, 0f),
                new Vector2(0f, ParkourDistance),
                new Vector2(0f, -ParkourDistance),
            };
            Color[] cols = {
                new Color32(0xFF, 0x3B, 0x30, 255),
                new Color32(0x00, 0x7A, 0xFF, 255),
                new Color32(0xFF, 0xCC, 0x00, 255),
                new Color32(0x34, 0xC7, 0x59, 255),
            };

            for (int i = 0; i < 4; i++)
            {
                var island = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                island.name = $"ParkourIsland_{i}";
                island.transform.SetParent(root, false);
                island.transform.position = new Vector3(poses[i].x, ParkourHeight - 0.25f, poses[i].y);
                island.transform.localScale = new Vector3(ParkourRadius * 2f, 0.5f, ParkourRadius * 2f);
                island.GetComponent<MeshRenderer>().sharedMaterial = GetSavedMat(cols[i]);
                ReplaceCylinderCollider(island);

                var top = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                top.name = "Top";
                top.transform.SetParent(island.transform, false);
                top.transform.localPosition = new Vector3(0f, 0.03f, 0f);
                top.transform.localScale = new Vector3(0.96f, 0.03f, 0.96f);
                top.GetComponent<MeshRenderer>().sharedMaterial = m_paperWhite;
                Object.DestroyImmediate(top.GetComponent<Collider>());

                // 安全护栏
                for (int s = 0; s < 12; s++)
                {
                    float a = (s / 12f) * Mathf.PI * 2f;
                    var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pillar.name = $"Pillar_{s}";
                    pillar.transform.SetParent(island.transform, false);
                    pillar.transform.localPosition = new Vector3(Mathf.Cos(a) * (ParkourRadius - 1.0f), 0.5f, Mathf.Sin(a) * (ParkourRadius - 1.0f));
                    pillar.transform.localScale = new Vector3(0.3f, 0.8f, 0.3f);
                    pillar.GetComponent<MeshRenderer>().sharedMaterial = m_stoneGray;
                    Object.DestroyImmediate(pillar.GetComponent<Collider>());
                }
            }
            Debug.Log("[ValorantArenaBuilder] BuildParkourIslands: 4 座 10m 半径悬浮岛 @ 135m / 7m");
        }

        // ═══════════════════════════════════════════════════════════════
        // 斜坡桥 外环 → 外围岛
        // ═══════════════════════════════════════════════════════════════
        private static void BuildSlopeBridges(Transform root)
        {
            float mainTopY = OuterRingY + RingCubeHeight * 0.5f;
            float parkourTopY = ParkourHeight;

            Vector3[,] endpoints = {
                { new Vector3(OuterRingOuterR, mainTopY, 0f), new Vector3(ParkourDistance - ParkourRadius, parkourTopY, 0f) },
                { new Vector3(-OuterRingOuterR, mainTopY, 0f), new Vector3(-(ParkourDistance - ParkourRadius), parkourTopY, 0f) },
                { new Vector3(0f, mainTopY, OuterRingOuterR), new Vector3(0f, parkourTopY, ParkourDistance - ParkourRadius) },
                { new Vector3(0f, mainTopY, -OuterRingOuterR), new Vector3(0f, parkourTopY, -(ParkourDistance - ParkourRadius)) },
            };

            for (int b = 0; b < endpoints.GetLength(0); b++)
            {
                Vector3 from = endpoints[b, 0];
                Vector3 to = endpoints[b, 1];
                Vector3 delta = to - from;
                float length = delta.magnitude;
                int steps = Mathf.Max(30, Mathf.RoundToInt(length / 3f));
                float stepLen = length / steps;
                float horizAngle = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                float slopeAngle = Mathf.Atan2(delta.y, Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z)) * Mathf.Rad2Deg;

                var br = new GameObject($"Bridge_{b}").transform;
                br.SetParent(root, false);

                for (int s = 0; s < steps; s++)
                {
                    float t = (s + 0.5f) / steps;
                    Vector3 c = Vector3.Lerp(from, to, t);
                    var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    slab.name = $"Slab_{s}";
                    slab.transform.SetParent(br, false);
                    slab.transform.position = c;
                    slab.transform.rotation = Quaternion.Euler(slopeAngle, horizAngle, 0f);
                    slab.transform.localScale = new Vector3(BridgeWidth, 0.5f, stepLen + 0.08f);
                    slab.GetComponent<MeshRenderer>().sharedMaterial = m_plaster;
                }

                // 低矮扶手
                float handrailHeight = 0.4f;
                for (int s = 0; s < steps; s++)
                {
                    float t = (s + 0.5f) / steps;
                    Vector3 c = Vector3.Lerp(from, to, t);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        rail.name = $"Rail_{s}_{side}";
                        rail.transform.SetParent(br, false);
                        rail.transform.position = c + Quaternion.Euler(0f, horizAngle, 0f) * new Vector3(side * (BridgeWidth * 0.5f - 0.15f), handrailHeight + 0.1f, 0f);
                        rail.transform.rotation = Quaternion.Euler(slopeAngle, horizAngle, 0f);
                        rail.transform.localScale = new Vector3(0.15f, handrailHeight, stepLen + 0.06f);
                        rail.GetComponent<MeshRenderer>().sharedMaterial = m_stoneGray;
                        Object.DestroyImmediate(rail.GetComponent<Collider>());
                    }
                }
            }
            Debug.Log("[ValorantArenaBuilder] BuildSlopeBridges: 4 条斜坡桥 外环(115m) → 外围岛(135m)");
        }

        // ═══════════════════════════════════════════════════════════════
        // BuildSafeZoneVisuals —— 安全区 32 段光墙环（同步 SafeZoneInitialRadius=120）
        // ═══════════════════════════════════════════════════════════════
        private static void BuildSafeZoneVisuals(Transform root)
        {
            int segments = 32;
            float arc = 360f / segments;
            float wallY = 6f;  // 光墙高度（离地 6m）

            var group = new GameObject("SafeZoneVisuals").transform;
            group.SetParent(root, false);

            for (int i = 0; i < segments; i++)
            {
                float angle = i * arc + arc * 0.5f;
                float rad = angle * Mathf.Deg2Rad;
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"SafeZone_Wall_{i}";
                seg.transform.SetParent(group, false);
                seg.transform.position = new Vector3(
                    Mathf.Cos(rad) * SafeZoneInitialRadius,
                    wallY,
                    Mathf.Sin(rad) * SafeZoneInitialRadius);
                seg.transform.rotation = Quaternion.Euler(0f, -angle, 0f);
                float chord = Mathf.Sin(arc * 0.5f * Mathf.Deg2Rad) * 2f * SafeZoneInitialRadius;
                seg.transform.localScale = new Vector3(chord, 10f, 0.2f);  // 高 10m，薄 0.2m
                seg.GetComponent<MeshRenderer>().sharedMaterial = GetSavedMat(new Color32(0x58, 0xAC, 0xF5, 0x88));
                seg.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Object.DestroyImmediate(seg.GetComponent<Collider>());
            }
            Debug.Log($"[ValorantArenaBuilder] BuildSafeZoneVisuals: {segments} 段光墙环 R={SafeZoneInitialRadius}m");
        }

        // ═══════════════════════════════════════════════════════════════
        // 出生点（玩家灯塔北侧 + 8 个 AI 标记点，由 ArenaAvatarSpawner 自行 Spawn Avatar）
        // ═══════════════════════════════════════════════════════════════
        private static void BuildSpawnPoints(Transform root)
        {
            // 玩家出生：灯塔北侧稳固地面（避开中央塔身和扫荡杆，内环上）
            var sp = new GameObject("Spawn_Player");
            sp.transform.SetParent(root, false);
            sp.transform.position = new Vector3(0f, 4.5f, -18f);
            sp.transform.rotation = Quaternion.Euler(0f, 0f, 0f);

            // AI 出生 8 个标记点（和 ArenaAvatarSpawner.SPAWNS 完全对齐）
            // 这些只是标记 Transform，真正的 Avatar 由 ArenaAvatarSpawner 生成
            Vector3[] aiPoses = {
                new Vector3(0f,    29f,   -8f),   // 0 灯塔顶
                new Vector3(42f,   8f,    0f),    // 1 东区书堡
                new Vector3(-42f,  6f,    0f),    // 2 西区颜料管
                new Vector3(0f,    18f,   -42f),  // 3 南区画廊
                new Vector3(42f,   0.8f,  42f),   // 4 东北外环
                new Vector3(-42f,  0.8f,  -42f),  // 5 西南转盘
                new Vector3(0f,    0.8f,  82f),   // 6 北区拱门坑
                new Vector3(82f,   0.8f,  0f),    // 7 东区滑道坑
            };

            for (int i = 0; i < aiPoses.Length; i++)
            {
                var ai = new GameObject($"Spawn_AI_{i}");
                ai.transform.SetParent(root, false);
                ai.transform.position = aiPoses[i];
            }
            Debug.Log("[ValorantArenaBuilder] BuildSpawnPoints: 玩家灯塔北侧 + 8 AI 标记点（Avatar 由 ArenaAvatarSpawner 生成）");
        }

        // ═══════════════════════════════════════════════════════════════
        // 中心扫荡杆（保留方法，v5 因中央已有灯塔故 Build 里不调用）
        // ═══════════════════════════════════════════════════════════════
        private static void BuildSweepArm(Transform root)
        {
            var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pillar.name = "SweepPillar";
            pillar.transform.SetParent(root, false);
            pillar.transform.position = new Vector3(0f, 0.9f, 0f);
            pillar.transform.localScale = new Vector3(0.8f, 1.0f, 0.8f);
            pillar.GetComponent<MeshRenderer>().sharedMaterial = m_sketchGray;
            Object.DestroyImmediate(pillar.GetComponent<Collider>());
            pillar.AddComponent<MeshCollider>().convex = false;

            var arm = new GameObject("SweepArm_Root");
            arm.transform.SetParent(root, false);
            arm.transform.position = new Vector3(0f, 1.8f, 0f);

            var armBody = GameObject.CreatePrimitive(PrimitiveType.Cube);
            armBody.name = "Arm";
            armBody.transform.SetParent(arm.transform, false);
            armBody.transform.localPosition = Vector3.zero;
            armBody.transform.localScale = new Vector3(60f, 0.8f, 0.8f);
            armBody.GetComponent<MeshRenderer>().sharedMaterial = m_woodGray;
            Object.DestroyImmediate(armBody.GetComponent<Collider>());
            armBody.AddComponent<BoxCollider>();
            armBody.GetComponent<BoxCollider>().isTrigger = true;

            for (int side = -1; side <= 1; side += 2)
            {
                var tip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tip.name = $"SweepArm_Tip_{side}";
                tip.transform.SetParent(arm.transform, false);
                tip.transform.localPosition = new Vector3(side * 60f, 0f, 0f);
                tip.transform.localScale = new Vector3(1.2f, 0.8f, 1.2f);
                tip.GetComponent<MeshRenderer>().sharedMaterial = m_ropeRed;
                ReplaceCylinderCollider(tip);
            }

            var brush = arm.AddComponent<PaintBlast.Combat.RotatingPaintBrush>();
            brush.rotSpeed = 16f;
            Debug.Log("[ValorantArenaBuilder] BuildSweepArm: 60m 扫荡杆（保留方法）");
        }

        // ═══════════════════════════════════════════════════════════════
        // 材质工厂（AssetDatabase.CreateAsset 落盘）
        // ═══════════════════════════════════════════════════════════════
        private static void EnsureMats()
        {
            if (!AssetDatabase.IsValidFolder(MatDir))
            {
                if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                    AssetDatabase.CreateFolder("Assets", "Materials");
                AssetDatabase.CreateFolder("Assets/Materials", "Arena");
            }

            var sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) { sh = Shader.Find("Universal Render Pipeline/Unlit"); Debug.LogWarning("[ValorantArenaBuilder] URP/Lit 未找到，降级 Unlit"); }
            if (sh == null) { Debug.LogError("无可用 Shader！"); return; }

            m_paperWarm   = GetOrCreateSavedMat(sh, "paperWarm",   new Color32(0xEF, 0xEC, 0xE4, 0xFF));
            m_paperWhite  = GetOrCreateSavedMat(sh, "paperWhite",  new Color32(0xF9, 0xF7, 0xF2, 0xFF));
            m_sketchGray  = GetOrCreateSavedMat(sh, "sketchGray",  new Color32(0xE0, 0xDD, 0xD5, 0xFF));
            m_dark        = GetOrCreateSavedMat(sh, "inkDark",     new Color32(0x2C, 0x2C, 0x2E, 0xFF));
            m_cloudWhite  = GetOrCreateSavedMat(sh, "cloudWhite",  new Color32(0xFF, 0xFF, 0xFF, 0xFF));
            m_plaster     = GetOrCreateSavedMat(sh, "plaster",     new Color32(0xF0, 0xE8, 0xDC, 0xFF));

            m_candyRed    = GetOrCreateSavedMat(sh, "candyRed",    new Color32(0xFF, 0x3B, 0x30, 0xFF));
            m_candyBlue   = GetOrCreateSavedMat(sh, "candyBlue",   new Color32(0x00, 0x7A, 0xFF, 0xFF));
            m_candyYellow = GetOrCreateSavedMat(sh, "candyYellow", new Color32(0xFF, 0xCC, 0x00, 0xFF));
            m_candyGreen  = GetOrCreateSavedMat(sh, "candyGreen",  new Color32(0x34, 0xC7, 0x59, 0xFF));
            m_candyPink   = GetOrCreateSavedMat(sh, "candyPink",   new Color32(0xFF, 0xA5, 0xB5, 0xFF));

            m_bounceYellow= GetOrCreateSavedMat(sh, "bounceYellow",new Color32(0xFF, 0xCC, 0x00, 0xFF));
            m_woodLight   = GetOrCreateSavedMat(sh, "woodLight",   new Color32(0xB8, 0xA8, 0x90, 0xFF));
            m_woodGray    = GetOrCreateSavedMat(sh, "woodGray",    new Color32(0x6A, 0x65, 0x60, 0xFF));
            m_stoneGray   = GetOrCreateSavedMat(sh, "stoneGray",   new Color32(0x9E, 0x9E, 0xA2, 0xFF));
            m_ropeRed     = GetOrCreateSavedMat(sh, "ropeRed",     new Color32(0xE0, 0x30, 0x30, 0xFF));

            m_bannerBlue  = GetOrCreateSavedMat(sh, "bannerBlue",  new Color32(0x58, 0xAC, 0xF5, 0xFF));
            m_bannerRed   = GetOrCreateSavedMat(sh, "bannerRed",   new Color32(0xF5, 0x58, 0x58, 0xFF));

            // ★ v5 灯塔专用色（4 段颜料罐）
            m_lighthouseRed    = GetOrCreateSavedMat(sh, "lighthouseRed",    new Color32(0xE0, 0x28, 0x28, 0xFF));
            m_lighthouseBlue   = GetOrCreateSavedMat(sh, "lighthouseBlue",   new Color32(0x1E, 0x5F, 0xEA, 0xFF));
            m_lighthouseYellow = GetOrCreateSavedMat(sh, "lighthouseYellow", new Color32(0xF5, 0xC5, 0x18, 0xFF));
            m_lighthouseGreen  = GetOrCreateSavedMat(sh, "lighthouseGreen",  new Color32(0x27, 0xAE, 0x60, 0xFF));
        }

        private static Material GetSavedMat(Color32 color)
        {
            string matName = "color_" + color.r.ToString("X2") + color.g.ToString("X2") + color.b.ToString("X2");
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            return GetOrCreateSavedMat(sh, matName, color);
        }

        private static Material GetOrCreateSavedMat(Shader sh, string name, Color32 color)
        {
            string path = MatDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh) { name = name };
                mat.SetColor("_BaseColor", new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f));
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.SetColor("_BaseColor", new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f));
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        // ═══════════════════════════════════════════════════════════════
        // ★ 致命修复：Unity PrimitiveType.Cylinder 默认挂 CapsuleCollider！
        // 横向拉大后变成隐形巨球把玩家顶卡在天上！
        // 用 MeshCollider（convex=false）替换，完美贴合扁圆柱真实表面。
        // ═══════════════════════════════════════════════════════════════

        /// <summary>通用辅助：删掉 Cylinder 自带的 CapsuleCollider，换成贴合真实表面的 MeshCollider。</summary>
        private static void ReplaceCylinderCollider(GameObject go)
        {
            if (go == null) return;
            var capsule = go.GetComponent<CapsuleCollider>();
            if (capsule != null) Object.DestroyImmediate(capsule);

            var mc = go.GetComponent<MeshCollider>();
            if (mc == null) mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = go.GetComponent<MeshFilter>()?.sharedMesh;
            mc.convex = false;
        }

        /// <summary>
        /// 遍历 root 下所有 CapsuleCollider → MeshCollider。
        /// Unity Primitive 里只有 Cylinder 会挂 CapsuleCollider，所以只要看到 CapsuleCollider 就一定是要换的 Cylinder。
        /// </summary>
        private static void ReplaceAllCylinderCapsuleColliders(Transform root)
        {
            int fixedCount = 0;
            var allCapsules = root.GetComponentsInChildren<CapsuleCollider>(true);
            foreach (var cc in allCapsules)
            {
                var go = cc.gameObject;
                var mf = go.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null)
                {
                    Object.DestroyImmediate(cc);
                    fixedCount++;
                    continue;
                }

                Object.DestroyImmediate(cc);
                var mc = go.GetComponent<MeshCollider>();
                if (mc == null) mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
                fixedCount++;
            }
            if (fixedCount > 0) Debug.Log($"[ValorantArenaBuilder] ✔ 替换了 {fixedCount} 个 CapsuleCollider → MeshCollider（消除隐形巨球）。");
            else Debug.Log("[ValorantArenaBuilder] ℹ 无 CapsuleCollider 需要替换。");
        }

        // ═══════════════════════════════════════════════════════════════
        // ★ 新增天际线（v5 升级：4 座蜡笔尖塔 + 高空天桥 + 北区双子塔 + 南区双塔）
        // ═══════════════════════════════════════════════════════════════

        /// <summary>4 座巨型蜡笔/铅笔尖塔（NE/NW/SE/SW 外环空旷处），2 层露台 + 掩体 + 蹦床直飞塔顶。</summary>
        private static void BuildPaintbrushSpires(Transform root)
        {
            var group = new GameObject("PaintbrushSpires").transform;
            group.SetParent(root, false);

            // 4 个象限位置（半径约 97m，在外环 75→115m 之间）
            Vector2[] centers = {
                new Vector2( 82f,  58f),   // NE
                new Vector2(-82f,  58f),   // NW
                new Vector2( 82f, -58f),   // SE
                new Vector2(-82f, -58f),   // SW
            };
            Color32[] colors = {
                new Color32(0xFF, 0x5A, 0x7E, 0xFF),   // 草莓粉
                new Color32(0x00, 0x7A, 0xFF, 0xFF),   // 蓝莓蓝
                new Color32(0xFF, 0xCC, 0x00, 0xFF),   // 柠檬黄
                new Color32(0x34, 0xC7, 0x59, 0xFF),   // 抹茶绿
            };

            for (int i = 0; i < centers.Length; i++)
            {
                Vector2 c = centers[i];
                var towerGroup = new GameObject($"Spire_{i}").transform;
                towerGroup.SetParent(group, false);
                towerGroup.position = new Vector3(c.x, 0f, c.y);

                // 底层稳固基座
                var baseCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                baseCube.name = "Base";
                baseCube.transform.SetParent(towerGroup, false);
                baseCube.transform.localPosition = new Vector3(0f, 0.15f, 0f);
                baseCube.transform.localScale = new Vector3(10f, 0.3f, 10f);
                baseCube.GetComponent<MeshRenderer>().sharedMaterial = m_stoneGray;

                // 下层露台 Y=2m
                var plat1 = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plat1.name = "Plat1";
                plat1.transform.SetParent(towerGroup, false);
                plat1.transform.localPosition = new Vector3(0f, 2f, 0f);
                plat1.transform.localScale = new Vector3(7f, 0.2f, 7f);
                plat1.GetComponent<MeshRenderer>().sharedMaterial = m_paperWhite;

                // 上层露台 Y=8m（2层可站立）
                var plat2 = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plat2.name = "Plat2";
                plat2.transform.SetParent(towerGroup, false);
                plat2.transform.localPosition = new Vector3(0f, 8f, 0f);
                plat2.transform.localScale = new Vector3(5.5f, 0.2f, 5.5f);
                plat2.GetComponent<MeshRenderer>().sharedMaterial = m_paperWhite;

                // 蜡笔柱体 8m→20m（高 12m，center y=14）—— Unity Cylinder scale.y 要 ×0.5
                var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                body.name = "CrayonBody";
                body.transform.SetParent(towerGroup, false);
                body.transform.localPosition = new Vector3(0f, 14f, 0f);
                body.transform.localScale = new Vector3(2.2f, 6f, 2.2f);  // ★ scale.y=6 → 实际高 12m
                Material bodyMat = GetOrCreateSavedMat(Shader.Find("Universal Render Pipeline/Lit"),
                    $"crayonBody_{i}", colors[i]);
                body.GetComponent<MeshRenderer>().sharedMaterial = bodyMat;
                ReplaceCylinderCollider(body);

                // 圆锥笔尖 20m→23m（高 3m，center y=21.5）—— Unity Cylinder scale.y ×0.5
                var tip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tip.name = "CrayonTip";
                tip.transform.SetParent(towerGroup, false);
                tip.transform.localPosition = new Vector3(0f, 21.5f, 0f);
                tip.transform.localScale = new Vector3(1.0f, 1.5f, 1.0f);  // ★ scale.y=1.5 → 实际高 3m
                Material tipMat = GetOrCreateSavedMat(Shader.Find("Universal Render Pipeline/Lit"),
                    $"crayonTip_{i}", new Color32(0xF7, 0xF4, 0xEC, 0xFF));
                tip.GetComponent<MeshRenderer>().sharedMaterial = tipMat;
                ReplaceCylinderCollider(tip);

                // 半高蹲姿掩体墙（1.15m）
                BuildHalfHeightCoverWall(towerGroup, new Vector3( 2.0f, 8.0f,  2.0f), m_plaster);
                BuildHalfHeightCoverWall(towerGroup, new Vector3(-2.0f, 8.0f,  2.0f), m_plaster);
                BuildHalfHeightCoverWall(towerGroup, new Vector3( 2.0f, 8.0f, -2.0f), m_plaster);
                BuildHalfHeightCoverWall(towerGroup, new Vector3(-2.0f, 8.0f, -2.0f), m_plaster);

                // 底层直飞塔顶蹦床（bounceForce=18f）
                AddBouncyPad(towerGroup.position + new Vector3(0f, 0.3f, 0f), bounceForce: 18f);
            }
        }

        /// <summary>3 条高空天桥（Y=12~16m，连接灯塔 ↔ 北区双塔 / 灯塔 ↔ 南区双塔 / 灯塔 ↔ 东区书堡）。</summary>
        private static void BuildSkyBridges(Transform root)
        {
            var group = new GameObject("SkyBridges").transform;
            group.SetParent(root, false);

            // ★ 起点从灯塔外圈 r=6.5m 起跳，避开塔身与螺旋坡道
            BuildSingleSkyBridge(group, new Vector3(0f, 14f, -6.5f), new Vector3(0f, 14f, -75f), "Bridge_North");
            BuildSingleSkyBridge(group, new Vector3(0f, 14f,  6.5f), new Vector3(0f, 14f,  46f), "Bridge_South");
            BuildSingleSkyBridge(group, new Vector3(6.5f, 15f, 0f), new Vector3(54f, 15f, 0f), "Bridge_East");
        }

        private static void BuildSingleSkyBridge(Transform parent, Vector3 from, Vector3 to, string name)
        {
            var bridge = new GameObject(name).transform;
            bridge.SetParent(parent, false);

            Vector3 mid = (from + to) * 0.5f;
            Vector3 diff = to - from;
            float len = diff.magnitude;
            Quaternion rot = Quaternion.LookRotation(diff);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(bridge, false);
            floor.transform.position = mid;
            floor.transform.rotation = rot;
            floor.transform.localScale = new Vector3(3f, 0.2f, len);
            floor.GetComponent<MeshRenderer>().sharedMaterial = m_paperWhite;

            for (int side = -1; side <= 1; side += 2)
            {
                var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rail.name = $"Rail_{side}";
                rail.transform.SetParent(bridge, false);
                // ★ 显式用旋转后的 right 轴，不要用未旋转的 bridge.right（避免父物体未旋转时护栏错位）
                Vector3 rightAxis = rot * Vector3.right;
                rail.transform.position = mid + rightAxis * side * 1.4f + Vector3.up * 0.65f;
                rail.transform.rotation = rot;
                rail.transform.localScale = new Vector3(0.15f, 1.1f, len);
                rail.GetComponent<MeshRenderer>().sharedMaterial = m_woodLight;
            }
        }

        /// <summary>北区 26m 画架双子塔 + Y=15m 空中连廊 + 2 SwingPendulum 画笔钟摆。</summary>
        private static void BuildNorthDuoTowers(Transform root)
        {
            var group = new GameObject("NorthDuoTowers").transform;
            group.SetParent(root, false);

            Vector3 left  = new Vector3(-28f, 0f, -78f);
            Vector3 right = new Vector3( 28f, 0f, -78f);
            BuildSingleDuoTower(group, left,  "DuoTower_Left",  new Color32(0xFF, 0x3B, 0x30, 0xFF));
            BuildSingleDuoTower(group, right, "DuoTower_Right", new Color32(0x00, 0x7A, 0xFF, 0xFF));

            var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.name = "DuoBridge";
            deck.transform.SetParent(group, false);
            Vector3 deckMid = (left + right) * 0.5f + new Vector3(0f, 15f, 0f);
            deck.transform.position = deckMid;
            deck.transform.localScale = new Vector3(60f, 0.2f, 3f);
            deck.GetComponent<MeshRenderer>().sharedMaterial = m_paperWarm;

            AddSwingPendulum(group, left + new Vector3(0f, 14.2f, -2f), swingRadius: 2.2f, swingAmplitudeDeg: 35f);
            AddSwingPendulum(group, right + new Vector3(0f, 14.2f, -2f), swingRadius: 2.2f, swingAmplitudeDeg: 35f);
        }

        private static void BuildSingleDuoTower(Transform parent, Vector3 pos, string name, Color32 color)
        {
            var tGroup = new GameObject(name).transform;
            tGroup.SetParent(parent, false);
            tGroup.position = pos;

            // 4 段 × 6.5m = 26m
            for (int i = 0; i < 4; i++)
            {
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"Seg_{i}";
                seg.transform.SetParent(tGroup, false);
                seg.transform.localPosition = new Vector3(0f, i * 6.5f + 3.25f, 0f);
                float w = 7f - i * 0.6f;
                seg.transform.localScale = new Vector3(w, 6.5f, w);
                Material mat = GetOrCreateSavedMat(Shader.Find("Universal Render Pipeline/Lit"),
                    $"duoTower_{name}_{i}", i == 3 ? color : new Color32(0xFA, 0xF7, 0xF0, 0xFF));
                seg.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }

            BuildHalfHeightCoverWall(tGroup, new Vector3( 1.8f, 26f,  0f), m_plaster, new Vector3(2f, 1.15f, 0.3f));
            BuildHalfHeightCoverWall(tGroup, new Vector3(-1.8f, 26f,  0f), m_plaster, new Vector3(2f, 1.15f, 0.3f));
            BuildHalfHeightCoverWall(tGroup, new Vector3( 0f,   26f,  1.8f), m_plaster, new Vector3(0.3f, 1.15f, 2f));
            BuildHalfHeightCoverWall(tGroup, new Vector3( 0f,   26f, -1.8f), m_plaster, new Vector3(0.3f, 1.15f, 2f));

            AddBouncyPad(tGroup.position + new Vector3(0f, 0.3f, 0f), bounceForce: 18f);
        }

        /// <summary>南区 18m 画廊双塔 + Y=12m 空中连廊。</summary>
        private static void BuildSouthTwinTowers(Transform root)
        {
            var group = new GameObject("SouthTwinTowers").transform;
            group.SetParent(root, false);

            Vector3 left  = new Vector3(-40f, 0f, 85f);
            Vector3 right = new Vector3( 40f, 0f, 85f);
            BuildSingleGalleryTower(group, left,  "GalleryTower_Left",  new Color32(0xFF, 0x5A, 0x7E, 0xFF));
            BuildSingleGalleryTower(group, right, "GalleryTower_Right", new Color32(0xFF, 0xCC, 0x00, 0xFF));

            var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.name = "GalleryBridge";
            deck.transform.SetParent(group, false);
            Vector3 mid = (left + right) * 0.5f + new Vector3(0f, 12f, 0f);
            deck.transform.position = mid;
            deck.transform.localScale = new Vector3(80f, 0.2f, 3f);
            deck.GetComponent<MeshRenderer>().sharedMaterial = m_paperWhite;
        }

        private static void BuildSingleGalleryTower(Transform parent, Vector3 pos, string name, Color32 accent)
        {
            var tGroup = new GameObject(name).transform;
            tGroup.SetParent(parent, false);
            tGroup.position = pos;

            // 3 段 × 6m = 18m
            for (int i = 0; i < 3; i++)
            {
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"Seg_{i}";
                seg.transform.SetParent(tGroup, false);
                seg.transform.localPosition = new Vector3(0f, i * 6f + 3f, 0f);
                seg.transform.localScale = new Vector3(9f - i * 0.8f, 6f, 9f - i * 0.8f);
                Material mat = GetOrCreateSavedMat(Shader.Find("Universal Render Pipeline/Lit"),
                    $"galleryTower_{name}_{i}", i == 2 ? accent : new Color32(0xF7, 0xF4, 0xEC, 0xFF));
                seg.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }

            BuildHalfHeightCoverWall(tGroup, new Vector3( 2.2f, 18f,  0f), m_plaster, new Vector3(2.5f, 1.15f, 0.3f));
            BuildHalfHeightCoverWall(tGroup, new Vector3(-2.2f, 18f,  0f), m_plaster, new Vector3(2.5f, 1.15f, 0.3f));

            AddBouncyPad(tGroup.position + new Vector3(0f, 0.3f, 0f), bounceForce: 16f);
        }

        /// <summary>半高墙掩体（1.15m 高，适配 CrouchHeight=1.1f 蹲姿全遮挡）。</summary>
        private static void BuildHalfHeightCoverWall(Transform parent, Vector3 localPos, Material mat, Vector3? scale = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "HalfCover";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale ?? new Vector3(1.2f, 1.15f, 0.3f);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        /// <summary>PartyBouncyPad 蹦床：Yellow Unlit Cube + PartyBouncyPad 组件直接设 bounceForce。</summary>
        private static void AddBouncyPad(Vector3 worldPos, float bounceForce = 16f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "PartyBouncyPad";
            go.transform.position = worldPos;
            go.transform.localScale = new Vector3(3.0f, 0.15f, 3.0f);
            go.GetComponent<MeshRenderer>().sharedMaterial = m_bounceYellow;
            var pb = go.AddComponent<PaintBlast.Combat.PartyBouncyPad>();
            pb.bounceForce = bounceForce;
        }

        /// <summary>SwingPendulum 巨型画笔钟摆（摆杆 + 画笔头 + MovingArenaPlatform(mode=SwingPendulum) 直接设 public 字段）。</summary>
        private static void AddSwingPendulum(Transform parent, Vector3 worldPos, float swingRadius = 2f, float swingAmplitudeDeg = 30f)
        {
            var go = new GameObject("SwingPaintbrush");
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;

            var platform = go.AddComponent<PaintBlast.Combat.MovingArenaPlatform>();
            if (platform != null)
            {
                platform.mode = PaintBlast.Combat.MovingArenaPlatform.PlatformMode.SwingPendulum;
                platform.swingAmplitudeDeg = swingAmplitudeDeg;
                platform.swingKnockbackForce = 14f;
            }

            // 摆杆（长度 = swingRadius*2，从钟摆轴中心向下）
            var rod = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rod.name = "Rod";
            rod.transform.SetParent(go.transform, false);
            rod.transform.localPosition = new Vector3(0f, -swingRadius, 0f);
            rod.transform.localScale = new Vector3(0.15f, swingRadius * 2f, 0.15f);
            rod.GetComponent<MeshRenderer>().sharedMaterial = m_woodLight;

            // 画笔头（保留 Collider 用于钟摆碰撞击飞）
            var brush = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            brush.name = "BrushHead";
            brush.transform.SetParent(go.transform, false);
            brush.transform.localPosition = new Vector3(0f, -swingRadius * 2f, 0f);
            brush.transform.localScale = Vector3.one * 1.2f;
            brush.GetComponent<MeshRenderer>().sharedMaterial = m_candyRed;
        }
    }

    /// <summary>Vector2 → Vector3 扩展（XZ 平面）</summary>
    internal static class Vector2Extensions
    {
        public static Vector3 ToVector3XZ(this Vector2 v, float y = 0f)
        {
            return new Vector3(v.x, y, v.y);
        }
    }
}
