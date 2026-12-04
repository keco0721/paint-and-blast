using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using PaintBlast.Core;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 零依赖纯 C# 运行时 GLB 角色加载器（支持 Editor / PC / WebGL）：
    /// - 从 Resources 加载 .bytes（glTF 2.0 GLB 二进制）并缓存解析后的 Mesh 与 Texture2D；
    /// - 自动处理 glTF 右手系 → Unity 左手系坐标与三角形绕序翻转；
    /// - 自动将 Body 与 Face 挂接至 AnimeExpressionController（2×2 零 GC 换脸与受击溅身）；
    /// - ★ 扩展：检测到 Skins 时自动走 SkinnedMeshRenderer + 递归骨骼树 + Joints/Weights 绑定；
    ///   无 Skins 时保持原 MeshFilter + MeshRenderer 路径，零回归。
    /// </summary>
    public static class GlbCharacterModelLoader
    {
        #region 类型缓存

        private class CachedModelData
        {
            public Mesh BodyMesh;
            public Mesh FaceMesh;
            public Texture2D BodyTexture;
            public Texture2D FaceTexture;
            public Material BodyMaterial;
            public Material FaceMaterial;
            // ★ 骨骼数据（仅含 Skins 的模型填充）
            public bool HasSkins;
            public Matrix4x4[] Bindposes;    // 左手系变换后的 bindpose
            public int[] SkinJointIndices;   // skin.joints → unityBones 的直接映射
            public int RootJointIndex = -1;  // 在 SkinJointIndices 中 Hips 的索引
            public GltfNode[] Nodes;         // 原始 nodes 数组（供递归重建骨骼树）
        }

        private static readonly Dictionary<string, CachedModelData> _cache = new Dictionary<string, CachedModelData>(8);

        #endregion

        #region glTF 2.0 DTO（原生 JsonUtility，扩展 skins 支持）

        [Serializable] private class GltfRoot
        {
            public GltfNode[] nodes;
            public GltfMesh[] meshes;
            public GltfAccessor[] accessors;
            public GltfBufferView[] bufferViews;
            public GltfImage[] images;
            public GltfSkin[] skins;        // ★ 新增
        }

        [Serializable] private class GltfNode
        {
            public string name;
            public float[] matrix;               // 可选：16 元素列主序
            public int mesh = -1;
            public int skin = -1;                // ★ 新增
            public int[] children;               // ★ 新增：子节点索引
            public float[] translation;          // ★ 新增：3 元素 [x,y,z]
            public float[] rotation;             // ★ 新增：4 元素四元数 [x,y,z,w]
            public float[] scale;                // ★ 新增：3 元素 [sx,sy,sz]
        }

        [Serializable] private class GltfMesh
        {
            public string name;
            public GltfPrimitive[] primitives;
        }

        [Serializable] private class GltfPrimitive
        {
            public GltfAttributes attributes;
            public int indices = -1;
            public int material = -1;
        }

        [Serializable] private class GltfAttributes
        {
            public int POSITION = -1;
            public int NORMAL = -1;
            public int TEXCOORD_0 = -1;
            public int JOINTS_0 = -1;   // ★ 新增：5121 UNSIGNED_BYTE 或 5123 UNSIGNED_SHORT
            public int WEIGHTS_0 = -1;  // ★ 新增：5126 FLOAT（4D 权重，已归一化）
        }

        [Serializable] private class GltfAccessor
        {
            public int bufferView = -1;
            public int byteOffset;
            public int componentType;    // 5120=BYTE, 5121=UBYTE, 5122=SHORT, 5123=USHORT, 5125=UINT, 5126=FLOAT
            public int count;
            public string type;          // "SCALAR"/"VEC2"/"VEC3"/"VEC4"/"MAT4"
        }

        [Serializable] private class GltfBufferView
        {
            public int buffer;
            public int byteOffset;
            public int byteLength;
            public int target;            // 34962=ARRAY_BUFFER, 34963=ELEMENT_ARRAY_BUFFER
        }

        [Serializable] private class GltfImage
        {
            public int bufferView = -1;
            public string mimeType;
            public string name;
        }

        // ★ 新增：Skin DTO
        [Serializable] private class GltfSkin
        {
            public int[] joints;        // 骨骼在 nodes 中的索引
            public int inverseBindMatrices = -1;  // accessor 索引（MAT4，joints.Length × 4×4）
            public int skeleton = -1;   // 根骨骼索引（Hips），可选
        }

        #endregion

        #region 公开入口

        /// <summary>
        /// 实例化指定 GLB 角色并挂到 parent 下。
        /// 自动检测 Skins：有则走 SkinnedMeshRenderer + 程序化骨骼驱动，无则保持 MeshFilter + MeshRenderer 原路径。
        /// </summary>
        public static GameObject InstantiateCharacter(
            string glbResourcePath,
            Transform parent,
            float scale,
            float yOffset,
            float yawOffset,
            out AnimeExpressionController expressionCtrl,
            out CharacterSkeletonAnimator skeletonAnim)
        {
            expressionCtrl = null;
            skeletonAnim = null;
            if (string.IsNullOrEmpty(glbResourcePath)) return null;

            CachedModelData data = GetOrLoad(glbResourcePath);
            if (data == null || data.BodyMesh == null) return null;

            GameObject root = new GameObject("GlbCharacterVisual");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(0f, yOffset, 0f);
            root.transform.localRotation = Quaternion.Euler(0f, yawOffset, 0f);
            root.transform.localScale = Vector3.one * (scale > 0.01f ? scale : 1.45f);

            Renderer bodyR;
            Renderer faceR;

            if (data.HasSkins)
            {
                // ★ 蒙皮路径：递归重建骨骼树 → SkinnedMeshRenderer 绑定
                Transform[] bones = BuildSkeletonTree(root.transform, data);
                Transform hips = FindBoneByName(bones, "Hips") ?? FindBoneByName(bones, "hips");

                bodyR = CreateSkinnedPart(root.transform, "Body", data.BodyMesh, data.BodyMaterial,
                    bones, hips, data.Bindposes, data.SkinJointIndices, data.RootJointIndex);
                faceR = data.FaceMesh != null
                    ? CreateSkinnedPart(root.transform, "Face", data.FaceMesh, data.FaceMaterial,
                        bones, hips, data.Bindposes, data.SkinJointIndices, data.RootJointIndex)
                    : null;

                // ★ 在 Hand_R 下自动创建 WeaponSocket（找不到 Hand_R 则 fallback 到 Chest）
                CreateWeaponSocket(bones);

                // ★ 挂载零 GC 程序化骨骼动作驱动
                skeletonAnim = root.AddComponent<CharacterSkeletonAnimator>();
                skeletonAnim.BindRig(bones);
            }
            else
            {
                bodyR = CreatePart(root.transform, "Body", data.BodyMesh, data.BodyMaterial);
                faceR = data.FaceMesh != null
                    ? CreatePart(root.transform, "Face", data.FaceMesh, data.FaceMaterial)
                    : null;
            }

            expressionCtrl = root.AddComponent<AnimeExpressionController>();
            expressionCtrl.BindRenderers(bodyR, faceR);
            return root;
        }

        /// <summary>无骨骼模型便捷重载（保持旧调用方兼容，内部仍走新入口但 HasSkins=false）。</summary>
        public static GameObject InstantiateCharacter(
            string glbResourcePath,
            Transform parent,
            float scale,
            float yOffset,
            float yawOffset,
            out AnimeExpressionController expressionCtrl)
        {
            return InstantiateCharacter(glbResourcePath, parent, scale, yOffset, yawOffset,
                out expressionCtrl, out CharacterSkeletonAnimator _);
        }

        #endregion

        #region 非蒙皮路径（原逻辑零回归）

        private static MeshRenderer CreatePart(Transform parent, string partName, Mesh mesh, Material mat)
        {
            GameObject go = new GameObject(partName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
            return mr;
        }

        #endregion

        #region 蒙皮路径（Skins 新逻辑）

        /// <summary>
        /// 递归重建骨骼树：按 glTF nodes.children 父子关系创建 Transform 层级，
        /// 右手系 → 左手系（位置 X 翻转，四元数 Y/Z 分量翻转）。
        /// 对使用 matrix 的节点做 matrix 分解。
        /// 返回所有骨骼 Transform 数组（按 skins[0].joints 顺序）。
        /// </summary>
        private static Transform[] BuildSkeletonTree(Transform root, CachedModelData data)
        {
            GltfNode[] nodes = data.Nodes;
            if (nodes == null) return new Transform[0];

            Transform[] allBones = new Transform[nodes.Length];

            // 第一遍：为所有 nodes 创建 GameObject + Transform
            for (int i = 0; i < nodes.Length; i++)
            {
                var gn = nodes[i];
                if (gn == null) continue;
                GameObject go = new GameObject(gn.name ?? ("joint_" + i));
                allBones[i] = go.transform;
            }

            // 第二遍：建立父子关系 + 写入左手系 localTRS
            for (int i = 0; i < nodes.Length; i++)
            {
                var gn = nodes[i];
                Transform t = allBones[i];
                if (gn == null || t == null) continue;

                // 先找 parent（第一个 children 包含我的节点）；若无 parent 则挂 root 下
                Transform parent = root;
                for (int p = 0; p < nodes.Length; p++)
                {
                    if (nodes[p] != null && nodes[p].children != null)
                    {
                        foreach (int cIdx in nodes[p].children)
                        {
                            if (cIdx == i && allBones[p] != null) { parent = allBones[p]; break; }
                        }
                    }
                }
                t.SetParent(parent, false);

                // 写入左手系 local TRS
                Vector3 localPos;
                Quaternion localRot;
                Vector3 localScale = Vector3.one;

                if (gn.matrix != null && gn.matrix.Length == 16)
                {
                    // matrix 路径：列主序 → 左手系矩阵
                    Matrix4x4 m = ReadMatrix(gn.matrix);
                    // 左手系镜像：M_unity = S_diag(-1,1,1,1) * M_gltf * S_diag(-1,1,1,1)
                    Matrix4x4 mirror = new Matrix4x4();
                    mirror.SetColumn(0, new Vector4(-1, 0, 0, 0));
                    mirror.SetColumn(1, new Vector4(0, 1, 0, 0));
                    mirror.SetColumn(2, new Vector4(0, 0, 1, 0));
                    mirror.SetColumn(3, new Vector4(0, 0, 0, 1));
                    Matrix4x4 um = mirror * m * mirror;
                    var tup = DecomposeMatrix(um);
                    localPos = tup.position;
                    localRot = tup.rotation;
                    localScale = tup.scale;
                }
                else
                {
                    // TRS 路径
                    if (gn.translation != null && gn.translation.Length == 3)
                        localPos = new Vector3(-gn.translation[0], gn.translation[1], gn.translation[2]);
                    else
                        localPos = Vector3.zero;

                    if (gn.rotation != null && gn.rotation.Length == 4)
                        // 右手系四元数 → 左手系：翻 Y 和 Z（Unity docs 推荐做法）
                        localRot = new Quaternion(gn.rotation[0], -gn.rotation[1], -gn.rotation[2], gn.rotation[3]);
                    else
                        localRot = Quaternion.identity;

                    if (gn.scale != null && gn.scale.Length == 3)
                        localScale = new Vector3(gn.scale[0], gn.scale[1], gn.scale[2]);
                }

                t.localPosition = localPos;
                t.localRotation = localRot;
                t.localScale = localScale;
            }

            return allBones;
        }

        private static Matrix4x4 ReadMatrix(float[] colMajor16)
        {
            Matrix4x4 m = Matrix4x4.identity;
            for (int col = 0; col < 4; col++)
                for (int row = 0; row < 4; row++)
                    m[row, col] = colMajor16[col * 4 + row];
            return m;
        }

        private static (Vector3 position, Quaternion rotation, Vector3 scale) DecomposeMatrix(Matrix4x4 m)
        {
            // 简单稳定的 SVD 分解：取 scale 为各列向量长度，旋转用列向量归一化
            Vector3 c0 = new Vector3(m[0, 0], m[1, 0], m[2, 0]);
            Vector3 c1 = new Vector3(m[0, 1], m[1, 1], m[2, 1]);
            Vector3 c2 = new Vector3(m[0, 2], m[1, 2], m[2, 2]);

            float sx = c0.magnitude;
            float sy = c1.magnitude;
            float sz = c2.magnitude;

            Vector3 n0 = sx > 1e-8f ? c0 / sx : Vector3.right;
            Vector3 n1 = sy > 1e-8f ? c1 / sy : Vector3.up;
            Vector3 n2 = sz > 1e-8f ? c2 / sz : Vector3.forward;

            Quaternion rot = Quaternion.LookRotation(n2, n1);
            // 校正 Z 轴为 n2（LookRotation 的 forward 是 Z）
            Vector3 fwd = rot * Vector3.forward;
            rot = Quaternion.FromToRotation(fwd, n2) * rot;

            Vector3 pos = new Vector3(m[0, 3], m[1, 3], m[2, 3]);
            return (pos, rot, new Vector3(sx, sy, sz));
        }

        private static Transform FindBoneByName(Transform[] bones, string name)
        {
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null && bones[i].name == name) return bones[i];
            return null;
        }

        private static void CreateWeaponSocket(Transform[] bones)
        {
            Transform handR = FindBoneByName(bones, "Hand_R") ?? FindBoneByName(bones, "hand_R");
            Transform chest = FindBoneByName(bones, "Chest");
            Transform anchor = handR ?? chest;
            if (anchor == null) return;
            // 若已存在则跳过（缓存命中时不会重建）
            if (anchor.Find("WeaponSocket") != null) return;
            var socketGO = new GameObject("WeaponSocket");
            socketGO.transform.SetParent(anchor, false);
            socketGO.transform.localPosition = new Vector3(0.05f, 0.0f, 0.12f);
            socketGO.transform.localRotation = Quaternion.Euler(-10f, 0f, 0f);
        }

        private static SkinnedMeshRenderer CreateSkinnedPart(Transform parent, string partName,
            Mesh mesh, Material mat, Transform[] allBones, Transform rootBone,
            Matrix4x4[] bindposes, int[] skinJointIndices, int rootJointInSkin)
        {
            GameObject go = new GameObject(partName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            SkinnedMeshRenderer smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.sharedMaterial = mat;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            smr.receiveShadows = true;
            smr.rootBone = rootBone;
            // mesh.boneWeights 的 jointIndex 指向 skinJointIndices → 用 skins[0].joints 顺序骨骼
            Transform[] bonesArr = new Transform[skinJointIndices.Length];
            for (int i = 0; i < skinJointIndices.Length; i++)
                bonesArr[i] = allBones[skinJointIndices[i]];
            smr.bones = bonesArr;
            return smr;
        }

        #endregion

        #region GLB 解析（含 Skins 检测）

        private static CachedModelData GetOrLoad(string resourcePath)
        {
            if (_cache.TryGetValue(resourcePath, out CachedModelData cached) && cached != null && cached.BodyMesh != null)
            {
                return cached;
            }

            TextAsset asset = Resources.Load<TextAsset>(resourcePath);
            if (asset == null || asset.bytes == null || asset.bytes.Length < 28)
            {
                Debug.LogWarning("[GlbCharacterModelLoader] 未找到角色资源 TextAsset: Resources/" + resourcePath + ".bytes");
                return null;
            }

            try
            {
                CachedModelData parsed = ParseGlb(asset.bytes, resourcePath);
                if (parsed != null)
                {
                    _cache[resourcePath] = parsed;
                }
                return parsed;
            }
            catch (Exception e)
            {
                Debug.LogError("[GlbCharacterModelLoader] 解析 GLB 失败 (" + resourcePath + "): " + e.Message);
                return null;
            }
        }

        private static CachedModelData ParseGlb(byte[] bytes, string label)
        {
            uint magic = BitConverter.ToUInt32(bytes, 0);
            if (magic != 0x46546C67)
            {
                Debug.LogError("[GlbCharacterModelLoader] 非法 GLB 文件头: " + label);
                return null;
            }

            int jsonLen = (int)BitConverter.ToUInt32(bytes, 12);
            string jsonStr = Encoding.UTF8.GetString(bytes, 20, jsonLen);
            GltfRoot gltf = JsonUtility.FromJson<GltfRoot>(jsonStr);
            if (gltf == null || gltf.meshes == null || gltf.meshes.Length == 0) return null;

            int binHeaderOff = 20 + jsonLen;
            int binDataOff = binHeaderOff + 8;

            // 检测 Skins：skins 数组非空 + 至少一个 primitive 有 JOINTS_0
            bool hasSkins = gltf.skins != null && gltf.skins.Length > 0;
            bool hasJointsAttr = false;
            if (hasSkins)
            {
                foreach (var mesh in gltf.meshes)
                    foreach (var prim in mesh.primitives)
                        if (prim.attributes != null && prim.attributes.JOINTS_0 >= 0)
                            hasJointsAttr = true;
            }
            hasSkins &= hasJointsAttr;

            // 读取 node_0 世界矩阵（仅非蒙皮路径使用）
            Matrix4x4 nodeMatrix = Matrix4x4.identity;
            if (!hasSkins && gltf.nodes != null)
            {
                for (int i = 0; i < gltf.nodes.Length; i++)
                {
                    var n = gltf.nodes[i];
                    if (n != null && n.name == "node_0" && n.matrix != null && n.matrix.Length == 16)
                    {
                        for (int col = 0; col < 4; col++)
                            for (int row = 0; row < 4; row++)
                                nodeMatrix[row, col] = n.matrix[col * 4 + row];
                        break;
                    }
                }
            }

            CachedModelData result = new CachedModelData();
            result.HasSkins = hasSkins;
            result.Nodes = gltf.nodes;

            // 加载贴图
            if (gltf.images != null && gltf.images.Length > 0)
                result.BodyTexture = LoadEmbeddedTexture(gltf, bytes, binDataOff, 0, TextureWrapMode.Clamp, label + "_BodyTex");
            if (gltf.images != null && gltf.images.Length > 1)
                result.FaceTexture = LoadEmbeddedTexture(gltf, bytes, binDataOff, 1, TextureWrapMode.Repeat, label + "_FaceTex");

            result.BodyMaterial = CreateCharacterMaterial(label + "_MatBody", result.BodyTexture);
            result.FaceMaterial = CreateCharacterMaterial(label + "_MatFace", result.FaceTexture);

            if (hasSkins)
            {
                // ★ 蒙皮路径：Mesh 保持 vertex 原地（骨骼变换由 SkinnedMeshRenderer.bones 驱动）
                result.BodyMesh = BuildSkinnedMesh(gltf, bytes, binDataOff, 0, label + "_BodyMesh");
                if (gltf.meshes.Length > 1)
                    result.FaceMesh = BuildSkinnedMesh(gltf, bytes, binDataOff, 1, label + "_FaceMesh");

                // 读取 inverseBindMatrices（mat4 × joints.Length，列主序）
                GltfSkin skin = gltf.skins[0];
                Matrix4x4[] ibms = ReadInverseBindMatrices(gltf, bytes, binDataOff, skin);
                // 左手系镜像
                for (int i = 0; i < ibms.Length; i++)
                {
                    Matrix4x4 m = ibms[i];
                    // M_unity = S_diag(-1,1,1,1) * M_gltf * S_diag(-1,1,1,1)
                    Matrix4x4 mirror = new Matrix4x4();
                    mirror.SetColumn(0, new Vector4(-1, 0, 0, 0));
                    mirror.SetColumn(1, new Vector4(0, 1, 0, 0));
                    mirror.SetColumn(2, new Vector4(0, 0, 1, 0));
                    mirror.SetColumn(3, new Vector4(0, 0, 0, 1));
                    ibms[i] = mirror * m * mirror;
                }
                result.Bindposes = ibms;
                result.SkinJointIndices = skin.joints;

                // ★ 补写 bindposes 到 Mesh（SkinnedMeshRenderer 必须有）
                if (result.BodyMesh != null) result.BodyMesh.bindposes = ibms;
                if (result.FaceMesh != null) result.FaceMesh.bindposes = ibms;

                // 找 root joint（Hips）
                if (skin.skeleton >= 0 && skin.skeleton < skin.joints.Length)
                    result.RootJointIndex = skin.skeleton;
                else
                    for (int i = 0; i < skin.joints.Length; i++)
                    {
                        int nodeIdx = skin.joints[i];
                        if (nodeIdx >= 0 && nodeIdx < gltf.nodes.Length && gltf.nodes[nodeIdx] != null)
                        {
                            string nm = gltf.nodes[nodeIdx].name;
                            if (nm.Contains("Hips") || nm.Contains("hips") || nm.Contains("Pelvis") || nm.Contains("pelvis"))
                            {
                                result.RootJointIndex = i;
                                break;
                            }
                        }
                    }
            }
            else
            {
                // 非蒙皮路径：保持原逻辑
                result.BodyMesh = BuildUnityMesh(gltf, bytes, binDataOff, 0, nodeMatrix, label + "_BodyMesh");
                if (gltf.meshes.Length > 1)
                    result.FaceMesh = BuildUnityMesh(gltf, bytes, binDataOff, 1, nodeMatrix, label + "_FaceMesh");
            }

            return result;
        }

        private static Matrix4x4[] ReadInverseBindMatrices(GltfRoot gltf, byte[] bytes, int binDataOff, GltfSkin skin)
        {
            if (skin == null || skin.joints == null || skin.inverseBindMatrices < 0) return new Matrix4x4[0];
            GltfAccessor acc = gltf.accessors[skin.inverseBindMatrices];
            GltfBufferView bv = gltf.bufferViews[acc.bufferView];
            int off = binDataOff + bv.byteOffset + acc.byteOffset;
            int jointCount = skin.joints.Length;
            Matrix4x4[] arr = new Matrix4x4[jointCount];
            for (int i = 0; i < jointCount; i++)
            {
                Matrix4x4 m = Matrix4x4.identity;
                for (int col = 0; col < 4; col++)
                    for (int row = 0; row < 4; row++)
                        m[row, col] = BitConverter.ToSingle(bytes, off + i * 64 + col * 16 + row * 4);
                arr[i] = m;
            }
            return arr;
        }

        /// <summary>
        /// 构建 Skinned Mesh：顶点在 glTF 本地空间（不做 node_0 矩阵变换），
        /// 骨骼变换由 SkinnedMeshRenderer.bones 驱动；读取 JOINTS_0 和 WEIGHTS_0 写入 Mesh.boneWeights。
        /// </summary>
        private static Mesh BuildSkinnedMesh(GltfRoot gltf, byte[] bytes, int binDataOff, int meshIdx, string meshName)
        {
            GltfMesh gm = gltf.meshes[meshIdx];
            if (gm == null || gm.primitives == null || gm.primitives.Length == 0) return null;
            GltfPrimitive p = gm.primitives[0];
            if (p.attributes == null || p.attributes.POSITION < 0 || p.indices < 0) return null;

            Vector3[] rawPos = ReadVec3(gltf, bytes, binDataOff, p.attributes.POSITION);
            Vector3[] rawNrm = p.attributes.NORMAL >= 0 ? ReadVec3(gltf, bytes, binDataOff, p.attributes.NORMAL) : null;
            Vector2[] rawUv  = p.attributes.TEXCOORD_0 >= 0 ? ReadVec2(gltf, bytes, binDataOff, p.attributes.TEXCOORD_0) : null;
            int[] rawIdx     = ReadIndices(gltf, bytes, binDataOff, p.indices);

            int vCount = rawPos.Length;
            Vector3[] uPos = new Vector3[vCount];
            Vector3[] uNrm = new Vector3[vCount];
            Vector2[] uUv  = new Vector2[vCount];

            // ★ Skinned Mesh：顶点不做 node_0 矩阵变换，直接左手系镜像
            for (int i = 0; i < vCount; i++)
            {
                uPos[i] = new Vector3(-rawPos[i].x, rawPos[i].y, rawPos[i].z);
                uNrm[i] = rawNrm != null && i < rawNrm.Length
                    ? new Vector3(-rawNrm[i].x, rawNrm[i].y, rawNrm[i].z)
                    : Vector3.up;
                uUv[i] = rawUv != null && i < rawUv.Length
                    ? new Vector2(rawUv[i].x, 1f - rawUv[i].y)
                    : new Vector2(0f, 0f);
            }

            // 翻转三角形绕序
            int[] uTris = new int[rawIdx.Length];
            for (int t = 0; t + 2 < rawIdx.Length; t += 3)
            {
                uTris[t] = rawIdx[t]; uTris[t + 1] = rawIdx[t + 2]; uTris[t + 2] = rawIdx[t + 1];
            }

            Mesh mesh = new Mesh();
            mesh.name = meshName;
            mesh.hideFlags = HideFlags.DontSave;
            if (vCount > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = uPos;
            mesh.normals = uNrm;
            mesh.uv = uUv;
            mesh.triangles = uTris;

            // ★ 读 JOINTS_0 (int[], 长度 vCount * 4) + WEIGHTS_0 (Vector4[], 长度 vCount) → Mesh.boneWeights
            if (p.attributes.JOINTS_0 >= 0 && p.attributes.WEIGHTS_0 >= 0)
            {
                int[] joints = ReadJoints0(gltf, bytes, binDataOff, p.attributes.JOINTS_0);
                Vector4[] weights = ReadWeights0(gltf, bytes, binDataOff, p.attributes.WEIGHTS_0);
                BoneWeight[] bw = new BoneWeight[vCount];
                for (int i = 0; i < vCount; i++)
                {
                    bw[i].boneIndex0 = joints[i * 4 + 0];
                    bw[i].boneIndex1 = joints[i * 4 + 1];
                    bw[i].boneIndex2 = joints[i * 4 + 2];
                    bw[i].boneIndex3 = joints[i * 4 + 3];

                    // ★ 防零归一化（部分导出器权重不全时需兜底）
                    Vector4 w = weights[i];
                    float sum = w.x + w.y + w.z + w.w;
                    if (sum > 1e-5f) w /= sum;
                    else w = new Vector4(1f, 0f, 0f, 0f);

                    bw[i].weight0 = w.x;
                    bw[i].weight1 = w.y;
                    bw[i].weight2 = w.z;
                    bw[i].weight3 = w.w;
                }
                mesh.boneWeights = bw;
            }

            // bindposes 由调用方在 CreateSkinnedPart 前直接赋值 mesh.bindposes = ibms；
            // 这里先挂占位（BuildSkeletonTree 之后才能拿到左手系 bindpose）。
            // 实际赋值时序：ParseGlb 拿到 ibms → CreateSkinnedPart 里 mesh.bindposes = ibms。
            mesh.RecalculateBounds();
            return mesh;
        }

        private static int[] ReadJoints0(GltfRoot gltf, byte[] bytes, int binDataOff, int accIdx)
        {
            GltfAccessor acc = gltf.accessors[accIdx];
            GltfBufferView bv = gltf.bufferViews[acc.bufferView];
            int off = binDataOff + bv.byteOffset + acc.byteOffset;
            // ★ JOINTS_0 是 VEC4，每个顶点存 4 个 joint 索引 → 总元素数 = acc.count * 4
            int totalElems = acc.count * 4;
            int[] raw = new int[totalElems];
            if (acc.componentType == 5123) // UNSIGNED_SHORT (2 字节)
            {
                for (int i = 0; i < totalElems; i++) raw[i] = BitConverter.ToUInt16(bytes, off + i * 2);
            }
            else if (acc.componentType == 5121) // UNSIGNED_BYTE (1 字节)
            {
                for (int i = 0; i < totalElems; i++) raw[i] = bytes[off + i];
            }
            else
            {
                for (int i = 0; i < totalElems; i++) raw[i] = BitConverter.ToInt32(bytes, off + i * 4);
            }
            return raw;
        }

        private static Vector4[] ReadWeights0(GltfRoot gltf, byte[] bytes, int binDataOff, int accIdx)
        {
            GltfAccessor acc = gltf.accessors[accIdx];
            GltfBufferView bv = gltf.bufferViews[acc.bufferView];
            int off = binDataOff + bv.byteOffset + acc.byteOffset;
            Vector4[] arr = new Vector4[acc.count];
            if (acc.componentType == 5126) // FLOAT
            {
                for (int i = 0; i < acc.count; i++)
                {
                    int o = off + i * 16;
                    arr[i] = new Vector4(
                        BitConverter.ToSingle(bytes, o),
                        BitConverter.ToSingle(bytes, o + 4),
                        BitConverter.ToSingle(bytes, o + 8),
                        BitConverter.ToSingle(bytes, o + 12));
                }
            }
            else if (acc.componentType == 5123) // UNSIGNED_SHORT (归一化 / 65535)
            {
                for (int i = 0; i < acc.count; i++)
                {
                    int o = off + i * 8;
                    arr[i] = new Vector4(
                        BitConverter.ToUInt16(bytes, o) / 65535f,
                        BitConverter.ToUInt16(bytes, o + 2) / 65535f,
                        BitConverter.ToUInt16(bytes, o + 4) / 65535f,
                        BitConverter.ToUInt16(bytes, o + 6) / 65535f);
                }
            }
            else if (acc.componentType == 5121) // UNSIGNED_BYTE (归一化 / 255)
            {
                for (int i = 0; i < acc.count; i++)
                {
                    int o = off + i * 4;
                    arr[i] = new Vector4(
                        bytes[o] / 255f,
                        bytes[o + 1] / 255f,
                        bytes[o + 2] / 255f,
                        bytes[o + 3] / 255f);
                }
            }
            else
            {
                for (int i = 0; i < acc.count; i++) arr[i] = new Vector4(0.25f, 0.25f, 0.25f, 0.25f);
            }
            return arr;
        }

        #endregion

        #region 非蒙皮 Mesh 构建 + 辅助读取（保持不变）

        private static Mesh BuildUnityMesh(GltfRoot gltf, byte[] bytes, int binDataOff, int meshIdx, Matrix4x4 nodeMatrix, string meshName)
        {
            GltfMesh gm = gltf.meshes[meshIdx];
            if (gm == null || gm.primitives == null || gm.primitives.Length == 0) return null;
            GltfPrimitive p = gm.primitives[0];
            if (p.attributes == null || p.attributes.POSITION < 0 || p.indices < 0) return null;

            Vector3[] rawPos = ReadVec3(gltf, bytes, binDataOff, p.attributes.POSITION);
            Vector3[] rawNrm = p.attributes.NORMAL >= 0 ? ReadVec3(gltf, bytes, binDataOff, p.attributes.NORMAL) : null;
            Vector2[] rawUv  = p.attributes.TEXCOORD_0 >= 0 ? ReadVec2(gltf, bytes, binDataOff, p.attributes.TEXCOORD_0) : null;
            int[] rawIdx     = ReadIndices(gltf, bytes, binDataOff, p.indices);

            int vCount = rawPos.Length;
            Vector3[] uPos = new Vector3[vCount];
            Vector3[] uNrm = new Vector3[vCount];
            Vector2[] uUv  = new Vector2[vCount];

            for (int i = 0; i < vCount; i++)
            {
                Vector3 wp = nodeMatrix.MultiplyPoint3x4(rawPos[i]);
                uPos[i] = new Vector3(-wp.x, wp.y, wp.z);

                if (rawNrm != null && i < rawNrm.Length)
                {
                    Vector3 wn = nodeMatrix.MultiplyVector(rawNrm[i]).normalized;
                    uNrm[i] = new Vector3(-wn.x, wn.y, wn.z);
                }
                else uNrm[i] = Vector3.up;

                if (rawUv != null && i < rawUv.Length)
                    uUv[i] = new Vector2(rawUv[i].x, 1f - rawUv[i].y);
            }

            int[] uTris = new int[rawIdx.Length];
            for (int t = 0; t + 2 < rawIdx.Length; t += 3)
            {
                uTris[t] = rawIdx[t]; uTris[t + 1] = rawIdx[t + 2]; uTris[t + 2] = rawIdx[t + 1];
            }

            Mesh mesh = new Mesh();
            mesh.name = meshName;
            mesh.hideFlags = HideFlags.DontSave;
            if (vCount > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = uPos; mesh.normals = uNrm; mesh.uv = uUv; mesh.triangles = uTris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3[] ReadVec3(GltfRoot gltf, byte[] bytes, int binDataOff, int accIdx)
        {
            GltfAccessor acc = gltf.accessors[accIdx];
            GltfBufferView bv = gltf.bufferViews[acc.bufferView];
            int off = binDataOff + bv.byteOffset + acc.byteOffset;
            Vector3[] arr = new Vector3[acc.count];
            for (int i = 0; i < acc.count; i++)
            {
                int o = off + i * 12;
                arr[i] = new Vector3(
                    BitConverter.ToSingle(bytes, o),
                    BitConverter.ToSingle(bytes, o + 4),
                    BitConverter.ToSingle(bytes, o + 8));
            }
            return arr;
        }

        private static Vector2[] ReadVec2(GltfRoot gltf, byte[] bytes, int binDataOff, int accIdx)
        {
            GltfAccessor acc = gltf.accessors[accIdx];
            GltfBufferView bv = gltf.bufferViews[acc.bufferView];
            int off = binDataOff + bv.byteOffset + acc.byteOffset;
            Vector2[] arr = new Vector2[acc.count];
            for (int i = 0; i < acc.count; i++)
            {
                int o = off + i * 8;
                arr[i] = new Vector2(
                    BitConverter.ToSingle(bytes, o),
                    BitConverter.ToSingle(bytes, o + 4));
            }
            return arr;
        }

        private static int[] ReadIndices(GltfRoot gltf, byte[] bytes, int binDataOff, int accIdx)
        {
            GltfAccessor acc = gltf.accessors[accIdx];
            GltfBufferView bv = gltf.bufferViews[acc.bufferView];
            int off = binDataOff + bv.byteOffset + acc.byteOffset;
            int[] arr = new int[acc.count];
            if (acc.componentType == 5125)
                for (int i = 0; i < acc.count; i++) arr[i] = (int)BitConverter.ToUInt32(bytes, off + i * 4);
            else if (acc.componentType == 5123)
                for (int i = 0; i < acc.count; i++) arr[i] = BitConverter.ToUInt16(bytes, off + i * 2);
            else if (acc.componentType == 5121)
                for (int i = 0; i < acc.count; i++) arr[i] = bytes[off + i];
            return arr;
        }

        private static Texture2D LoadEmbeddedTexture(GltfRoot gltf, byte[] bytes, int binDataOff, int imageIdx, TextureWrapMode wrapMode, string texName)
        {
            if (imageIdx < 0 || imageIdx >= gltf.images.Length) return null;
            int bvIdx = gltf.images[imageIdx].bufferView;
            if (bvIdx < 0 || bvIdx >= gltf.bufferViews.Length) return null;
            GltfBufferView bv = gltf.bufferViews[bvIdx];
            byte[] pngBytes = new byte[bv.byteLength];
            Buffer.BlockCopy(bytes, binDataOff + bv.byteOffset, pngBytes, 0, bv.byteLength);
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, false);
            tex.name = texName; tex.hideFlags = HideFlags.DontSave;
            tex.LoadImage(pngBytes, false);
            tex.wrapMode = wrapMode; tex.filterMode = FilterMode.Bilinear;
            tex.Apply(true, true);
            return tex;
        }

        private static Material CreateCharacterMaterial(string matName, Texture2D mainTex)
        {
            Material mat = SafeMaterialFactory.CreateLitMaterial(matName);
            if (mat == null) return null;
            if (mainTex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", mainTex);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.18f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);
            return mat;
        }

        #endregion
    }
}
