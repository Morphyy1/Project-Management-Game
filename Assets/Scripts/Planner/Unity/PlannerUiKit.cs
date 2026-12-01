using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Палитра и помощники для экрана планировщика: панели со скруглёнными углами, тексты TMP,
/// кнопки, раскладки. Интерфейс собирается кодом, как и остальной UI демо-сцены (SceneBuilder).
/// </summary>
public static class PlannerUiKit
{
    // ---- палитра ----
    public static readonly Color Background = new Color(0.07f, 0.08f, 0.105f, 1f);
    public static readonly Color Card = new Color(0.115f, 0.13f, 0.17f, 1f);
    public static readonly Color CardRaised = new Color(0.16f, 0.18f, 0.23f, 1f);
    public static readonly Color Grid = new Color(1f, 1f, 1f, 0.06f);
    public static readonly Color GridStrong = new Color(1f, 1f, 1f, 0.16f);
    public static readonly Color TextMain = new Color(0.93f, 0.95f, 0.98f, 1f);
    public static readonly Color TextMuted = new Color(0.6f, 0.65f, 0.73f, 1f);
    public static readonly Color Accent = new Color(0.16f, 0.47f, 0.7f, 1f);
    public static readonly Color AccentBright = new Color(0.3f, 0.63f, 0.93f, 1f);
    public static readonly Color Good = new Color(0.27f, 0.7f, 0.4f, 1f);
    public static readonly Color Bad = new Color(0.86f, 0.32f, 0.32f, 1f);
    public static readonly Color Warn = new Color(0.95f, 0.7f, 0.25f, 1f);
    public static readonly Color Wheat = new Color(0.89f, 0.72f, 0.27f, 1f);
    public static readonly Color Pumpkin = new Color(0.93f, 0.5f, 0.2f, 1f);
    public static readonly Color RainBand = new Color(0.35f, 0.6f, 0.95f, 0.2f);
    public static readonly Color ForbiddenZone = new Color(0.86f, 0.32f, 0.32f, 0.16f);

    public static readonly Color[] WorkerColors =
    {
        new Color(0.36f, 0.62f, 0.96f, 1f),
        new Color(0.68f, 0.48f, 0.93f, 1f)
    };

    private static Sprite s_Rounded;

    /// <summary>Спрайт со скруглёнными углами для 9-slice (генерируется один раз).</summary>
    public static Sprite RoundedSprite
    {
        get
        {
            if (s_Rounded != null) return s_Rounded;
            const int size = 32;
            const float radius = 9f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "PlannerRounded"
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                    float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    float a = Mathf.Clamp01(radius - d + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            s_Rounded = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                      SpriteMeshType.FullRect, new Vector4(12, 12, 12, 12));
            s_Rounded.name = "PlannerRounded";
            return s_Rounded;
        }
    }

    // ---- базовые элементы ----

    public static RectTransform NewRect(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    /// <summary>Растянуть по родителю с отступами (left, top, right, bottom).</summary>
    public static RectTransform Stretch(RectTransform rt, float left = 0, float top = 0, float right = 0, float bottom = 0)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
        return rt;
    }

    /// <summary>Положение долями родителя (anchors) плюс отступы в пикселях.</summary>
    public static RectTransform Anchor(RectTransform rt, Vector2 min, Vector2 max,
                                       Vector2 offsetMin = default, Vector2 offsetMax = default)
    {
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        return rt;
    }

    public static Image Panel(Transform parent, string name, Color color, bool rounded = true)
    {
        RectTransform rt = NewRect(parent, name);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        if (rounded)
        {
            img.sprite = RoundedSprite;
            img.type = Image.Type.Sliced;
        }
        return img;
    }

    public static TextMeshProUGUI Label(Transform parent, string text, float size, Color color,
                                      TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft,
                                      FontStyles style = FontStyles.Normal)
    {
        RectTransform rt = NewRect(parent, "Text");
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = align;
        tmp.fontStyle = style;
        tmp.richText = true;
        tmp.enableWordWrapping = true;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.raycastTarget = false;
        return tmp;
    }

    /// <summary>Кнопка с подписью.</summary>
    public static Button MakeButton(Transform parent, string label, Color color, Action onClick,
                                float fontSize = 22f, Color? textColor = null)
    {
        Image bg = Panel(parent, "Button", color);
        bg.raycastTarget = true;
        var btn = bg.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
        cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        cb.selectedColor = Color.white;
        cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.5f);
        cb.colorMultiplier = 1f;
        btn.colors = cb;
        if (onClick != null) btn.onClick.AddListener(new UnityAction(onClick));

        TextMeshProUGUI t = Label(bg.transform, label, fontSize, textColor ?? TextMain, TextAlignmentOptions.Center,
                                 FontStyles.Bold);
        Stretch(t.rectTransform, 8, 2, 8, 2);
        t.enableWordWrapping = false;
        return btn;
    }

    public static LayoutElement Size(Component c, float preferredWidth = -1, float preferredHeight = -1,
                                     float flexibleWidth = -1, float flexibleHeight = -1)
    {
        LayoutElement le = c.GetComponent<LayoutElement>();
        if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
        if (preferredWidth >= 0) { le.preferredWidth = preferredWidth; le.minWidth = preferredWidth; }
        if (preferredHeight >= 0) { le.preferredHeight = preferredHeight; le.minHeight = preferredHeight; }
        if (flexibleWidth >= 0) le.flexibleWidth = flexibleWidth;
        if (flexibleHeight >= 0) le.flexibleHeight = flexibleHeight;
        return le;
    }

    public static VerticalLayoutGroup Column(Component c, float spacing, int padding = 0)
    {
        var v = c.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = spacing;
        v.padding = new RectOffset(padding, padding, padding, padding);
        v.childAlignment = TextAnchor.UpperLeft;
        v.childControlWidth = true;
        v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        return v;
    }

    public static HorizontalLayoutGroup Row(Component c, float spacing, int padding = 0)
    {
        var h = c.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = spacing;
        h.padding = new RectOffset(padding, padding, padding, padding);
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = true;
        return h;
    }

    /// <summary>Пустая строка-контейнер внутри вертикальной раскладки.</summary>
    public static RectTransform RowBox(Transform parent, float height, float spacing = 8f)
    {
        RectTransform rt = NewRect(parent, "Row");
        Row(rt, spacing);
        Size(rt, -1, height);
        return rt;
    }

    /// <summary>Прокручиваемый вертикальный список; возвращает контейнер для строк.</summary>
    public static RectTransform ScrollList(Transform parent, float spacing)
    {
        RectTransform root = NewRect(parent, "Scroll");
        var scroll = root.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        RectTransform viewport = Stretch(NewRect(root, "Viewport"));
        var vpImage = viewport.gameObject.AddComponent<Image>();
        vpImage.color = new Color(0, 0, 0, 0);
        viewport.gameObject.AddComponent<RectMask2D>();

        RectTransform content = NewRect(viewport, "Content");
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = new Vector2(1, 1);
        content.pivot = new Vector2(0.5f, 1);
        content.offsetMin = Vector2.zero;
        content.offsetMax = Vector2.zero;
        Column(content, spacing);
        var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll.viewport = viewport;
        scroll.content = content;
        return content;
    }

    public static void Clear(Transform t)
    {
        for (int i = t.childCount - 1; i >= 0; i--)
        {
            GameObject child = t.GetChild(i).gameObject;
            child.SetActive(false);
            UnityEngine.Object.Destroy(child);
        }
    }

    public static string Hex(Color c)
    {
        return "#" + ColorUtility.ToHtmlStringRGB(c);
    }

    public static Color CropColor(Planner.OperationData op)
    {
        return Planner.FarmCatalog.IsWheat(op) ? Wheat : Pumpkin;
    }
}
