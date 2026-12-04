using UnityEngine;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 2×2 颜艺表情枚举（对应 skill_04_urp_liltoon.md 规定象限）：
    /// 左下 = 正常 (0, 0)，右下 = 咬牙开火 (0.5, 0)，左上 = 惊恐受击 (0, 0.5)，右上 = 蚊香眼淘汰 (0.5, 0.5)。
    /// </summary>
    public enum AnimeExpressionType
    {
        Normal = 0,
        Fire = 1,
        Hit = 2,
        KO = 3
    }

    /// <summary>
    /// 零 GC 角色表情与颜料溅身控制器：
    /// - 严格使用缓存的 MaterialPropertyBlock，禁止访问 renderer.material 克隆材质；
    /// - Update() 零分配，自动管理临时受击/开火表情回弹至 Normal。
    /// </summary>
    public class AnimeExpressionController : MonoBehaviour
    {
        private static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int MainTexStId = Shader.PropertyToID("_MainTex_ST");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SplatterColorId = Shader.PropertyToID("_SplatterColor");
        private static readonly int SplatterAmountId = Shader.PropertyToID("_SplatterAmount");

        private static readonly Vector4 StNormal = new Vector4(1f, 1f, 0f, 0f);
        private static readonly Vector4 StFire   = new Vector4(1f, 1f, 0.5f, 0f);
        private static readonly Vector4 StHit    = new Vector4(1f, 1f, 0f, 0.5f);
        private static readonly Vector4 StKO     = new Vector4(1f, 1f, 0.5f, 0.5f);

        private Renderer _bodyRenderer;
        private Renderer _faceRenderer;
        private MaterialPropertyBlock _faceMpb;
        private MaterialPropertyBlock _bodyMpb;

        private AnimeExpressionType _currentExpression = AnimeExpressionType.Normal;
        private float _revertTimer;
        private bool _hasRevertTimer;
        private float _splatterAmount;
        private Color _splatterColor = Color.white;

        public AnimeExpressionType CurrentExpression => _currentExpression;

        public void BindRenderers(Renderer bodyRenderer, Renderer faceRenderer)
        {
            _bodyRenderer = bodyRenderer;
            _faceRenderer = faceRenderer;
            if (_faceMpb == null) _faceMpb = new MaterialPropertyBlock();
            if (_bodyMpb == null) _bodyMpb = new MaterialPropertyBlock();
            ApplyExpressionImmediate(AnimeExpressionType.Normal);
        }

        /// <summary>
        /// 切换表情；duration > 0 时自动在 duration 秒后切回 Normal（例如开火/受击瞬态表情）。
        /// </summary>
        public void SetExpression(AnimeExpressionType expression, float duration = 0f)
        {
            if (expression == AnimeExpressionType.KO)
            {
                _hasRevertTimer = false;
                _revertTimer = 0f;
            }
            else if (duration > 0f)
            {
                _hasRevertTimer = true;
                _revertTimer = duration;
            }
            else
            {
                _hasRevertTimer = false;
                _revertTimer = 0f;
            }

            if (_currentExpression != expression)
            {
                ApplyExpressionImmediate(expression);
            }
        }

        /// <summary>受击颜料溅身反馈（同步写入 LilToon _SplatterColor/_SplatterAmount 及 URP 轻微染色）。</summary>
        public void ApplyPaintSplatter(Color paintColor, float addAmount = 0.28f)
        {
            if (_bodyRenderer == null) return;
            if (_bodyMpb == null) _bodyMpb = new MaterialPropertyBlock();

            _splatterColor = paintColor;
            _splatterAmount = Mathf.Clamp01(_splatterAmount + addAmount);

            _bodyRenderer.GetPropertyBlock(_bodyMpb);
            _bodyMpb.SetColor(SplatterColorId, _splatterColor);
            _bodyMpb.SetFloat(SplatterAmountId, _splatterAmount);
            // 在标准 URP Lit 下也呈现轻微受击染身反馈，避免没装 LilToon 时完全看不到受击变色
            Color tinted = Color.Lerp(Color.white, paintColor, _splatterAmount * 0.35f);
            _bodyMpb.SetColor(BaseColorId, tinted);
            _bodyMpb.SetColor(ColorId, tinted);
            _bodyRenderer.SetPropertyBlock(_bodyMpb);
        }

        /// <summary>回合重置或复活时清空颜料溅身并恢复正常表情。</summary>
        public void ResetVisualState()
        {
            _splatterAmount = 0f;
            if (_bodyRenderer != null)
            {
                if (_bodyMpb == null) _bodyMpb = new MaterialPropertyBlock();
                _bodyRenderer.GetPropertyBlock(_bodyMpb);
                _bodyMpb.SetFloat(SplatterAmountId, 0f);
                _bodyMpb.SetColor(BaseColorId, Color.white);
                _bodyMpb.SetColor(ColorId, Color.white);
                _bodyRenderer.SetPropertyBlock(_bodyMpb);
            }
            SetExpression(AnimeExpressionType.Normal, 0f);
        }

        private void Update()
        {
            if (!_hasRevertTimer) return;
            _revertTimer -= Time.deltaTime;
            if (_revertTimer <= 0f)
            {
                _hasRevertTimer = false;
                _revertTimer = 0f;
                if (_currentExpression != AnimeExpressionType.KO)
                {
                    ApplyExpressionImmediate(AnimeExpressionType.Normal);
                }
            }
        }

        private void ApplyExpressionImmediate(AnimeExpressionType expression)
        {
            _currentExpression = expression;
            if (_faceRenderer == null) return;
            if (_faceMpb == null) _faceMpb = new MaterialPropertyBlock();

            Vector4 st;
            switch (expression)
            {
                case AnimeExpressionType.Fire: st = StFire; break;
                case AnimeExpressionType.Hit:  st = StHit;  break;
                case AnimeExpressionType.KO:   st = StKO;   break;
                default:                       st = StNormal; break;
            }

            _faceRenderer.GetPropertyBlock(_faceMpb);
            _faceMpb.SetVector(BaseMapStId, st);
            _faceMpb.SetVector(MainTexStId, st);
            _faceRenderer.SetPropertyBlock(_faceMpb);
        }
    }
}
