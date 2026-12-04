using System;
using System.Collections.Generic;
using UnityEngine;
using PaintBlast.Combat;
using UnityEngine.UI;
using PaintBlast.Config;
using PaintBlast.Core;
using PaintBlast.UI;
using PaintBlast.Weapon;  // ★ 配件系统

namespace PaintBlast.Canvas
{
    /// <summary>
    /// 32×32 2D 画板交互界面。
    ///
    /// 职责边界：
    /// - 本脚本只负责「玩家作画」这一层 UI 与输入；
    /// - 画作数据落在 <see cref="PaintCanvasData"/>（byte[1024]），本脚本不持有第二份数据；
    /// - 确认作画后通过 <see cref="OnWeaponConfirmed"/> 把过滤后的 1024 字节抛出去，
    ///   联机层（NetworkWeaponSync）订阅本事件后走 [ServerRpc] 上报、Host 校验再广播给全员。
    ///
    /// 坐标约定：像素索引 = y * GridSize + x，x 向右为枪口方向，y 向上。
    /// Unity 纹理像素数组自下而上、RawImage 的 UV 原点在左下，
    /// 因此屏幕向上 = 画布 y 增大，与数据层索引天然对齐，无需翻转。
    ///
    /// 性能：Update 内不 new 任何托管对象（贴图缓冲 Color32[1024] 在 Awake 预分配），
    /// 颜色查表与状态文案缓存也全部在 Awake 建好，帧循环只做整数/向量运算。
    /// </summary>
    public class PaintCanvasUI : MonoBehaviour
    {
        #region 序列化字段

        [Header("画板")]
        [SerializeField] private RawImage _canvasImage;
        [SerializeField] private Text _statusText;

        [Header("基础按钮")]
        [SerializeField] private Button _confirmButton;
        [SerializeField] private Button _clearButton;

        [Header("蓝图快捷栏（5 个，顺序：步枪/重炮/长狙/冲锋/霰弹）")]
        [SerializeField] private Button _bpRifleButton;
        [SerializeField] private Button _bpCannonButton;
        [SerializeField] private Button _bpSniperButton;
        [SerializeField] private Button _bpSMGButton;
        [SerializeField] private Button _bpShotgunButton;

        [Header("工具切换栏（4 个，顺序：圆形/方形/直线/油漆桶）")]
        [SerializeField] private Button _toolCircleButton;
        [SerializeField] private Button _toolSquareButton;
        [SerializeField] private Button _toolLineButton;
        [SerializeField] private Button _toolBucketButton;

        [Header("笔刷粗细切换")]
        [SerializeField] private Button _brushSmallButton;   // 1px
        [SerializeField] private Button _brushMedButton;     // 2px
        [SerializeField] private Button _brushLargeButton;   // 4px
        [SerializeField] private Button _brushXLButton;      // 6px

        [Header("画板容器（显隐切换用，可留空）")]
        [SerializeField] private GameObject _canvasRoot;

        [Header("画枪倒计时（右上角独立区域；数值来自 RoundFlowController.PhaseRemaining；最后 5 秒醒目）")]
        private Text _timerText;

        [Header("字体（WebGL 中文显示；留空则自动读 Resources/Fonts/PreviewChinese）")]
        [SerializeField] private Font _previewFont;

        [Header("当前颜料色块")]
        [SerializeField] private Image _paintSwatch;

        [Header("配色（取自 ArtPalette.json）")]
        [SerializeField] private Color32 _paperColor = new Color32(232, 227, 214, 255);
        [SerializeField] private Color32 _handleMarkerColor = new Color32(140, 140, 147, 255);
        [SerializeField] private Color32 _inkColor = new Color32(26, 26, 26, 255);
        [SerializeField] private Color32 _highlightColor = new Color32(255, 204, 0, 255);

        [Header("握把标记")]
        [SerializeField, Range(0f, 1f)] private float _handleMarkerStrength = 0.45f;

        #endregion

        #region 常量

        private const int GridSize = PaintCanvasData.GridSize;
        private const int PixelCount = PaintCanvasData.PixelCount;
        private static readonly int[] AllowedBrushSizes = { 1, 2, 4, 6 };

        #endregion

        #region 运行时状态

        private readonly PaintCanvasData _data = new PaintCanvasData();
        private readonly Color32[] _buffer = new Color32[PixelCount];
        private readonly Color32[] _paintColors = new Color32[PaintsConfig.MaxPaintId + 1];

        private string[] _statusCache;

        private Texture2D _texture;
        private Camera _uiCamera;
        private PaintsConfig _config;

        private byte _currentPaintId = 1;
        private int _brushSize = 2; // 默认 2px
        private BrushTool _currentTool = BrushTool.Square;

        // Line 工具专用：MouseDown 记录起点，MouseUp 完成画线
        private bool _lineHasStart;
        private int _lineStartX;
        private int _lineStartY;

        private bool _visible = true;
        private UnityEngine.Canvas _ownerCanvas;
        private bool _hasLastPoint;
        private int _lastButton = -1;
        private byte _lastPaintId;
        private int _lastBrushSize;
        private int _lastX;
        private int _lastY;
        private bool _dirty = true;

        // 程序化生成的按钮引用（高亮追踪用）
        private Button[] _toolButtons;
        private Button[] _brushButtons;
        private Button[] _paintSwatchButtons; // 6 色颜料板（程序化生成时填充）

        // Undo/Redo：每次会改变 Pixels 的操作前 PushUndo()。
        // 用 List 替代 Stack：Stack.Pop 只能弹栈顶（最新），超过 MaxUndoDepth 时会误删最新快照。
        // List 才能 RemoveAt(0) 淘汰最旧一步，正确保留最近的 32 步。
        private const int MaxUndoDepth = 32;
        private readonly List<byte[]> _undoStack = new List<byte[]>();
        private readonly List<byte[]> _redoStack = new List<byte[]>();

        private Sprite _solidSprite;
        private Sprite _roundedSprite;
        private Font _font;

        // 程序化生成的按钮容器（画板显隐时一起隐藏，避免残留遮挡战斗界面）
        private GameObject _generatedRoot;

        #endregion

        #region 对外事件与属性

        /// <summary>
        /// 玩家确认作画时触发，参数为过滤后的画作数据（长度 1024）。
        /// 联机层订阅本事件并调用 [ServerRpc] 上报；单机原型可直接拿来造枪。
        /// </summary>
        public event Action<byte[]> OnWeaponConfirmed;

        /// <summary>当前选中的颜料 ID（1~6）。</summary>
        public int CurrentPaintId
        {
            get { return _currentPaintId; }
        }

        /// <summary>当前笔刷边长（1~3 px）。</summary>
        public int BrushSize
        {
            get { return _brushSize; }
        }

        #endregion

        #region Unity 生命周期

        private void Awake()
        {
            _config = PaintsConfig.Instance;

            // 中文字体：WebGL 只能靠工程内嵌字体，否则所有中文都是空白
            _font = UIFontResolver.Resolve(_previewFont);
            ApplyFontToSerializedUi();

            // 颜料颜色查表：避免每次刷纹理都走一遍 GetColor32ById
            for (int id = 0; id <= PaintsConfig.MaxPaintId; id++)
            {
                _paintColors[id] = _config.GetColor32ById((byte)id);
            }

            BuildStatusCache();

            // 32×32 点采样贴图：Point 过滤保证像素边缘锐利，Clamp 防止边缘渗色
            _texture = new Texture2D(GridSize, GridSize, TextureFormat.RGBA32, false);
            _texture.filterMode = FilterMode.Point;
            _texture.wrapMode = TextureWrapMode.Clamp;
            _texture.hideFlags = HideFlags.DontSave;

            if (_canvasImage != null)
            {
                _canvasImage.texture = _texture;
            }
            else
            {
                Debug.LogWarning("[PaintCanvasUI] 未绑定 RawImage，画板不可见。", this);
            }

            // Overlay 模式不需要相机，ScreenSpaceCamera / WorldSpace 才需要
            UnityEngine.Canvas canvas = GetComponentInParent<UnityEngine.Canvas>();
            if (canvas != null)
            {
                if (canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                {
                    _uiCamera = canvas.worldCamera;
                }

                // 统一缩放口径：参考分辨率 1280×720，Match = 0.5。
                // 旧场景里 CanvasScaler 写的是 1920×1080，这里运行时纠正，
                // 保证 960×600 / 1280×800 下画板既不被裁切也不会互相重叠。
                CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
                if (scaler == null)
                {
                    scaler = canvas.gameObject.AddComponent<CanvasScaler>();
                }

                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280f, 720f);
                scaler.matchWidthOrHeight = 0.5f;
            }

            RefreshStatus();
            RefreshSwatch();

            // 若按钮字段未绑定，程序化生成涂鸦风按钮并自动绑定
            if (_bpRifleButton == null || _toolCircleButton == null || _brushSmallButton == null)
            {
                BuildGeneratedButtons();
            }
            RefreshButtonHighlights();

            RefreshTexture();
            // 开局在大厅阶段默认隐藏画板，彻底消除大厅与画板重叠
            SetCanvasVisible(false);
        }

        private void OnEnable()
        {
            // 先 RemoveAllListeners 再 AddListener，保证幂等（OnEnable 可能被多次触发）
            if (_confirmButton != null) { _confirmButton.onClick.RemoveAllListeners(); _confirmButton.onClick.AddListener(OnConfirmClicked); }
            if (_clearButton != null) { _clearButton.onClick.RemoveAllListeners(); _clearButton.onClick.AddListener(ClearCanvas); }

            if (_bpRifleButton   != null) { _bpRifleButton.onClick.RemoveAllListeners();   _bpRifleButton.onClick.AddListener(() => LoadBlueprint(0)); }
            if (_bpCannonButton  != null) { _bpCannonButton.onClick.RemoveAllListeners();  _bpCannonButton.onClick.AddListener(() => LoadBlueprint(1)); }
            if (_bpSniperButton  != null) { _bpSniperButton.onClick.RemoveAllListeners();  _bpSniperButton.onClick.AddListener(() => LoadBlueprint(2)); }
            if (_bpSMGButton     != null) { _bpSMGButton.onClick.RemoveAllListeners();     _bpSMGButton.onClick.AddListener(() => LoadBlueprint(3)); }
            if (_bpShotgunButton != null) { _bpShotgunButton.onClick.RemoveAllListeners(); _bpShotgunButton.onClick.AddListener(() => LoadBlueprint(4)); }

            if (_toolCircleButton != null) { _toolCircleButton.onClick.RemoveAllListeners(); _toolCircleButton.onClick.AddListener(() => SetTool(BrushTool.Circle)); }
            if (_toolSquareButton != null) { _toolSquareButton.onClick.RemoveAllListeners(); _toolSquareButton.onClick.AddListener(() => SetTool(BrushTool.Square)); }
            if (_toolLineButton   != null) { _toolLineButton.onClick.RemoveAllListeners();   _toolLineButton.onClick.AddListener(() => SetTool(BrushTool.Line)); }
            if (_toolBucketButton != null) { _toolBucketButton.onClick.RemoveAllListeners(); _toolBucketButton.onClick.AddListener(() => SetTool(BrushTool.BucketFill)); }

            if (_brushSmallButton != null) { _brushSmallButton.onClick.RemoveAllListeners(); _brushSmallButton.onClick.AddListener(() => SetBrushSize(1)); }
            if (_brushMedButton   != null) { _brushMedButton.onClick.RemoveAllListeners();   _brushMedButton.onClick.AddListener(() => SetBrushSize(2)); }
            if (_brushLargeButton != null) { _brushLargeButton.onClick.RemoveAllListeners(); _brushLargeButton.onClick.AddListener(() => SetBrushSize(4)); }
            if (_brushXLButton    != null) { _brushXLButton.onClick.RemoveAllListeners();    _brushXLButton.onClick.AddListener(() => SetBrushSize(6)); }
        }

        private void OnDisable()
        {
            if (_confirmButton != null) _confirmButton.onClick.RemoveListener(OnConfirmClicked);
            if (_clearButton != null) _clearButton.onClick.RemoveListener(ClearCanvas);

            if (_bpRifleButton   != null) _bpRifleButton.onClick.RemoveAllListeners();
            if (_bpCannonButton  != null) _bpCannonButton.onClick.RemoveAllListeners();
            if (_bpSniperButton  != null) _bpSniperButton.onClick.RemoveAllListeners();
            if (_bpSMGButton     != null) _bpSMGButton.onClick.RemoveAllListeners();
            if (_bpShotgunButton != null) _bpShotgunButton.onClick.RemoveAllListeners();

            if (_toolCircleButton != null) _toolCircleButton.onClick.RemoveAllListeners();
            if (_toolSquareButton != null) _toolSquareButton.onClick.RemoveAllListeners();
            if (_toolLineButton   != null) _toolLineButton.onClick.RemoveAllListeners();
            if (_toolBucketButton != null) _toolBucketButton.onClick.RemoveAllListeners();

            if (_brushSmallButton != null) _brushSmallButton.onClick.RemoveAllListeners();
            if (_brushMedButton   != null) _brushMedButton.onClick.RemoveAllListeners();
            if (_brushLargeButton != null) _brushLargeButton.onClick.RemoveAllListeners();
            if (_brushXLButton    != null) _brushXLButton.onClick.RemoveAllListeners();

            _hasLastPoint = false;
            _lineHasStart = false;
        }

        private void OnDestroy()
        {
            // 释放程序化生成的贴图和 Sprite（Unity 不会自动 Destroy HideFlags.DontSave 的对象）
            if (_texture != null) { Destroy(_texture); _texture = null; }
            if (_solidSprite != null)
            {
                if (_solidSprite.texture != null) Destroy(_solidSprite.texture);
                Destroy(_solidSprite); _solidSprite = null;
            }
            if (_roundedSprite != null)
            {
                if (_roundedSprite.texture != null) Destroy(_roundedSprite.texture);
                Destroy(_roundedSprite); _roundedSprite = null;
            }
        }

        private void Update()
        {
            // —— 封面 / 暂停开启时完全屏蔽画板输入 ——
            // 防止封面按 Enter 同帧跳过画板，以及点击穿透画板
            if (GameFrontendHUD.IsCoverOpen || GameFrontendHUD.IsPauseOpen)
            {
                _hasLastPoint = false;
                return;
            }

            if (!_visible)
            {
                return;
            }

            // ★ 画枪倒计时：被动读 RoundFlowController.PhaseRemaining（统一时间源头）
            if (_timerText != null)
            {
                var rfc = FindObjectOfType<RoundFlowController>();
                if (rfc != null && rfc.CurrentPhase == PaintBlast.Combat.RoundFlowController.Phase.Drawing)
                {
                    _timerText.gameObject.SetActive(true);
                    float remain = rfc.PhaseRemaining;
                    _timerText.text = FormatDrawTimer(remain);
                    // ★ 最后 5 秒醒目红色 + 字号变大 + 脉动闪
                    if (remain <= 5f)
                    {
                        _timerText.color = Color.Lerp(Color.red, new Color(1f, 0.3f, 0.3f), Mathf.PingPong(Time.time * 4f, 1f));
                        _timerText.fontSize = 34;
                    }
                    else
                    {
                        _timerText.color = new Color(0.08f, 0.08f, 0.08f, 0.95f);
                        _timerText.fontSize = 24;
                    }
                }
                else
                {
                    _timerText.gameObject.SetActive(false);
                }
            }

            HandleHotkeys();

            if (!Application.isFocused)
            {
                _hasLastPoint = false;
                return;
            }

            HandleMouse();

            if (_dirty)
            {
                RefreshTexture();
            }
        }

        #endregion

        #region 输入处理

        private void HandleHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1))
            {
                SelectPaint(1);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                SelectPaint(2);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha3))
            {
                SelectPaint(3);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha4))
            {
                SelectPaint(4);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha5))
            {
                SelectPaint(5);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha6))
            {
                SelectPaint(6);
            }

            if (Input.GetKeyDown(KeyCode.LeftBracket))
            {
                CycleBrushSize(-1);
            }
            else if (Input.GetKeyDown(KeyCode.RightBracket))
            {
                CycleBrushSize(1);
            }

            if (Input.GetKeyDown(KeyCode.C))
            {
                ClearCanvas();
            }

            // Undo / Redo（Ctrl+Shift+Z 必须放在 Ctrl+Z 之前，否则会被拦截成死代码）
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && (Input.GetKeyDown(KeyCode.Y) || (Input.GetKeyDown(KeyCode.Z) && Input.GetKey(KeyCode.LeftShift))))
            {
                Redo();
            }
            else if (ctrl && Input.GetKeyDown(KeyCode.Z))
            {
                Undo();
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                ConfirmWeapon();
            }
        }

        private void HandleMouse()
        {
            bool painting = Input.GetMouseButton(0);
            bool erasing = Input.GetMouseButton(1);
            bool down = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
            bool up = Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1);

            int px;
            int py;
            bool hasPos = TryGetCanvasPixel(Input.mousePosition, out px, out py);

            // —— 直线工具：up 帧即使 painting/erasing 已 false 也要提交直线 ——
            if (up && _currentTool == BrushTool.Line && _lineHasStart && hasPos)
            {
                byte linePaintId = Input.GetMouseButtonUp(0) ? _currentPaintId : (byte)0;
                PushUndo();  // 必须在 DrawLine 前保存改前快照
                _data.DrawLine(_lineStartX, _lineStartY, px, py, linePaintId, _brushSize);
                _dirty = true;
                _lineHasStart = false;
                _hasLastPoint = false;
                return;
            }

            if (!painting && !erasing)
            {
                _hasLastPoint = false;
                _lastButton = -1;
                return;
            }

            if (!hasPos)
            {
                _hasLastPoint = false;
                return;
            }

            if (down && painting) PaintBlast.Audio.SimpleAudioBootstrap.PlayPaintClick();

            int button = painting ? 0 : 1;
            byte paintId = painting ? _currentPaintId : (byte)0;

            switch (_currentTool)
            {
                case BrushTool.BucketFill:
                    if (down)
                    {
                        PushUndo();
                        _data.BucketFill(px, py, paintId);
                        _dirty = true;
                    }
                    return;

                case BrushTool.Line:
                    if (down)
                    {
                        _lineHasStart = true;
                        _lineStartX = px;
                        _lineStartY = py;
                    }
                    if (up && _lineHasStart)
                    {
                        PushUndo();
                        _data.DrawLine(_lineStartX, _lineStartY, px, py, paintId, _brushSize);
                        _dirty = true;
                        _lineHasStart = false;
                    }
                    return;

                case BrushTool.Circle:
                case BrushTool.Square:
                default:
                    // 连续拖拽：Bresenham 连线填补
                    bool newStroke = !_hasLastPoint
                                     || button != _lastButton
                                     || paintId != _lastPaintId
                                     || _brushSize != _lastBrushSize
                                     || down;

                    if (newStroke)
                    {
                        PushUndo(); // 一整笔作为一个撤销粒度
                        ApplyBrush(px, py, paintId);
                        _lastX = px;
                        _lastY = py;
                        _lastButton = button;
                        _lastPaintId = paintId;
                        _lastBrushSize = _brushSize;
                        _hasLastPoint = true;
                        _dirty = true;
                        return;
                    }

                    if (px != _lastX || py != _lastY)
                    {
                        // 圆笔拖拽：用 Bresenham 对每个中间点调 ApplyBrush，
                        // 避免 DrawLine 内部走 PaintBrush（方形）导致退化为方笔。
                        if (_currentTool == BrushTool.Circle)
                        {
                            BresenhamEach(_lastX, _lastY, px, py, (x, y) => ApplyBrush(x, y, paintId));
                        }
                        else
                        {
                            _data.DrawLine(_lastX, _lastY, px, py, paintId, _brushSize);
                        }
                        _lastX = px;
                        _lastY = py;
                        _dirty = true;
                    }
                    return;
            }
        }

        /// <summary>
        /// 标准整数 Bresenham 直线：对 (x0,y0) → (x1,y1) 每一步调用 callback(x,y)。
        /// 用于圆笔拖拽时逐点 PaintCircle，避免 DrawLine 内部走 PaintBrush 退化为方笔。
        /// </summary>
        private static void BresenhamEach(int x0, int y0, int x1, int y1, System.Action<int, int> cb)
        {
            int dx = Mathf.Abs(x1 - x0);
            int dy = Mathf.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int err = dx - dy;
            while (true)
            {
                cb(x0, y0);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 > -dy) { err -= dy; x0 += sx; }
                if (e2 <  dx) { err += dx; y0 += sy; }
            }
        }

        private void ApplyBrush(int x, int y, byte paintId)
        {
            if (_currentTool == BrushTool.Circle)
                _data.PaintCircle(x, y, paintId, _brushSize);
            else
                _data.PaintBrush(x, y, paintId, _brushSize);
        }

        /// <summary>屏幕坐标 → 画布像素坐标（0~31）。</summary>
        private bool TryGetCanvasPixel(Vector2 screenPos, out int pixelX, out int pixelY)
        {
            pixelX = 0;
            pixelY = 0;

            if (_canvasImage == null)
            {
                return false;
            }

            RectTransform rectTransform = _canvasImage.rectTransform;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPos, _uiCamera, out local))
            {
                return false;
            }

            Rect rect = rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return false;
            }

            float u = (local.x - rect.xMin) / rect.width;
            float v = (local.y - rect.yMin) / rect.height;
            if (u < 0f || u >= 1f || v < 0f || v >= 1f)
            {
                return false;
            }

            pixelX = Mathf.Clamp((int)(u * GridSize), 0, GridSize - 1);
            pixelY = Mathf.Clamp((int)(v * GridSize), 0, GridSize - 1);
            return true;
        }

        #endregion

        #region 公开操作

        /// <summary>切换当前颜料（1~6）。</summary>
        public void SelectPaint(int id)
        {
            if (id < 1 || id > PaintsConfig.MaxPaintId)
            {
                return;
            }

            _currentPaintId = (byte)id;
            RefreshStatus();
            RefreshSwatch();
            RefreshButtonHighlights();
            // 同步 HUD 右下颜料 dot 的选中高亮（GameFrontendHUD.SetSelectedPaintId）
            GameFrontendHUD.SetSelectedPaintId(id);
        }

        /// <summary>切换当前绘制工具。</summary>
        public void SetTool(BrushTool tool)
        {
            _currentTool = tool;
            _hasLastPoint = false;
            _lineHasStart = false;
            RefreshButtonHighlights();
        }

        /// <summary>设置笔刷粗细（1/2/4/6，非法值自动选最近的合法项）。</summary>
        public void SetBrushSize(int size)
        {
            int best = AllowedBrushSizes[0];
            int bestDist = Mathf.Abs(size - best);
            for (int i = 1; i < AllowedBrushSizes.Length; i++)
            {
                int d = Mathf.Abs(size - AllowedBrushSizes[i]);
                if (d < bestDist) { bestDist = d; best = AllowedBrushSizes[i]; }
            }
            _brushSize = best;
            RefreshStatus();
            RefreshButtonHighlights();
        }

        /// <summary>在 AllowedBrushSizes 内循环切换（dir = -1 缩小 / +1 放大）。</summary>
        private void CycleBrushSize(int dir)
        {
            int idx = -1;
            for (int i = 0; i < AllowedBrushSizes.Length; i++)
                if (AllowedBrushSizes[i] == _brushSize) { idx = i; break; }
            if (idx < 0) { idx = 0; }
            idx = (idx + dir + AllowedBrushSizes.Length) % AllowedBrushSizes.Length;
            _brushSize = AllowedBrushSizes[idx];
            RefreshStatus();
            RefreshButtonHighlights(); // 快捷键切笔刷后也要同步 UI 高亮，之前漏了
        }

        /// <summary>载入蓝图快捷方法（供外部或按钮调用）。</summary>
        public void LoadBlueprint(int blueprintId)
        {
            PushUndo();
            _data.LoadBlueprint(blueprintId);
            _hasLastPoint = false;
            _lineHasStart = false;
            _dirty = true;
        }

        /// <summary>当前画布上非 0 颜料的像素数（只读）。RoundFlowController 兜底判断用。</summary>
        public int CurrentPixelCount { get { return _data.CountPixels(); } }

        /// <summary>蓝图一键兜底：随机选 5 套蓝图之一装入画布 + 确认装配武器。</summary>
        public void AutoEquipBlueprint()
        {
            int id = UnityEngine.Random.Range(0, 5);
            LoadBlueprint(id);
            // _dirty = true 已在 LoadBlueprint 里设好，Update 会自动 RefreshTexture
            ConfirmWeapon();
        }

        /// <summary>Show() = SetCanvasVisible(true) 的便捷调用；确保右上角倒计时 UI 已构建。</summary>
        public void Show()
        {
            SetCanvasVisible(true);
            EnsureTimerTextBuilt();
            if (_timerText != null) _timerText.gameObject.SetActive(true);
        }

        /// <summary>Hide() = SetCanvasVisible(false) 的便捷调用。</summary>
        public void Hide()
        {
            SetCanvasVisible(false);
            if (_timerText != null) _timerText.gameObject.SetActive(false);
        }

        /// <summary>确保倒计时 UI 已构建（右上角独立区域；最后 5 秒醒目红色）。</summary>
        private void EnsureTimerTextBuilt()
        {
            if (_timerText != null) return;
            // ★ Canvas 是命名空间（PaintBlast.Canvas）→ 必须用全名 UnityEngine.Canvas
            var canvas = GetComponentInParent<UnityEngine.Canvas>();
            if (canvas == null) return;

            var go = new GameObject("DrawPhaseTimer", typeof(RectTransform));
            go.transform.SetParent(canvas.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(1f, 1f);     // ★ 右上角
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-32f, -24f);
            rt.sizeDelta = new Vector2(200f, 40f);

            _timerText = go.AddComponent<Text>();
            _timerText.font = _previewFont != null ? _previewFont : Resources.Load<Font>("Fonts/PreviewChinese");
            if (_timerText.font == null) _timerText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _timerText.fontSize = 24;
            _timerText.fontStyle = FontStyle.Bold;
            _timerText.alignment = TextAnchor.MiddleCenter;
            _timerText.color = new Color(0.08f, 0.08f, 0.08f, 0.95f);
            _timerText.raycastTarget = false;
            _timerText.text = FormatDrawTimer(15f);  // ★ 默认 15s（DrawingPhase 时长），Show 时会被 RoundFlowController.PhaseRemaining 实时刷新
        }

        private static string FormatDrawTimer(float seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
            int m = total / 60; int s = total % 60;
            return $"画枪剩余 {m:0}:{s:00}";
        }

        /// <summary>显示 / 隐藏画板。</summary>
        public void SetCanvasVisible(bool visible)
        {
            // 大厅封面处于展示态时禁止任何启动脚本把画板叠在大厅舞台上
            if (visible && PaintBlast.UI.LobbyStageController.IsLobbyVisible)
            {
                visible = false;
            }

            _visible = visible;

            if (_ownerCanvas == null)
            {
                _ownerCanvas = GetComponentInParent<UnityEngine.Canvas>();
            }
            if (_ownerCanvas != null)
            {
                _ownerCanvas.enabled = visible;
            }

            if (_canvasRoot != null)
            {
                _canvasRoot.SetActive(visible);
            }

            // 程序化生成的工具 / 粗细 / 蓝图按钮一起隐藏，避免残留在战斗界面上挡住准星
            if (_generatedRoot != null)
            {
                _generatedRoot.SetActive(visible);
            }
        }

        /// <summary>清空画布。</summary>
        public void ClearCanvas()
        {
            PushUndo();
            _data.Clear();
            _hasLastPoint = false;
            _dirty = true;
        }

        /// <summary>撤销上一步绘画操作。</summary>
        public void Undo()
        {
            if (_undoStack.Count == 0) return;
            byte[] prev = _undoStack[_undoStack.Count - 1];
            _undoStack.RemoveAt(_undoStack.Count - 1);
            byte[] curr = new byte[PixelCount];
            System.Array.Copy(_data.Pixels, curr, PixelCount);
            _redoStack.Add(curr);
            System.Array.Copy(prev, _data.Pixels, PixelCount);
            _dirty = true;
            _hasLastPoint = false;
        }

        /// <summary>重做刚撤销的绘画操作。</summary>
        public void Redo()
        {
            if (_redoStack.Count == 0) return;
            byte[] next = _redoStack[_redoStack.Count - 1];
            _redoStack.RemoveAt(_redoStack.Count - 1);
            byte[] curr = new byte[PixelCount];
            System.Array.Copy(_data.Pixels, curr, PixelCount);
            _undoStack.Add(curr);
            System.Array.Copy(next, _data.Pixels, PixelCount);
            _dirty = true;
            _hasLastPoint = false;
        }

        private void PushUndo()
        {
            byte[] snapshot = new byte[PixelCount];
            System.Array.Copy(_data.Pixels, snapshot, PixelCount);
            _undoStack.Add(snapshot);
            if (_undoStack.Count > MaxUndoDepth) _undoStack.RemoveAt(0); // 淘汰最旧一步
            // 任何新操作都清空重做栈——符合业界标准语义
            _redoStack.Clear();
        }

        /// <summary>
        /// 确认作画：连通域过滤 + 空画布兜底，然后把 1024 字节通过事件抛出去。
        /// </summary>
        public void ConfirmWeapon()
        {
            if (_config == null || _config.globalFormulas == null)
            {
                Debug.LogError("[PaintCanvasUI] 颜料配置缺失，无法确认画作。", this);
                return;
            }

            byte[] filtered = _data.FilterConnectedAndFallback(_config.globalFormulas.minValidPixels);
            if (filtered == null || filtered.Length != PixelCount)
            {
                Debug.LogError("[PaintCanvasUI] 过滤结果长度异常，已放弃本次提交。", this);
                return;
            }

            // 过滤是就地修改 _data.Pixels，这里复制一份，避免外部持有后被后续编辑改写
            byte[] payload = new byte[PixelCount];
            System.Array.Copy(filtered, payload, PixelCount);

            _dirty = true;
            _hasLastPoint = false;

            Action<byte[]> handler = OnWeaponConfirmed;
            if (handler != null)
            {
                PaintBlast.Audio.SimpleAudioBootstrap.PlayConfirm();
                handler(payload);
            }
            else
            {
                Debug.LogWarning("[PaintCanvasUI] OnWeaponConfirmed 无订阅者，画作未提交。", this);
            }
        }

        #endregion

        #region 内部工具

        private void OnConfirmClicked()
        {
            ConfirmWeapon();
        }

        /// <summary>重建 32×32 显示缓冲并上传贴图。</summary>
        private void RefreshTexture()
        {
            if (_texture == null)
            {
                return;
            }

            byte[] pixels = _data.Pixels;
            for (int i = 0; i < PixelCount; i++)
            {
                byte id = pixels[i];
                _buffer[i] = id != 0 ? _paintColors[id] : _paperColor;
            }

            DrawHandleMarker();

            _texture.SetPixels32(_buffer);
            _texture.Apply(false);
            _dirty = false;
        }

        /// <summary>
        /// 在握把点 (8,8) 叠加一个淡淡的十字高亮，只影响显示，不写入 Pixels。
        /// 中心格恒定显示（即使玩家已涂色，保证"手握在哪"始终可见），
        /// 四邻格仅在未被涂色时显示，避免覆盖玩家的笔迹。
        /// </summary>
        private void DrawHandleMarker()
        {
            int hx = PaintCanvasData.HandleOrigin.x;
            int hy = PaintCanvasData.HandleOrigin.y;

            TintCell(hx, hy, _handleMarkerStrength);
            MarkEmptyCell(hx - 1, hy, _handleMarkerStrength * 0.55f);
            MarkEmptyCell(hx + 1, hy, _handleMarkerStrength * 0.55f);
            MarkEmptyCell(hx, hy - 1, _handleMarkerStrength * 0.55f);
            MarkEmptyCell(hx, hy + 1, _handleMarkerStrength * 0.55f);
        }

        /// <summary>把指定格与标记色做混合（不管该格原来有没有颜料）。</summary>
        private void TintCell(int x, int y, float strength)
        {
            if (x < 0 || x >= GridSize || y < 0 || y >= GridSize)
            {
                return;
            }

            int index = y * GridSize + x;
            _buffer[index] = Color32.Lerp(_buffer[index], _handleMarkerColor, strength);
        }

        private void MarkEmptyCell(int x, int y, float strength)
        {
            if (x < 0 || x >= GridSize || y < 0 || y >= GridSize)
            {
                return;
            }

            int index = y * GridSize + x;
            if (_data.Pixels[index] != 0)
            {
                return;
            }

            _buffer[index] = Color32.Lerp(_paperColor, _handleMarkerColor, strength);
        }

        /// <summary>
        /// 预生成状态文案（笔刷尺寸），避免按键时产生字符串垃圾。
        /// 状态栏不显示中文文案：按项目「单一真值」铁律，玩家可见文案只存在于
        /// Localization.json，Localization 模块落地后由外部调用 SetStatusText 注入。
        /// </summary>
        private void BuildStatusCache()
        {
            _statusCache = new string[AllowedBrushSizes.Length];
            for (int i = 0; i < AllowedBrushSizes.Length; i++)
            {
                _statusCache[i] = AllowedBrushSizes[i] + "px";
            }
        }

        private void RefreshStatus()
        {
            if (_statusText == null || _statusCache == null)
            {
                return;
            }

            // _statusCache 按 AllowedBrushSizes 索引，找 _brushSize 对应项
            for (int i = 0; i < AllowedBrushSizes.Length; i++)
            {
                if (AllowedBrushSizes[i] == _brushSize)
                {
                    _statusText.text = _statusCache[i];
                    return;
                }
            }
            _statusText.text = _brushSize + "px";
        }

        /// <summary>
        /// 外部注入状态栏文案（由 Localization 模块按 Localization.json 取值后调用）。
        /// </summary>
        public void SetStatusText(string text)
        {
            if (_statusText != null)
            {
                _statusText.text = text;
            }
        }

        /// <summary>把当前颜料颜色刷到色块上（用颜色而非文字表达"当前用哪种颜料"）。</summary>
        private void RefreshSwatch()
        {
            if (_paintSwatch == null)
            {
                return;
            }

            Color32 color = _paintColors[_currentPaintId];
            _paintSwatch.color = new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f);
        }

        #endregion

        #region 程序化按钮生成

        private void BuildGeneratedButtons()
        {
            _solidSprite = CreateSolidSprite();
            _roundedSprite = CreateRoundedSprite(64, 16, 14f);
            if (_font == null) _font = UIFontResolver.Resolve(_previewFont);

            // 保证有 EventSystem（否则按钮点不动）
            if (UnityEngine.EventSystems.EventSystem.current == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.AddComponent<UnityEngine.EventSystems.EventSystem>();
                esGo.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }

            // 找 Canvas
            UnityEngine.Canvas canvas = GetComponentInParent<UnityEngine.Canvas>();
            if (canvas == null)
            {
                var canvasGo = new GameObject("GeneratedCanvas", typeof(RectTransform));
                canvas = canvasGo.AddComponent<UnityEngine.Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 50;
                CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280f, 720f);
                scaler.matchWidthOrHeight = 0.5f;
                canvasGo.AddComponent<GraphicRaycaster>();
                canvas.transform.SetParent(transform, false);
            }

            // 生成的按钮统一挂在一个全屏容器下（画板隐藏时整体隐藏）
            var rootGo = new GameObject("PaintCanvasGeneratedRoot", typeof(RectTransform));
            RectTransform rootRect = (RectTransform)rootGo.transform;
            rootRect.SetParent(canvas.transform, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            _generatedRoot = rootGo;

            const float buttonWidth = 84f;
            const float buttonHeight = 42f;
            const float edgeMargin = 16f;
            const float rowGap = 50f;
            const float topY = 150f;

            // —— 左列（屏幕左侧）：4 个工具 + 5 个蓝图，竖排避开画板本体 ——
            string[] toolLabels = { "圆笔", "方笔", "直线", "油漆桶" };
            BrushTool[] toolEnums = { BrushTool.Circle, BrushTool.Square, BrushTool.Line, BrushTool.BucketFill };

            _toolButtons = new Button[4];
            for (int i = 0; i < 4; i++)
            {
                RectTransform rect = CreateButtonRect("Tool_" + toolLabels[i], rootRect);
                SetRect(rect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                        new Vector2(edgeMargin, topY - i * rowGap), new Vector2(buttonWidth, buttonHeight));
                Button btn = BuildPaintButton(rect, toolLabels[i], buttonWidth, buttonHeight);
                BrushTool t = toolEnums[i];
                btn.onClick.AddListener(() => SetTool(t));
                _toolButtons[i] = btn;
            }

            string[] bpLabels = { "步枪", "重炮", "长狙", "冲锋", "霰弹" };
            int[] bpBlueprintIds = { 0, 1, 2, 3, 4 };
            Button[] bpButtons = new Button[5];
            float bpStartY = topY - 4f * rowGap - rowGap;
            for (int i = 0; i < 5; i++)
            {
                RectTransform rect = CreateButtonRect("BP_" + bpLabels[i], rootRect);
                SetRect(rect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                        new Vector2(edgeMargin, bpStartY - i * rowGap), new Vector2(buttonWidth, buttonHeight));
                Button btn = BuildPaintButton(rect, bpLabels[i], buttonWidth, buttonHeight);
                int id = bpBlueprintIds[i];
                btn.onClick.AddListener(() => LoadBlueprint(id));
                bpButtons[i] = btn;
            }

            _bpRifleButton   = bpButtons[0];
            _bpCannonButton  = bpButtons[1];
            _bpSniperButton  = bpButtons[2];
            _bpSMGButton     = bpButtons[3];
            _bpShotgunButton = bpButtons[4];

            // —— 右列（屏幕右侧）：6 色颜料块 ——
            string[] effectTags = { "红·爆破", "蓝·滑冰", "黄·弹跳", "绿·毒液", "黑·重击", "白·橡皮" };
            _paintSwatchButtons = new Button[PaintsConfig.MaxPaintId];
            const float swatchStartY = -80f;    // 从屏幕中心偏下开始（与顶部笔刷错开 340px+）
            const float swatchStep   = 48f;     // 6 个色块，步进 48px
            const float swatchHeight = 40f;     // 色块高度 40px
            for (int i = 0; i < PaintsConfig.MaxPaintId; i++)
            {
                int paintId = i + 1;
                RectTransform rect = CreateButtonRect("Swatch_" + paintId, rootRect);
                SetRect(rect, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                        new Vector2(-edgeMargin, swatchStartY - i * swatchStep), new Vector2(buttonWidth, swatchHeight));

                Image image = rect.gameObject.AddComponent<Image>();
                image.color = _paintColors[paintId];
                image.raycastTarget = true;

                Button btn = rect.gameObject.AddComponent<Button>();
                btn.targetGraphic = image;
                btn.onClick.AddListener(() => SelectPaint(paintId));
                _paintSwatchButtons[i] = btn;

                // 中文特效标签（小号，色块下方）
                Text tag = CreateText(rect, effectTags[i], 13, _inkColor, TextAnchor.MiddleCenter);
                SetTextRect(tag, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                            new Vector2(0f, 2f), new Vector2(0f, 16f));

                // ★ 黑·重击 文字强制改纯白（避免深色底+深字看不清）
                if (effectTags[i].StartsWith("黑·") || paintId == 5)
                {
                    tag.color = Color.white;
                }
            }

            // —— 右上角横排：4 个笔刷粗细（彻底远离居中"画你的枪"标题） ——
            int[] brushSizes = { 1, 2, 4, 6 };
            string[] brushLabels = { "1px", "2px", "4px", "6px" };
            float brushRowGap = 6f;

            _brushButtons = new Button[4];
            for (int i = 0; i < 4; i++)
            {
                RectTransform rect = CreateButtonRect("Brush_" + brushLabels[i], rootRect);
                int rev = 3 - i;
                // ★ brush 按钮往下推 edgeMargin+buttonHeight+8（=66px），远离下方颜料色块
                float brushTop = edgeMargin + buttonHeight + 8f;
                SetRect(rect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                        new Vector2(-edgeMargin - rev * (buttonWidth + brushRowGap), -brushTop),
                        new Vector2(buttonWidth, buttonHeight));
                Button btn = BuildPaintButton(rect, brushLabels[i], buttonWidth, buttonHeight);
                int sz = brushSizes[i];
                btn.onClick.AddListener(() => SetBrushSize(sz));
                _brushButtons[i] = btn;
            }

            _toolCircleButton = _toolButtons[0];
            _toolSquareButton = _toolButtons[1];
            _toolLineButton   = _toolButtons[2];
            _toolBucketButton = _toolButtons[3];
            _brushSmallButton = _brushButtons[0];
            _brushMedButton   = _brushButtons[1];
            _brushLargeButton = _brushButtons[2];
            _brushXLButton    = _brushButtons[3];

            // —— 撤销按钮（移到左上角，彻底远离底部"清空画布"和"就这把！"） ——
            RectTransform undoRect = CreateButtonRect("UndoBtn", rootRect);
            SetRect(undoRect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(edgeMargin, -edgeMargin), new Vector2(110f, buttonHeight));
            Button undoBtn = BuildPaintButton(undoRect, "撤销", 110f, buttonHeight);
            undoBtn.onClick.AddListener(Undo);

            // ★★★ 配件系统：枪口 + 握把 两组横向胶囊按钮 + Tooltip 提示行 ★★★
            BuildAttachmentButtons(rootRect, buttonWidth, buttonHeight, edgeMargin);
        }

        // ── 配件系统 UI（画坊右侧属性区下方，不遮挡 32×32 画布） ──

        private Button[] _muzzleButtons;
        private Button[] _underButtons;
        private Text _attachmentsTooltip;

        private void BuildAttachmentButtons(RectTransform rootRect, float buttonWidth, float buttonHeight, float edgeMargin)
        {
            float rowGap = 6f;
            float rowY = 260f;  // 屏幕右侧，颜料色块（swatchStartY=-80）上方独立区域
            // 枪口配件（4 选 1）
            MuzzleAttachment[] muzzles = { MuzzleAttachment.None, MuzzleAttachment.DuckbillShotgun, MuzzleAttachment.RicochetCap, MuzzleAttachment.SpongeSuppressor };
            string[] muzzleLabels = { "标准", "鸭嘴霰弹", "弹跳塞", "精准管" };
            _muzzleButtons = new Button[muzzles.Length];
            float muzzleStartX = -edgeMargin - buttonWidth * 2 - rowGap;
            for (int i = 0; i < muzzles.Length; i++)
            {
                RectTransform rect = CreateButtonRect("Muzzle_" + muzzleLabels[i], rootRect);
                float x = muzzleStartX + i * (buttonWidth + rowGap);
                SetRect(rect, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                        new Vector2(x, rowY), new Vector2(buttonWidth, buttonHeight));
                Button btn = BuildPaintButton(rect, muzzleLabels[i], buttonWidth, buttonHeight);
                int idx = i;
                btn.onClick.AddListener(() => SelectMuzzle(muzzles[idx]));
                _muzzleButtons[i] = btn;
            }
            // 标题行 "【枪口】"
            Text muzzleTitle = CreateText(rootRect, "【枪口】", 16, _inkColor, TextAnchor.MiddleRight);
            SetTextRect(muzzleTitle, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                        new Vector2(muzzleStartX - 72f, rowY), new Vector2(70f, buttonHeight));

            // 底部配件（4 选 1）
            UnderbarrelAttachment[] unders = { UnderbarrelAttachment.None, UnderbarrelAttachment.ReinforcedSplint, UnderbarrelAttachment.SpringGrip, UnderbarrelAttachment.MiniThruster };
            string[] underLabels = { "无配件", "加固夹板", "减震握把", "火箭跳" };
            _underButtons = new Button[unders.Length];
            float underY = rowY - buttonHeight - rowGap - 4f;  // 枪口行下方
            for (int i = 0; i < unders.Length; i++)
            {
                RectTransform rect = CreateButtonRect("Under_" + underLabels[i], rootRect);
                float x = muzzleStartX + i * (buttonWidth + rowGap);
                SetRect(rect, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                        new Vector2(x, underY), new Vector2(buttonWidth, buttonHeight));
                Button btn = BuildPaintButton(rect, underLabels[i], buttonWidth, buttonHeight);
                int idx = i;
                btn.onClick.AddListener(() => SelectUnder(unders[idx]));
                _underButtons[i] = btn;
            }
            Text underTitle = CreateText(rootRect, "【握把】", 16, _inkColor, TextAnchor.MiddleRight);
            SetTextRect(underTitle, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                        new Vector2(muzzleStartX - 72f, underY), new Vector2(70f, buttonHeight));

            // Tooltip 行（配件下方，灰色小字）
            _attachmentsTooltip = CreateText(rootRect, "", 14, new Color32(80, 80, 80, 255), TextAnchor.MiddleRight);
            SetTextRect(_attachmentsTooltip, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                        new Vector2(-edgeMargin, underY - buttonHeight - 4f), new Vector2(300f, 22f));

            RefreshAttachmentHighlights();
            RefreshAttachmentTooltip();
        }

        private void SelectMuzzle(MuzzleAttachment m)
        {
            WeaponAttachments.SetMuzzle(m);
            WeaponAttachments.Save();
            RefreshAttachmentHighlights();
            RefreshAttachmentTooltip();
            // 立即刷新武器属性条（如果 PaintWeaponController 已存在）
            var pwc = FindObjectOfType<PaintWeaponController>();
            if (pwc != null) pwc.ForceRecalculateStats();
        }

        private void SelectUnder(UnderbarrelAttachment u)
        {
            WeaponAttachments.SetUnder(u);
            WeaponAttachments.Save();
            RefreshAttachmentHighlights();
            RefreshAttachmentTooltip();
            var pwc = FindObjectOfType<PaintWeaponController>();
            if (pwc != null) pwc.ForceRecalculateStats();
        }

        private void RefreshAttachmentHighlights()
        {
            if (_muzzleButtons != null)
            {
                var cur = WeaponAttachments.CurrentMuzzle;
                MuzzleAttachment[] all = { MuzzleAttachment.None, MuzzleAttachment.DuckbillShotgun, MuzzleAttachment.RicochetCap, MuzzleAttachment.SpongeSuppressor };
                for (int i = 0; i < _muzzleButtons.Length; i++)
                {
                    Image bg = _muzzleButtons[i].GetComponent<Image>();
                    if (bg == null) continue;
                    Color32 c = all[i] == cur ? _highlightColor : _paperColor;
                    bg.color = new Color(c.r / 255f, c.g / 255f, c.b / 255f, 0.95f);
                }
            }
            if (_underButtons != null)
            {
                var cur = WeaponAttachments.CurrentUnder;
                UnderbarrelAttachment[] all = { UnderbarrelAttachment.None, UnderbarrelAttachment.ReinforcedSplint, UnderbarrelAttachment.SpringGrip, UnderbarrelAttachment.MiniThruster };
                for (int i = 0; i < _underButtons.Length; i++)
                {
                    Image bg = _underButtons[i].GetComponent<Image>();
                    if (bg == null) continue;
                    Color32 c = all[i] == cur ? _highlightColor : _paperColor;
                    bg.color = new Color(c.r / 255f, c.g / 255f, c.b / 255f, 0.95f);
                }
            }
        }

        private void RefreshAttachmentTooltip()
        {
            if (_attachmentsTooltip == null) return;
            var muzzle = WeaponAttachments.CurrentMuzzle;
            var under = WeaponAttachments.CurrentUnder;
            _attachmentsTooltip.text = WeaponAttachments.DisplayName(muzzle) + " · " + WeaponAttachments.Tooltip(muzzle)
                                       + "   |   " + WeaponAttachments.DisplayName(under) + " · " + WeaponAttachments.Tooltip(under);
        }

        #endregion

        private Button BuildPaintButton(RectTransform rect, string label, float width, float height)
        {
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = _roundedSprite;
            image.type = Image.Type.Sliced;
            image.color = new Color(_paperColor.r / 255f, _paperColor.g / 255f, _paperColor.b / 255f, 0.95f);
            image.raycastTarget = true;
            AddThickOutline(rect.gameObject, _inkColor, 3f);

            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            Text text = CreateText(rect, label, 22, _inkColor, TextAnchor.MiddleCenter);
            SetTextRect(text, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            return button;
        }

        private void RefreshButtonHighlights()
        {
            if (_toolButtons == null || _brushButtons == null) return;

            // 工具按钮顺序与 BuildGeneratedButtons 里完全一致：Circle, Square, Line, BucketFill
            BrushTool[] toolEnums = { BrushTool.Circle, BrushTool.Square, BrushTool.Line, BrushTool.BucketFill };

            for (int i = 0; i < _toolButtons.Length; i++)
            {
                if (_toolButtons[i] == null) continue;
                Image bg = _toolButtons[i].GetComponent<Image>();
                if (bg == null) continue;
                Color32 c = _currentTool == toolEnums[i] ? _highlightColor : _paperColor;
                bg.color = new Color(c.r / 255f, c.g / 255f, c.b / 255f, 0.95f);
            }

            int brushIdx = -1;
            for (int i = 0; i < AllowedBrushSizes.Length; i++)
                if (AllowedBrushSizes[i] == _brushSize) { brushIdx = i; break; }

            for (int i = 0; i < _brushButtons.Length; i++)
            {
                if (_brushButtons[i] == null) continue;
                Image bg = _brushButtons[i].GetComponent<Image>();
                if (bg == null) continue;
                Color32 c = i == brushIdx ? _highlightColor : _paperColor;
                bg.color = new Color(c.r / 255f, c.g / 255f, c.b / 255f, 0.95f);
            }
        }

        #endregion

        #region 构建工具

        private static RectTransform CreateButtonRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.localScale = Vector3.one;
            return rect;
        }

        private static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
                                     Vector2 pos, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        private Text CreateText(RectTransform parent, string content, int size, Color32 color, TextAnchor anchor)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            RectTransform rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            Text text = go.AddComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.color = new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f);
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static void SetTextRect(Text text, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
                                         Vector2 pos, Vector2 size)
        {
            RectTransform rt = text.rectTransform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        /// <summary>粗描边：单枚对角 Outline（4 向黑边，比三层 8 向叠加少 2/3 顶点）。</summary>
        private static void AddThickOutline(GameObject target, Color32 color, float distance)
        {
            Color c = new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f);
            Outline d = target.AddComponent<Outline>();
            d.effectColor = c; d.effectDistance = new Vector2(distance, distance);
        }

        private static Sprite CreateSolidSprite()
        {
            Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color32[] px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
            texture.SetPixels32(px); texture.Apply();
            texture.hideFlags = HideFlags.DontSave;
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        /// <summary>程序化圆角矩形贴图；border > 0 时按九宫格切片使用。</summary>
        private static Sprite CreateRoundedSprite(int size, int radius, float border)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                    float dy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                    float dist = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f));
                    float alpha = Mathf.Clamp01(radius - dist);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels); texture.Apply();
            texture.hideFlags = HideFlags.DontSave;
            Vector4 borders = new Vector4(border, border, border, border);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, borders);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        /// <summary>把中文字体套到场景里已有的 Text / 按钮标签上（场景内建 UI 在编辑器里写死了 LegacyRuntime.ttf）。</summary>
        private void ApplyFontToSerializedUi()
        {
            UIFontResolver.ApplyTo(_statusText, _font);

            ApplyFontToButton(_confirmButton);
            ApplyFontToButton(_clearButton);
            ApplyFontToButton(_bpRifleButton);
            ApplyFontToButton(_bpCannonButton);
            ApplyFontToButton(_bpSniperButton);
            ApplyFontToButton(_bpSMGButton);
            ApplyFontToButton(_bpShotgunButton);
            ApplyFontToButton(_toolCircleButton);
            ApplyFontToButton(_toolSquareButton);
            ApplyFontToButton(_toolLineButton);
            ApplyFontToButton(_toolBucketButton);
            ApplyFontToButton(_brushSmallButton);
            ApplyFontToButton(_brushMedButton);
            ApplyFontToButton(_brushLargeButton);
            ApplyFontToButton(_brushXLButton);
        }

        /// <summary>给按钮的子 Text 换字体。</summary>
        private void ApplyFontToButton(Button button)
        {
            if (button == null || _font == null)
            {
                return;
            }

            Text label = button.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.font = _font;
            }
        }

        #endregion
    }
}
