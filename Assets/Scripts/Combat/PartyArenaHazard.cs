using UnityEngine;
using PaintBlast.Core;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 天空画盘浮岛 · 派对地图机关脚本集合。
    /// SafeMaterialFactory 兜底所有运行时造材质。
    /// </summary>
    public class PartyArenaHazard : MonoBehaviour
    {
        // 仅作命名空间锚点，方便 ReSharper/ Rider 找到同目录下的 Hazard 类集合。
    }

    /// <summary>
    /// 明黄蹦床垫：踩上立即给角色巨大上抛冲量。
    /// 挂在 ValorantArenaBuilder.BuildBouncePads 生成的 Cube 上。
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class PartyBouncyPad : MonoBehaviour
    {
        [Header("弹跳配置")]
        public float bounceForce = 13.5f;  // 初始弹跳上抛速度（m/s）
        public float cooldown = 0.35f;     // 每个角色踩上的冷却

        private BoxCollider _trigger;

        private void Awake()
        {
            _trigger = GetComponent<BoxCollider>();
            if (_trigger != null) _trigger.isTrigger = false; // 让 CharacterController.Move 能触发 OnControllerColliderHit
        }

        // 对物理刚体（比如掉落的弹丸、掉落的掩体）也生效
        private void OnCollisionEnter(Collision collision)
        {
            var rb = collision.rigidbody;
            if (rb != null && !rb.isKinematic)
            {
                Vector3 impulse = Vector3.up * bounceForce * rb.mass;
                rb.AddForce(impulse, ForceMode.Impulse);
            }
        }

        // 对角色 / FirstPersonPlayerController / SimpleAvatarCharacter：
        // 1) FirstPersonPlayerController 有 AddImpulse；
        // 2) SimpleAvatarCharacter → AvatarCombatMotor.ApplyKnockback
        private void OnTriggerEnter(Collider other)
        {
            ApplyBounce(other);
        }

        private void ApplyBounce(Collider other)
        {
            if (other == null) return;

            // 角色 FirstPersonPlayerController
            var fpc = other.GetComponentInParent<FirstPersonPlayerController>();
            if (fpc != null)
            {
                fpc.AddImpulse(Vector3.up * bounceForce);
                return;
            }

            // AI 小团子 SimpleAvatarCharacter → AvatarCombatMotor 里会把 _velocity.y 设上抛
            var avatar = other.GetComponentInParent<SimpleAvatarCharacter>();
            if (avatar != null)
            {
                var motor = avatar.GetComponent<AvatarCombatMotor>();
                if (motor != null) motor.ApplyVerticalLaunch(bounceForce);
                return;
            }

            // 物理 Rigidbody 兜底
            var rb = other.GetComponentInParent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                rb.AddForce(Vector3.up * bounceForce * rb.mass, ForceMode.Impulse);
            }
        }
    }

    /// <summary>
    /// 旋转大画笔扫荡杆：挂在主岛中心，绕 Y 轴匀速旋转（32°/s），
    /// 撞到玩家或团子施加水平推飞 + 轻微上挑（Party 娱乐感）。
    /// </summary>
    public class RotatingPaintBrush : MonoBehaviour
    {
        [Header("旋转配置")]
        public float rotSpeed = 32f;       // °/s 绕 Y
        public float knockbackSpeed = 14f; // 推飞初速度（m/s）
        public float upLift = 3.5f;        // 上挑（m/s）

        private Transform _arm;

        private void Awake()
        {
            // 找到横杆 GameObject（子节点里的 "Arm"）
            var armGo = transform.Find("Arm");
            if (armGo == null) armGo = transform.Find("Arm_Brush");
            _arm = armGo;

            // 让 Arm 加上 Trigger —— 让 OnTriggerEnter 能撞到角色（CharacterController 也会触发 Trigger）
            if (_arm != null)
            {
                foreach (var col in _arm.GetComponentsInChildren<Collider>())
                {
                    col.isTrigger = true;
                }
            }
        }

        private void Update()
        {
            // 根节点绕 Y 匀速旋转，Arm 跟随
            transform.Rotate(0f, rotSpeed * Time.deltaTime, 0f, Space.World);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other == null) return;
            // 只处理角色 / 玩家（跳过弹丸、掩体等）
            var avatar = other.GetComponentInParent<SimpleAvatarCharacter>();
            var fpc = other.GetComponentInParent<FirstPersonPlayerController>();
            if (avatar == null && fpc == null) return;

            // 推飞方向：画笔的切线方向（大致是 transform.right 或 transform.forward）
            Vector3 pushDir = transform.forward;
            if (Vector3.Dot(pushDir, other.transform.position - transform.position) < 0f)
                pushDir = -pushDir;

            Vector3 impulse = pushDir * knockbackSpeed + Vector3.up * upLift;

            if (fpc != null) fpc.AddImpulse(impulse);
            if (avatar != null)
            {
                var motor = avatar.GetComponent<AvatarCombatMotor>();
                if (motor != null) motor.ApplyKnockback(impulse);
            }
        }
    }
}
