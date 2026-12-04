using UnityEngine;
using PaintBlast.Combat;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 统一运动板块脚本：零 GC 帧循环，支持 4 种模式。
    ///   LinearPingPong   — 往返滑行桥
    ///   VerticalElevator — 升降电梯
    ///   RotateTurntable  — 自转大转盘
    ///   SwingPendulum    — 摆动钟摆（碰到玩家/AI 时施加派对击飞）
    /// 
    /// 玩家（CharacterController）站在板块上时，LateUpdate 算平台帧位移增量 deltaPos/deltaYaw
    /// 同步带动，防止从运动板块上滑落。
    /// </summary>
    [DisallowMultipleComponent]
    public class MovingArenaPlatform : MonoBehaviour
    {
        public enum PlatformMode
        {
            LinearPingPong,
            VerticalElevator,
            RotateTurntable,
            SwingPendulum,
        }

        [Header("运动模式")]
        public PlatformMode mode = PlatformMode.LinearPingPong;

        [Header("往返滑行桥参数 (LinearPingPong)")]
        public Vector3 linearAxis = Vector3.right;   // 滑行方向（本地轴）
        public float linearAmplitude = 8f;            // 往返距离（单方向）
        public float linearPeriod = 6f;               // 完整往返周期（秒）

        [Header("升降电梯参数 (VerticalElevator)")]
        public float elevatorTopY = 16f;              // 顶层高度（本地 Y）
        public float elevatorBottomY = 0f;            // 底层高度（本地 Y）
        public float elevatorPeriod = 10f;            // 完整升降周期（秒）

        [Header("自转转盘参数 (RotateTurntable)")]
        public float turntableSpeedDeg = 20f;         // 旋转速度（度/秒，正=顺时针俯视）

        [Header("钟摆参数 (SwingPendulum)")]
        public float swingAmplitudeDeg = 35f;         // 摆动幅度（单侧角度）
        public float swingPeriod = 4.5f;              // 完整摆动周期（秒）
        public float swingKnockbackForce = 18f;       // 碰到玩家/AI 的派对击飞力度

        [Header("共用")]
        public bool moveOnAwake = true;
        public float phaseOffset = 0f;

        // ─── 运行时缓存（帧循环零 GC） ───
        private Vector3 _originLocalPos;
        private Quaternion _originLocalRot;
        private float _time;
        private bool _moving;

        // ★ 帧位移增量（供 LateUpdate 给 CharacterController 同步玩家用）
        private Vector3 _deltaPosFrame;
        private Vector3 _deltaYawFrame; // 仅 Y 轴有意义

        private void Awake()
        {
            _originLocalPos = transform.localPosition;
            _originLocalRot = transform.localRotation;
            _time = phaseOffset;
            _moving = moveOnAwake;
        }

        public void SetMoving(bool v) { _moving = v; }

        private void Update()
        {
            if (!_moving) return;
            float dt = Time.deltaTime;
            _time += dt;

            Vector3 prevLocal = transform.localPosition;
            Quaternion prevLocalRot = transform.localRotation;

            switch (mode)
            {
                case PlatformMode.LinearPingPong:   TickLinear(); break;
                case PlatformMode.VerticalElevator: TickElevator(); break;
                case PlatformMode.RotateTurntable:  TickTurntable(); break;
                case PlatformMode.SwingPendulum:    TickPendulum(); break;
            }

            // ★ 计算帧增量（本地空间 → 世界空间）
            Vector3 newLocalPos = transform.localPosition;
            Vector3 localDelta = newLocalPos - prevLocal;
            // 把本地增量转到世界空间（简化：用 parent 的 rotation 向量）
            Transform parent = transform.parent;
            _deltaPosFrame = parent != null ? parent.rotation * localDelta : localDelta;
            _deltaYawFrame = Vector3.zero;
            if (mode == PlatformMode.RotateTurntable)
            {
                // 直接用带符号的角速度增量，确保玩家跟随转盘方向一致
                _deltaYawFrame = new Vector3(0f, turntableSpeedDeg * dt, 0f);
            }
        }

        /// <summary>供玩家 CharacterController.LateUpdate 读取，防止从运动板块滑落。</summary>
        public Vector3 FrameDeltaWorldPos => _deltaPosFrame;
        public float   FrameDeltaYawDeg   => _deltaYawFrame.y;

        // ─── 四种运动 tick（纯数学，零 GC） ───

        private void TickLinear()
        {
            float t = (_time % linearPeriod) / linearPeriod;
            float s = Mathf.Sin(t * Mathf.PI * 2f);
            Vector3 offset = linearAxis.normalized * s * linearAmplitude;
            transform.localPosition = _originLocalPos + offset;
        }

        private void TickElevator()
        {
            float t = (_time % elevatorPeriod) / elevatorPeriod;
            float s = Mathf.Sin(t * Mathf.PI * 2f) * 0.5f + 0.5f; // 0~1 往返
            float y = Mathf.Lerp(elevatorBottomY, elevatorTopY, s);
            Vector3 p = _originLocalPos;
            p.y = y;
            transform.localPosition = p;
        }

        private void TickTurntable()
        {
            float deg = turntableSpeedDeg * Time.deltaTime;
            transform.Rotate(0f, deg, 0f, Space.Self);
        }

        private void TickPendulum()
        {
            float t = (_time % swingPeriod) / swingPeriod;
            float s = Mathf.Sin(t * Mathf.PI * 2f);
            float angle = s * swingAmplitudeDeg;
            // 绕 X 轴摆动（本地）—— 钟摆挂在顶部铰链朝下摆
            Quaternion pend = _originLocalRot * Quaternion.Euler(angle, 0f, 0f);
            transform.localRotation = pend;
        }

        // ─── 钟摆击飞玩家/AI（OnTriggerEnter） ───
        private void OnTriggerEnter(Collider other)
        {
            if (mode != PlatformMode.SwingPendulum) return;
            var motor = other.GetComponentInParent<AvatarCombatMotor>();
            if (motor != null)
            {
                Vector3 dir = (other.transform.position - transform.position).normalized + Vector3.up * 0.6f;
                motor.ApplyKnockback(dir * swingKnockbackForce);
                return;
            }
            var fp = other.GetComponentInParent<FirstPersonPlayerController>();
            if (fp != null)
            {
                Vector3 dir = (other.transform.position - transform.position).normalized + Vector3.up * 0.6f;
                fp.AddImpulse(dir * swingKnockbackForce);
            }
        }
    }
}
