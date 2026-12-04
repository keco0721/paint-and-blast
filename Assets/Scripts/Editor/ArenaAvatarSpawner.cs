using PaintBlast.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PaintBlast.Editor
{
    /// <summary>
    /// 一键在 Sky_Palace_Island_v5 的 Spawn_AI_0~7 位置生成 SimpleAvatarCharacter + AvatarCombatMotor。
    ///   0 = PatrolTarget 巡逻靶；1~7 = CombatBot 战斗 AI。
    /// </summary>
    public static class ArenaAvatarSpawner
    {
        // ★ 同时兼容 ValorantArenaBuilder 新名字和旧名字
        static readonly string[] AROOTS = { "Sky_Palace_Island_v5", "Sky_Palette_Island", "Valorant_Arena" };
        const int AVATAR_LAYER = 0;

        static readonly (string name, Vector3 fallback)[] SPAWNS = new (string, Vector3)[]
        {
            // ★ 天空画城 v5 · 240m 开放巨构（IslandRadius=115m）
            //   InnerRing 0→40m y=+3 高台；MidRing 40→75m y=0 可擦除方格+下沉坑；OuterRing 75→115m y=0 稳固平台
            //   所有 fallback Y 严格对齐 ValorantArenaBuilder 各平台实际顶面
            ("Spawn_AI_0", new Vector3(0f,    31f,   -20f)),   // 0 中央灯塔顶层皇冠台（InnerRing 20m，避开塔身螺旋坡道）
            ("Spawn_AI_1", new Vector3(42f,   10f,   0f)),     // 1 东区书堡天台 MidRing 边缘 42m
            ("Spawn_AI_2", new Vector3(-42f,  10f,   0f)),     // 2 西区颜料管滑道谷顶 MidRing 边缘
            ("Spawn_AI_3", new Vector3(0f,    20f,   -42f)),   // 3 南区空中画廊 MidRing 42m
            ("Spawn_AI_4", new Vector3(85f,   0.5f,  85f)),    // 4 东北 OuterRing（120m>75m 稳固平台，彻底避开 MidRing 下沉坑）
            ("Spawn_AI_5", new Vector3(-85f,  0.5f,  -85f)),  // 5 西南 OuterRing（同上）
            ("Spawn_AI_6", new Vector3(0f,    0.5f,  95f)),    // 6 北区 OuterRing 95m
            ("Spawn_AI_7", new Vector3(95f,   0.5f,  0f)),     // 7 东区 OuterRing 95m
        };

        // ★ 8 个 Q 弹小团子可爱名字
        static readonly string[] AVATAR_NAMES = { "草莓团子","蓝莓麻糬","柠檬豆豆","芝麻球球",
            "薄荷圈圈","红豆泡泡","抹茶圆圆","焦糖坨坨" };

        // ★ 0 灯塔顶巡逻靶，1~7 全部战斗 AI
        static readonly AvatarCombatMotor.AvatarBehavior[] BEHAVIORS = new AvatarCombatMotor.AvatarBehavior[]
        {
            AvatarCombatMotor.AvatarBehavior.PatrolTarget,  // 0 灯塔顶巡逻
            AvatarCombatMotor.AvatarBehavior.CombatBot,     // 1 书堡
            AvatarCombatMotor.AvatarBehavior.CombatBot,     // 2 颜料管
            AvatarCombatMotor.AvatarBehavior.CombatBot,     // 3 画廊
            AvatarCombatMotor.AvatarBehavior.CombatBot,     // 4 外环
            AvatarCombatMotor.AvatarBehavior.CombatBot,     // 5 转盘
            AvatarCombatMotor.AvatarBehavior.CombatBot,     // 6 画架拱门坑
            AvatarCombatMotor.AvatarBehavior.CombatBot,     // 7 滑道坑
        };

        [MenuItem("PaintBlast/Spawn Arena 3D Avatars")]
        public static void Spawn()
        {
            // ★ 兼容找多个名字：先找新 "Sky_Palace_Island_v5"，找不到再找旧的
            GameObject arena = null;
            for (int i = 0; i < AROOTS.Length && arena == null; i++)
                arena = GameObject.Find(AROOTS[i]);
            if (arena == null)
            {
                var builder = typeof(ValorantArenaBuilder).GetMethod("Build",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (builder != null)
                {
                    Debug.Log("[ArenaAvatarSpawner] 未找到 Arena Root，先运行 ValorantArenaBuilder.Build()。");
                    builder.Invoke(null, null);
                    for (int i = 0; i < AROOTS.Length && arena == null; i++)
                        arena = GameObject.Find(AROOTS[i]);
                }
                if (arena == null)
                {
                    Debug.LogError("[ArenaAvatarSpawner] Arena Root 不存在且 Build() 运行失败。");
                    return;
                }
            }

            var existing = Object.FindObjectsOfType<SimpleAvatarCharacter>();
            for (int i = 0; i < existing.Length; i++)
            {
                Object.DestroyImmediate(existing[i].gameObject);
            }

            int spawned = 0;
            for (int i = 0; i < SPAWNS.Length; i++)
            {
                var spawnPoint = FindOrCreateSpawnPoint(arena.transform, SPAWNS[i].name, SPAWNS[i].fallback);
                if (spawnPoint == null) continue;

                // ★ BEHAVIORS[i] 直接取（零硬编码，长度严格对齐 SPAWNS）
                var behavior = BEHAVIORS[i];

                SpawnAvatar(spawnPoint.position, spawnPoint.rotation, i, behavior);
                spawned++;
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[ArenaAvatarSpawner] 已生成 "+spawned+" 个 Q 弹小团子（1 巡逻 + 7 战斗）。");
        }

        static Transform FindOrCreateSpawnPoint(Transform arena, string name, Vector3 fallback)
        {
            var found = arena.Find(name);
            if (found != null) return found;

            var go = new GameObject(name);
            go.transform.SetParent(arena, false);
            go.transform.position = fallback;
            go.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            return go.transform;
        }

        static SimpleAvatarCharacter SpawnAvatar(Vector3 pos, Quaternion rot, int index, AvatarCombatMotor.AvatarBehavior behavior)
        {
            // ★ RaycastDown 安全落地：从 fallback Y+8m 向下 20m 找地面，
            //   避免 CharacterController 初始化穿进 MidRing 下沉坑
            Vector3 safePos = pos;
            if (Physics.Raycast(pos + Vector3.up * 8f, Vector3.down, out RaycastHit hit, 20f))
            {
                safePos = hit.point + Vector3.up * 0.1f;  // 脚底略微抬起，让 CharacterController.center.y=0.6f 刚好踩稳
                Debug.Log($"[ArenaAvatarSpawner] AI_{index} Raycast 落地面 Y={hit.point.y:F2} → safePos Y={safePos.y:F2}");
            }

            bool isBot = behavior == AvatarCombatMotor.AvatarBehavior.CombatBot;
            var go = new GameObject(isBot ? "CombatBot_" + index : "PatrolTarget_" + index);
            go.transform.position = safePos;
            go.transform.rotation = rot;

            var avatar = go.AddComponent<SimpleAvatarCharacter>();
            var motor = go.AddComponent<AvatarCombatMotor>();
            motor.Behavior = behavior;

            // ★ 8 个小团子用可爱名字
            avatar.PlayerName = AVATAR_NAMES[index % AVATAR_NAMES.Length];

            if (isBot)
            {
                avatar.TeamId = 2;
                avatar.MaxHealth = 100f;
                avatar.CurrentHealth = 100f;
                motor.FireInterval = 1.5f;
                motor.FireDamage = 15f;
                motor.StrafeSpeed = 2.2f;
            }
            else
            {
                avatar.TeamId = 1;
                avatar.MaxHealth = 60f;
                avatar.CurrentHealth = 60f;
                motor.PatrolRange = 2f;
                motor.MoveSpeed = 0.8f;
            }

            return avatar;
        }
    }
}
