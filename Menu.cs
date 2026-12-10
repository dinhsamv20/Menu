using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

public class MenuAimbot : MonoBehaviour
{
    // ====== CONFIG TĨNH — aimbot logic đọc từ đây ======
    public static bool AimbotEnabled   = false;
    public static bool SilentAim       = false;
    public static bool WallCheck       = false;
    public static bool TargetLock      = false;
    public static bool TriggerBot      = false;
    public static bool Prediction      = false;
    public static bool FovCircle       = false;

    public static float FieldOfView    = 60f;
    public static float Smoothness     = 50f;
    public static int   AimHeight      = 2; // 0=Body 1=Chest 2=Head

    public static bool  IsActivated    = false;

    // ====== UI refs ======
    private Canvas    _canvas;
    private RectTransform _panelRect;
    private GameObject _panelRoot;
    private Button    _activateBtn;
    private Image     _activateBtnImg;
    private Image     _statusDot;
    private Text      _activateLabel;

    private static readonly Color ColBg      = new Color(0.05f, 0.05f, 0.07f, 0.96f);
    private static readonly Color ColPanel   = new Color(0.08f, 0.08f, 0.11f, 1f);
    private static readonly Color ColBorder  = new Color(0.16f, 0.16f, 0.22f, 1f);
    private static readonly Color ColText    = new Color(0.82f, 0.82f, 0.88f, 1f);
    private static readonly Color ColSub     = new Color(0.35f, 0.35f, 0.43f, 1f);
    private static readonly Color ColAccent  = new Color(0f, 1f, 0.66f, 1f);
    private static readonly Color ColOff     = new Color(0.16f, 0.16f, 0.22f, 1f);
    private static readonly Color ColDanger  = new Color(1f, 0.23f, 0.36f, 1f);

    private readonly List<GameObject> _rows = new List<GameObject>();
    private Font _font;

    // ====== BUILD ======
    void Awake()
    {
        DontDestroyOnLoad(gameObject);
        _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        BuildCanvas();
        BuildPanel();
    }

    void BuildCanvas()
    {
        var canvasGo = new GameObject("AimbotCanvas");
        canvasGo.transform.SetParent(transform, false);

        _canvas = canvasGo.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 9999;

        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        scaler.matchWidthOrHeight = 0.5f;

        canvasGo.AddComponent<GraphicRaycaster>();
    }

    void BuildPanel()
    {
        // Root panel
        _panelRoot = new GameObject("AimbotPanel", typeof(RectTransform), typeof(Image));
        _panelRoot.transform.SetParent(_canvas.transform, false);

        _panelRect = _panelRoot.GetComponent<RectTransform>();
        _panelRect.anchorMin = _panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        _panelRect.pivot     = new Vector2(0.5f, 0.5f);
        _panelRect.sizeDelta = new Vector2(620, 1100);
        _panelRect.anchoredPosition = Vector2.zero;

        var bg = _panelRoot.GetComponent<Image>();
        bg.color = ColPanel;
        bg.raycastTarget = true;

        // Viền
        var outline = _panelRoot.AddComponent<Outline>();
        outline.effectColor = ColBorder;
        outline.effectDistance = new Vector2(2, 2);

        // Header (draggable)
        var header = CreateHeader();

        // Nội dung scroll
        var content = CreateScrollContent();

        // Footer + nút kích hoạt
        CreateFooter();
    }

    GameObject CreateHeader()
    {
        var header = new GameObject("Header", typeof(RectTransform), typeof(Image), typeof(DragHandler));
        header.transform.SetParent(_panelRoot.transform, false);

        var rt = header.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot     = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(0, 120);
        rt.anchoredPosition = Vector2.zero;

        var img = header.GetComponent<Image>();
        img.color = new Color(0.06f, 0.06f, 0.09f, 1f);

        // Gắn drag tới panel
        var drag = header.GetComponent<DragHandler>();
        drag.target = _panelRect;

        // Tiêu đề
        var title = CreateText("AIMBOT PANEL", header.transform, 32, FontStyle.Bold, ColText);
        var trt = title.rectTransform;
        trt.anchorMin = new Vector2(0f, 0f);
        trt.anchorMax = new Vector2(1f, 1f);
        trt.offsetMin = new Vector2(28, 0);
        trt.offsetMax = new Vector2(-120, 0);
        title.alignment = TextAnchor.MiddleLeft;

        // Chấm trạng thái
        var dotGo = new GameObject("StatusDot", typeof(RectTransform), typeof(Image));
        dotGo.transform.SetParent(header.transform, false);
        var dotRt = dotGo.GetComponent<RectTransform>();
        dotRt.anchorMin = dotRt.anchorMax = new Vector2(1f, 0.5f);
        dotRt.pivot = new Vector2(1f, 0.5f);
        dotRt.sizeDelta = new Vector2(22, 22);
        dotRt.anchoredPosition = new Vector2(-30, 0);

        _statusDot = dotGo.GetComponent<Image>();
        _statusDot.color = ColDanger;
        _statusDot.raycastTarget = false;

        return header;
    }

    Transform CreateScrollContent()
    {
        // Viewport
        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
        viewport.transform.SetParent(_panelRoot.transform, false);

        var vpRt = viewport.GetComponent<RectTransform>();
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.offsetMin = new Vector2(16, 150);   // chừa footer
        vpRt.offsetMax = new Vector2(-16, -128); // chừa header

        var vpImg = viewport.GetComponent<Image>();
        vpImg.color = new Color(0, 0, 0, 0.01f);
        viewport.GetComponent<Mask>().showMaskGraphic = false;

        // Content
        var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);

        var cRt = content.GetComponent<RectTransform>();
        cRt.anchorMin = new Vector2(0f, 1f);
        cRt.anchorMax = new Vector2(1f, 1f);
        cRt.pivot     = new Vector2(0.5f, 1f);
        cRt.sizeDelta = new Vector2(0, 0);

        var vlg = content.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 6;
        vlg.padding = new RectOffset(4, 4, 8, 8);
        vlg.childControlHeight = true;
        vlg.childControlWidth  = true;
        vlg.childForceExpandHeight = false;
        vlg.childForceExpandWidth  = true;

        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // ScrollRect
        var scroll = viewport.AddComponent<ScrollRect>();
        scroll.content = cRt;
        scroll.viewport = vpRt;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        // --- 10 chức năng ---
        AddToggle(content.transform, "Aimbot Enable", "Bật/tắt hệ thống ngắm",      v => AimbotEnabled = v);
        AddToggle(content.transform, "Silent Aim",    "Ngắm không giật camera",      v => SilentAim = v);
        AddToggle(content.transform, "Wall Check",    "Chỉ ngắm mục tiêu nhìn thấy", v => WallCheck = v);
        AddDivider(content.transform);
        AddSlider(content.transform, "Field of View", "Bán kính quét mục tiêu", 10f, 180f, 60f, "°", v => FieldOfView = v);
        AddSlider(content.transform, "Smoothness",    "Độ mượt khi kéo tâm",    0f, 100f, 50f, "%", v => Smoothness = v);
        AddSlider(content.transform, "Aim Height",    "Vị trí ngắm trên cơ thể", 0f, 2f, 2f, "", v => AimHeight = Mathf.RoundToInt(v));
        AddDivider(content.transform);
        AddToggle(content.transform, "Target Lock",   "Khóa mục tiêu một khi đã chọn", v => TargetLock = v);
        AddToggle(content.transform, "Trigger Bot",   "Tự động bắn khi tâm trùng địch", v => TriggerBot = v);
        AddToggle(content.transform, "Prediction",    "Dự đoán hướng di chuyển",      v => Prediction = v);
        AddToggle(content.transform, "FOV Circle",    "Hiển thị vòng quét",             v => FovCircle = v);

        return content.transform;
    }

    void CreateFooter()
    {
        var footer = new GameObject("Footer", typeof(RectTransform), typeof(Image));
        footer.transform.SetParent(_panelRoot.transform, false);

        var rt = footer.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot     = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(0, 140);
        rt.anchoredPosition = Vector2.zero;

        var img = footer.GetComponent<Image>();
        img.color = new Color(0.06f, 0.06f, 0.09f, 1f);

        // Nút kích hoạt
        var btnGo = new GameObject("ActivateBtn", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(footer.transform, false);

        var bRt = btnGo.GetComponent<RectTransform>();
        bRt.anchorMin = new Vector2(0f, 0f);
        bRt.anchorMax = new Vector2(1f, 1f);
        bRt.offsetMin = new Vector2(20, 20);
        bRt.offsetMax = new Vector2(-20, -20);

        _activateBtnImg = btnGo.GetComponent<Image>();
        _activateBtnImg.color = ColAccent;

        _activateBtn = btnGo.GetComponent<Button>();
        _activateBtn.transition = Selectable.Transition.None;
        _activateBtn.onClick.AddListener(OnActivatePressed);

        _activateLabel = CreateText("KÍCH HOẠT", btnGo.transform, 30, FontStyle.Bold, new Color(0.02f, 0.08f, 0.05f, 1f));
        var lRt = _activateLabel.rectTransform;
        lRt.anchorMin = Vector2.zero;
        lRt.anchorMax = Vector2.one;
        lRt.offsetMin = Vector2.zero;
        lRt.offsetMax = Vector2.zero;
        _activateLabel.alignment = TextAnchor.MiddleCenter;
    }

    // ====== ROW BUILDERS ======
    void AddToggle(Transform parent, string name, string desc, System.Action<bool> onChange)
    {
        var row = new GameObject(name + "Row", typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        row.GetComponent<LayoutElement>().preferredHeight = 92;

        // Label
        var label = CreateText(name, row.transform, 26, FontStyle.Bold, ColText);
        var lrt = label.rectTransform;
        lrt.anchorMin = new Vector2(0f, 0.5f);
        lrt.anchorMax = new Vector2(1f, 1f);
        lrt.offsetMin = new Vector2(12, 8);
        lrt.offsetMax = new Vector2(-110, 0);
        label.alignment = TextAnchor.MiddleLeft;

        var sub = CreateText(desc, row.transform, 19, FontStyle.Normal, ColSub);
        var srt = sub.rectTransform;
        srt.anchorMin = new Vector2(0f, 0f);
        srt.anchorMax = new Vector2(1f, 0.5f);
        srt.offsetMin = new Vector2(12, 0);
        srt.offsetMax = new Vector2(-110, -4);
        sub.alignment = TextAnchor.MiddleLeft;

        // Switch
        var switchGo = new GameObject("Switch", typeof(RectTransform), typeof(Image), typeof(Toggle));
        switchGo.transform.SetParent(row.transform, false);
        var swRt = switchGo.GetComponent<RectTransform>();
        swRt.anchorMin = swRt.anchorMax = new Vector2(1f, 0.5f);
        swRt.pivot = new Vector2(1f, 0.5f);
        swRt.sizeDelta = new Vector2(96, 50);
        swRt.anchoredPosition = new Vector2(-16, 0);

        var swBg = switchGo.GetComponent<Image>();
        swBg.color = ColOff;

        var knobGo = new GameObject("Knob", typeof(RectTransform), typeof(Image));
        knobGo.transform.SetParent(switchGo.transform, false);
        var kRt = knobGo.GetComponent<RectTransform>();
        kRt.anchorMin = kRt.anchorMax = new Vector2(0f, 0.5f);
        kRt.pivot = new Vector2(0f, 0.5f);
        kRt.sizeDelta = new Vector2(40, 40);
        kRt.anchoredPosition = new Vector2(5, 0);

        var knobImg = knobGo.GetComponent<Image>();
        knobImg.color = ColSub;

        var toggle = switchGo.GetComponent<Toggle>();
        toggle.targetGraphic = knobImg;
        toggle.transition = Selectable.Transition.None;
        toggle.onValueChanged.AddListener(v =>
        {
            swBg.color = v ? new Color(0.06f, 0.24f, 0.18f, 1f) : ColOff;
            knobImg.color = v ? ColAccent : ColSub;
            kRt.anchoredPosition = new Vector2(v ? 51 : 5, 0);
            onChange?.Invoke(v);
        });

        _rows.Add(row);
    }

    void AddSlider(Transform parent, string name, string desc, float min, float max, float val, string unit, System.Action<float> onChange)
    {
        var row = new GameObject(name + "Row", typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        row.GetComponent<LayoutElement>().preferredHeight = 124;

        var label = CreateText(name, row.transform, 26, FontStyle.Bold, ColText);
        var lrt = label.rectTransform;
        lrt.anchorMin = new Vector2(0f, 1f);
        lrt.anchorMax = new Vector2(1f, 1f);
        lrt.offsetMin = new Vector2(12, -46);
        lrt.offsetMax = new Vector2(-110, 0);
        label.alignment = TextAnchor.MiddleLeft;

        var sub = CreateText(desc, row.transform, 19, FontStyle.Normal, ColSub);
        var srt = sub.rectTransform;
        srt.anchorMin = new Vector2(0f, 1f);
        srt.anchorMax = new Vector2(1f, 1f);
        srt.offsetMin = new Vector2(12, -78);
        srt.offsetMax = new Vector2(-110, -46);
        sub.alignment = TextAnchor.MiddleLeft;

        // Giá trị hiển thị
        var valText = CreateText(FormatVal(val, unit), row.transform, 22, FontStyle.Bold, ColAccent);
        var vrt = valText.rectTransform;
        vrt.anchorMin = vrt.anchorMax = new Vector2(1f, 1f);
        vrt.pivot = new Vector2(1f, 1f);
        vrt.sizeDelta = new Vector2(100, 40);
        vrt.anchoredPosition = new Vector2(-16, -8);
        valText.alignment = TextAnchor.MiddleRight;

        // Slider
        var sliderGo = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
        sliderGo.transform.SetParent(row.transform, false);
        var srRt = sliderGo.GetComponent<RectTransform>();
        srRt.anchorMin = new Vector2(0f, 0f);
        srRt.anchorMax = new Vector2(1f, 0f);
        srRt.pivot = new Vector2(0.5f, 0f);
        srRt.offsetMin = new Vector2(16, 16);
        srRt.offsetMax = new Vector2(-16, 52);

        // Track nền
        var bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
        bgGo.transform.SetParent(sliderGo.transform, false);
        var bRt = bgGo.GetComponent<RectTransform>();
        bRt.anchorMin = new Vector2(0f, 0.5f);
        bRt.anchorMax = new Vector2(1f, 0.5f);
        bRt.sizeDelta = new Vector2(0, 10);
        var bgImg = bgGo.GetComponent<Image>();
        bgImg.color = ColOff;

        // Fill
        var fillArea = new GameObject("FillArea", typeof(RectTransform));
        fillArea.transform.SetParent(sliderGo.transform, false);
        var fArt = fillArea.GetComponent<RectTransform>();
        fArt.anchorMin = new Vector2(0f, 0.5f);
        fArt.anchorMax = new Vector2(1f, 0.5f);
        fArt.sizeDelta = new Vector2(-20, 10);

        var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fill.transform.SetParent(fillArea.transform, false);
        var fillRt = fill.GetComponent<RectTransform>();
        fillRt.sizeDelta = Vector2.zero;
        var fillImg = fill.GetComponent<Image>();
        fillImg.color = ColAccent;

        // Handle
        var handleArea = new GameObject("HandleArea", typeof(RectTransform));
        handleArea.transform.SetParent(sliderGo.transform, false);
        var hArt = handleArea.GetComponent<RectTransform>();
        hArt.anchorMin = new Vector2(0f, 0.5f);
        hArt.anchorMax = new Vector2(1f, 0.5f);
        hArt.sizeDelta = new Vector2(-20, 50);

        var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
        handle.transform.SetParent(handleArea.transform, false);
        var hRt = handle.GetComponent<RectTransform>();
        hRt.sizeDelta = new Vector2(44, 44);
        var hImg = handle.GetComponent<Image>();
        hImg.color = ColAccent;

        var slider = sliderGo.GetComponent<Slider>();
        slider.fillRect = fillRt;
        slider.handleRect = hRt;
        slider.targetGraphic = hImg;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = max;
        slider.value = val;
        slider.onValueChanged.AddListener(v =>
        {
            valText.text = FormatVal(v, unit);
            onChange?.Invoke(v);
        });

        _rows.Add(row);
    }

    void AddDivider(Transform parent)
    {
        var div = new GameObject("Divider", typeof(RectTransform), typeof(LayoutElement), typeof(Image));
        div.transform.SetParent(parent, false);
        div.GetComponent<LayoutElement>().preferredHeight = 2;
        div.GetComponent<Image>().color = ColBorder;
        _rows.Add(div);
    }

    string FormatVal(float v, string unit)
    {
        if (unit == "") // Aim Height
        {
            int i = Mathf.RoundToInt(v);
            return i == 0 ? "Body" : i == 1 ? "Chest" : "Head";
        }
        return Mathf.RoundToInt(v) + unit;
    }

    // ====== ACTIVATE ======
    void OnActivatePressed()
    {
        IsActivated = !IsActivated;

        if (IsActivated)
        {
            _activateLabel.text = "ĐANG HOẠT ĐỘNG — NHẤN ĐỂ TẮT";
            _activateBtnImg.color = ColDanger;
            _activateLabel.color = Color.white;
            _statusDot.color = ColAccent;
            LogConfig();
        }
        else
        {
            _activateLabel.text = "KÍCH HOẠT";
            _activateBtnImg.color = ColAccent;
            _activateLabel.color = new Color(0.02f, 0.08f, 0.05f, 1f);
            _statusDot.color = ColDanger;
            Debug.Log("[Aimbot] Đã tắt.");
        }
    }

    void LogConfig()
    {
        Debug.Log($"[Aimbot] KÍCH HOẠT — Aimbot:{AimbotEnabled} Silent:{SilentAim} Wall:{WallCheck} " +
                  $"Lock:{TargetLock} Trigger:{TriggerBot} Pred:{Prediction} Circle:{FovCircle} " +
                  $"FOV:{FieldOfView} Smooth:{Smoothness} Height:{AimHeight}");
    }

    // ====== HELPERS ======
    Text CreateText(string str, Transform parent, int size, FontStyle style, Color color)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = _font;
        t.text = str;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }
}

// ====== DRAG HANDLER CHO MOBILE ======
public class DragHandler : MonoBehaviour, IPointerDownHandler, IDragHandler
{
    public RectTransform target;
    private Vector2 _offset;

    public void OnPointerDown(PointerEventData e)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            target.parent as RectTransform, e.position, e.pressEventCamera, out var local);
        _offset = target.anchoredPosition - local;
    }

    public void OnDrag(PointerEventData e)
    {
        if (target == null) return;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            target.parent as RectTransform, e.position, e.pressEventCamera, out var local))
        {
            target.anchoredPosition = local + _offset;
        }
    }
}