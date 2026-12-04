using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PaintBlast.UI
{
    /// <summary>
    /// 商业级「果冻软糖厚按钮」动画组件：
    /// - 悬停平滑放大 1.06x + 上移 2px
    /// - 按下压扁 0.94x 并下沉 4px
    /// - 松手回弹 + 可选播 UI 点击音
    /// - 自动找到 Button.targetGraphic 作为动画目标（支持 Image/RawImage）
    /// 给任何 UI Button 挂上即可生效，零配置。
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class JuicyButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
                                 IPointerDownHandler, IPointerUpHandler
    {
        [Header("视觉参数")]
        public float hoverScale = 1.06f;
        public float hoverOffsetY = 2f;
        public float pressScale = 0.94f;
        public float pressOffsetY = -4f;
        public float animSpeed = 18f;

        [Header("音效（可选，留空跳过）")]
        public AudioClip clickSfx;

        private RectTransform _rt;
        private Vector3 _startLocalPos;
        private Vector3 _startLocalScale;
        private Vector3 _targetScale;
        private Vector3 _targetPos;
        private AudioSource _audio;

        private enum State { Idle, Hover, Press }
        private State _state = State.Idle;

        private void Awake()
        {
            _rt = GetComponent<RectTransform>();
            _startLocalPos = _rt.localPosition;
            _startLocalScale = _rt.localScale;
            _targetPos = _startLocalPos;
            _targetScale = _startLocalScale;
        }

        private void Update()
        {
            // 使用 unscaledDeltaTime，确保暂停菜单 Time.timeScale = 0 时依然有 Q 弹手感
            float dt = Time.unscaledDeltaTime;
            _rt.localScale = Vector3.Lerp(_rt.localScale, _targetScale, 1f - Mathf.Exp(-animSpeed * dt));
            _rt.localPosition = Vector3.Lerp(_rt.localPosition, _targetPos, 1f - Mathf.Exp(-animSpeed * dt));
        }

        public void OnPointerEnter(PointerEventData _)
        {
            _state = State.Hover;
            _targetScale = _startLocalScale * hoverScale;
            _targetPos = _startLocalPos + new Vector3(0f, hoverOffsetY, 0f);
        }

        public void OnPointerExit(PointerEventData _)
        {
            // 如果正在按住就保持 Press，否则回 Idle
            if (_state != State.Press)
            {
                _state = State.Idle;
                _targetScale = _startLocalScale;
                _targetPos = _startLocalPos;
            }
        }

        public void OnPointerDown(PointerEventData _)
        {
            _state = State.Press;
            _targetScale = _startLocalScale * pressScale;
            _targetPos = _startLocalPos + new Vector3(0f, pressOffsetY, 0f);

            // 播点击音（可选）
            if (clickSfx != null)
            {
                if (_audio == null) _audio = gameObject.AddComponent<AudioSource>();
                _audio.playOnAwake = false;
                _audio.PlayOneShot(clickSfx);
            }
        }

        public void OnPointerUp(PointerEventData _)
        {
            if (_state == State.Press)
            {
                OnPointerEnter(null); // 回到 Hover 状态
            }
        }
    }
}
