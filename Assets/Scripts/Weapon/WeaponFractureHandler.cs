using UnityEngine;
using PaintBlast.Canvas;
using PaintBlast.Config;

namespace PaintBlast.Weapon
{
    /// <summary>
    /// 武器结构断裂处理器。
    ///
    /// 触发条件（由 WeaponStatsCalculator 判定）：最细颈宽 ≤ fragileNeckThreshold（1~2 格）
    /// 且枪管长度 > fragileLengthThreshold（超过 14 格）→ IsFragile = true，
    /// 耐久只有 fragileBreakShots 发（默认 6 发），打空即断。
    ///
    /// 断裂行为：
    /// - 以最细列 <see cref="WeaponStats.BreakColumnX"/> 为断裂面，把画作拆成左右两半；
    /// - 左半边（含握把）留在手里继续当断枪，调用方拿返回的像素重建 Mesh 与属性；
    /// - 右半边（枪管）在断裂面的世界位姿生成独立 GameObject，挂 Rigidbody + 凸包 MeshCollider，
    ///   向前上方抛出，靠重力与碰撞做物理喜剧效果，breakChunkLifetimeSeconds（默认 6 秒）后自动销毁。
    ///
    /// 性能：断裂是一次性事件（非帧循环），允许在事件内部做一次 GetComponent 查询。
    /// </summary>
    public static class WeaponFractureHandler
    {
        /// <summary>
        /// 执行断裂：拆分画作 → 生成飞出去的枪管碎块 → 返回左手边的新画作。
        /// </summary>
        /// <param name="currentPixels">当前武器画作（长度 1024）。</param>
        /// <param name="breakColumnX">断裂面所在列（x &lt; 该列归左手边，x ≥ 该列归碎块）。</param>
        /// <param name="weaponTransform">手持武器的 Transform，用于取断裂面的世界位姿。</param>
        /// <param name="weaponMaterial">碎块材质；传 null 时自动从武器自身的 MeshRenderer 取。</param>
        /// <param name="config">颜料配置（体素尺寸、碎块寿命与飞行系数）。</param>
        /// <returns>左手边的新画作（长度 1024）；无法断裂时原样返回入参。</returns>
        public static byte[] FractureWeapon(byte[] currentPixels, int breakColumnX, Transform weaponTransform,
                                             Material weaponMaterial, PaintsConfig config)
        {
            return FractureWeapon(currentPixels, breakColumnX, weaponTransform, weaponMaterial, config,
                                  weaponTransform != null ? weaponTransform.forward : Vector3.forward);
        }

        /// <summary>
        /// 执行断裂，并显式指定碎块的飞行方向（一般传枪口朝向 / 摄像机 forward）。
        /// </summary>
        public static byte[] FractureWeapon(byte[] currentPixels, int breakColumnX, Transform weaponTransform,
                                             Material weaponMaterial, PaintsConfig config, Vector3 launchDirection)
        {
            if (currentPixels == null || currentPixels.Length != PaintCanvasData.PixelCount)
            {
                Debug.LogError("[WeaponFractureHandler] 像素数组非法，无法断裂。");
                return currentPixels;
            }

            if (config == null || config.globalFormulas == null)
            {
                Debug.LogError("[WeaponFractureHandler] 颜料配置缺失，无法断裂。");
                return currentPixels;
            }

            byte[] rightPixels;
            byte[] leftPixels = SplitAtColumn(currentPixels, breakColumnX, out rightPixels);

            if (CountValid(leftPixels) == 0)
            {
                // 断裂面落在握把之前：左手边没有任何像素，断了就等于武器凭空消失
                Debug.LogWarning("[WeaponFractureHandler] 断裂面左侧无有效像素，已取消本次断裂。");
                return currentPixels;
            }

            if (CountValid(rightPixels) > 0 && weaponTransform != null)
            {
                SpawnBreakChunk(rightPixels, breakColumnX, weaponTransform, weaponMaterial, config, launchDirection);
            }

            return leftPixels;
        }

        /// <summary>
        /// 按列拆分画作（纯逻辑，便于单测）。
        ///
        /// - 左半边：x &lt; breakColumnX 的像素原位保留（握把仍在第 8 列，本地原点不变）；
        /// - 右半边：x ≥ breakColumnX 的像素整体左移，使断裂列落到新数组的第 8 列，
        ///   这样碎块网格的本地原点正好落在断裂面上，生成时与枪身严丝合缝。
        /// </summary>
        /// <param name="currentPixels">原始画作。</param>
        /// <param name="breakColumnX">断裂面所在列。</param>
        /// <param name="rightPixels">输出：右半边（已重新对齐到第 8 列）。</param>
        /// <returns>左半边。</returns>
        public static byte[] SplitAtColumn(byte[] currentPixels, int breakColumnX, out byte[] rightPixels)
        {
            const int grid = PaintCanvasData.GridSize;
            int handleX = PaintCanvasData.HandleOrigin.x;

            byte[] leftPixels = new byte[PaintCanvasData.PixelCount];
            rightPixels = new byte[PaintCanvasData.PixelCount];

            if (currentPixels == null)
            {
                return leftPixels;
            }

            int shift = handleX - breakColumnX;

            for (int y = 0; y < grid; y++)
            {
                int rowBase = y * grid;
                for (int x = 0; x < grid; x++)
                {
                    int index = rowBase + x;
                    if (index >= currentPixels.Length)
                    {
                        break;
                    }

                    byte paintId = currentPixels[index];
                    if (paintId == 0)
                    {
                        continue;
                    }

                    if (x < breakColumnX)
                    {
                        leftPixels[index] = paintId;
                    }
                    else
                    {
                        int newX = x + shift;
                        if (newX < 0 || newX >= grid)
                        {
                            continue;
                        }

                        rightPixels[y * grid + newX] = paintId;
                    }
                }
            }

            return leftPixels;
        }

        /// <summary>统计画作里的有效像素数量。</summary>
        public static int CountValid(byte[] pixels)
        {
            if (pixels == null)
            {
                return 0;
            }

            int count = 0;
            int limit = pixels.Length < PaintCanvasData.PixelCount ? pixels.Length : PaintCanvasData.PixelCount;
            for (int i = 0; i < limit; i++)
            {
                if (pixels[i] != 0)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// 生成飞出去的枪管碎块：独立 GameObject + MeshFilter/MeshRenderer +
        /// 凸包 MeshCollider + Rigidbody，向前上方抛出，寿命结束后自动销毁。
        /// </summary>
        private static void SpawnBreakChunk(byte[] rightPixels, int breakColumnX, Transform weaponTransform,
                                             Material weaponMaterial, PaintsConfig config, Vector3 launchDirection)
        {
            GlobalFormulas g = config.globalFormulas;

            Mesh mesh = VoxelWeaponMesher.BuildMesh(rightPixels, config, g.voxelSize, g.extrudeDepth);
            if (mesh == null || mesh.vertexCount == 0)
            {
                Debug.LogWarning("[WeaponFractureHandler] 碎块网格为空，取消生成。");
                if (mesh != null)
                {
                    Object.Destroy(mesh);
                }

                return;
            }

            GameObject chunk = new GameObject("PaintBreakChunk");
            chunk.transform.SetPositionAndRotation(
                weaponTransform.TransformPoint(GetBreakPointLocalPos(breakColumnX, g.voxelSize)),
                weaponTransform.rotation);

            MeshFilter meshFilter = chunk.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = mesh;

            MeshRenderer meshRenderer = chunk.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = ResolveMaterial(weaponMaterial, weaponTransform);

            MeshCollider meshCollider = chunk.AddComponent<MeshCollider>();
            meshCollider.sharedMesh = mesh;
            meshCollider.convex = true;

            Rigidbody body = chunk.AddComponent<Rigidbody>();
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            float mass = CountValid(rightPixels) * g.breakChunkMassPerPixel;
            body.mass = mass > 0f ? mass : 1f;

            // 向前上方抛出：用未归一化的向量，避免配置为 0 时 normalize 产生 NaN
            Vector3 launch = launchDirection * g.breakChunkForwardSpeed
                             + Vector3.up * g.breakChunkUpwardSpeed;
            if (launch.sqrMagnitude <= 0f)
            {
                launch = launchDirection;
            }

            body.AddForce(launch, ForceMode.VelocityChange);
            body.AddTorque(Random.insideUnitSphere * g.breakChunkAngularSpeed, ForceMode.VelocityChange);

            // 碎块出生时通常与玩家碰撞体重叠，先忽略碰撞避免被弹飞
            IgnorePlayerColliders(weaponTransform, meshCollider);

            float lifetime = g.breakChunkLifetimeSeconds;
            Object.Destroy(chunk, lifetime);
            Object.Destroy(mesh, lifetime);
        }

        /// <summary>断裂面在武器本地坐标下的位置（握把点为原点，+X 为枪口方向）。</summary>
        private static Vector3 GetBreakPointLocalPos(int breakColumnX, float voxelSize)
        {
            int handleX = PaintCanvasData.HandleOrigin.x;
            return new Vector3((breakColumnX - handleX) * voxelSize, 0f, 0f);
        }

        /// <summary>材质缺省时从武器自身的 MeshRenderer 取，保证碎块与枪身同材质。</summary>
        private static Material ResolveMaterial(Material weaponMaterial, Transform weaponTransform)
        {
            if (weaponMaterial != null)
            {
                return weaponMaterial;
            }

            if (weaponTransform == null)
            {
                return null;
            }

            MeshRenderer sourceRenderer = weaponTransform.GetComponent<MeshRenderer>();
            return sourceRenderer != null ? sourceRenderer.sharedMaterial : null;
        }

        /// <summary>让碎块在出生瞬间不与玩家自身碰撞，避免把玩家顶飞。</summary>
        private static void IgnorePlayerColliders(Transform weaponTransform, MeshCollider chunkCollider)
        {
            if (weaponTransform == null || chunkCollider == null)
            {
                return;
            }

            Transform root = weaponTransform.root;
            if (root == null)
            {
                return;
            }

            Collider[] playerColliders = root.GetComponentsInChildren<Collider>();
            for (int i = 0; i < playerColliders.Length; i++)
            {
                Collider playerCollider = playerColliders[i];
                if (playerCollider != null && playerCollider != chunkCollider)
                {
                    Physics.IgnoreCollision(chunkCollider, playerCollider, true);
                }
            }
        }
    }
}
