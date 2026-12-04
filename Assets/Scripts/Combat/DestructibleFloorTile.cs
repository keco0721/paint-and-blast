using UnityEngine;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 可破坏地板的单块方块（橡皮擦机制）。
    ///
    /// 职责：
    /// - 记录自身在地板网格里的唯一编号 <see cref="TileId"/>（ushort）。
    ///   联机层只同步这个编号，不做实时 CSG 布尔运算（见 docs/Architecture.md §3）；
    /// - 被橡皮擦命中时关闭渲染与碰撞（<see cref="Erase"/>），回合重置时恢复（<see cref="Restore"/>）。
    ///
    /// 性能：MeshRenderer / Collider 在 Awake 缓存；帧循环内不调用 GetComponent，也不产生任何 GC。
    /// </summary>
    [RequireComponent(typeof(MeshRenderer), typeof(BoxCollider))]
    public class DestructibleFloorTile : MonoBehaviour
    {
        #region 联机契约成员

        /// <summary>本方块在地板网格里的编号（行主序连续编号，0 起）。</summary>
        public ushort TileId { get; private set; }

        /// <summary>本方块是否已被擦除。</summary>
        public bool IsErased { get; private set; }

        #endregion

        #region 运行时状态

        private MeshRenderer _renderer;
        private Collider _collider;

        #endregion

        #region Unity 生命周期

        private void Awake()
        {
            _renderer = GetComponent<MeshRenderer>();
            _collider = GetComponent<Collider>();
        }

        #endregion

        #region 公开接口

        /// <summary>
        /// 初始化编号。生成网格时由 DestructibleFloorGrid 调用。
        /// </summary>
        /// <param name="id">本方块的编号（行主序连续编号）。</param>
        public void Initialize(ushort id)
        {
            TileId = id;
            IsErased = false;
        }

        /// <summary>
        /// 重新缓存 MeshRenderer 与 Collider 引用。
        /// 场景预生成的方块若在 Awake 之后才补挂组件，需要调用一次本方法，
        /// 否则 <see cref="Erase"/> / <see cref="Restore"/> 拿不到引用。
        /// </summary>
        public void RefreshCachedComponents()
        {
            _renderer = GetComponent<MeshRenderer>();
            _collider = GetComponent<Collider>();
        }

        /// <summary>
        /// 擦除本方块：关闭渲染与碰撞（方块"消失"，但 GameObject 保留以便回合重置时恢复）。
        /// </summary>
        public void Erase()
        {
            if (IsErased)
            {
                return;
            }

            IsErased = true;

            if (_renderer != null)
            {
                _renderer.enabled = false;
            }

            if (_collider != null)
            {
                _collider.enabled = false;
            }
        }

        /// <summary>
        /// 恢复本方块：重新开启渲染与碰撞。
        /// </summary>
        public void Restore()
        {
            if (!IsErased)
            {
                return;
            }

            IsErased = false;

            if (_renderer != null)
            {
                _renderer.enabled = true;
            }

            if (_collider != null)
            {
                _collider.enabled = true;
            }
        }

        #endregion
    }
}
