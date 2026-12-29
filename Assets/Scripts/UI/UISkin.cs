using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

/// Shared look & feel: sprites from Resources/UI, fonts from Resources/Fonts,
/// and small helpers to build UI from code.
public static class UISkin
{
    // ── Palette ───────────────────────────────────────────────────
    public static readonly Color Gold = new Color(0.95f, 0.80f, 0.45f);
    public static readonly Color GoldDark = new Color(0.62f, 0.47f, 0.18f);
    public static readonly Color Ink = new Color(0.10f, 0.07f, 0.03f);
    public static readonly Color TextLight = new Color(0.93f, 0.92f, 0.88f);
    public static readonly Color TextDim = new Color(0.70f, 0.70f, 0.75f);
    public static readonly Color PlayerBlue = new Color(0.35f, 0.65f, 1f);
    public static readonly Color EnemyRed = new Color(1f, 0.38f, 0.32f);
    public static readonly Color Good = new Color(0.45f, 1f, 0.5f);
    public static readonly Color Bad = new Color(1f, 0.45f, 0.4f);

    // ── Sprites ───────────────────────────────────────────────────
    private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

    public static Sprite Sprite(string name, float border = 0f)
    {
        string key = name + "|" + border;
        Sprite s;
        if (sprites.TryGetValue(key, out s) && s != null) return s;

        Texture2D tex = Resources.Load<Texture2D>("UI/" + name);
        if (tex == null)
        {
            Sprite direct = Resources.Load<Sprite>("UI/" + name);
            sprites[key] = direct;
            return direct;
        }
        tex.wrapMode = TextureWrapMode.Clamp;
        s = UnityEngine.Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f),
                                      100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        s.name = name;
        sprites[key] = s;
        return s;
    }

    public static Sprite Panel => Sprite("panel", 26);
    public static Sprite PanelDark => Sprite("panel_dark", 26);
    public static Sprite PanelLight => Sprite("panel_light", 26);
    public static Sprite White => Sprite("white");

    // ── Fonts ─────────────────────────────────────────────────────
    private static TMP_FontAsset title, cardName, body, bold;
    private static bool fontsLoaded;

    public static TMP_FontAsset TitleFont { get { LoadFonts(); return title; } }
    public static TMP_FontAsset CardFont { get { LoadFonts(); return cardName; } }
    public static TMP_FontAsset BodyFont { get { LoadFonts(); return body; } }
    public static TMP_FontAsset BoldFont { get { LoadFonts(); return bold; } }

    private static void LoadFonts()
    {
        if (fontsLoaded) return;
        fontsLoaded = true;
        TMP_FontAsset fallback = TMP_Settings.defaultFontAsset;
        title = MakeFont("Fonts/Cinzel-Bold", fallback);
        cardName = MakeFont("Fonts/Marcellus-Regular", fallback);
        body = MakeFont("Fonts/RobotoCondensed-Regular", fallback);
        bold = MakeFont("Fonts/RobotoCondensed-Bold", fallback);
    }

    private static TMP_FontAsset MakeFont(string path, TMP_FontAsset fallback)
    {
        try
        {
            Font f = Resources.Load<Font>(path);
            if (f == null) return fallback;
            TMP_FontAsset fa = TMP_FontAsset.CreateFontAsset(f);
            if (fa == null) return fallback;
            if (fallback != null)
            {
                if (fa.fallbackFontAssetTable == null) fa.fallbackFontAssetTable = new List<TMP_FontAsset>();
                fa.fallbackFontAssetTable.Add(fallback);
            }
            return fa;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[UISkin] Font " + path + " failed: " + e.Message);
            return fallback;
        }
    }

    // ── Card graphics ─────────────────────────────────────────────

    public static Sprite FrameFor(CardData d)
    {
        if (d == null) return Sprite("frame_monster");
        if (d.cardType == CardType.Trap) return Sprite("frame_trap");
        if (d.cardType == CardType.Spell) return Sprite("frame_spell");
        if (d.isRitualMonster) return Sprite("frame_ritual");
        if (d.isFusionMonster) return Sprite("frame_fusion");
        return Sprite("frame_monster");
    }

    public static Sprite AttributeIcon(CardData d)
    {
        if (d == null) return null;
        if (d.cardType == CardType.Spell) return Sprite("attr_spell");
        if (d.cardType == CardType.Trap) return Sprite("attr_trap");
        return d.attribute == CardAttribute.None ? null : Sprite("attr_" + d.attribute.ToString().ToLowerInvariant());
    }

    public static Sprite GuardianIcon(GuardianStar s)
    {
        return s == GuardianStar.None ? null : Sprite("gs_" + s.ToString().ToLowerInvariant());
    }

    private static readonly Dictionary<CardData, Sprite> artCache = new Dictionary<CardData, Sprite>();

    /// Card artwork for the art window:
    ///  1. Resources/CardArt/<fmId> or <password> (e.g. from YuGiOh > Download Card Artwork)
    ///  2. the card's own artwork sprite (a full card picture is cropped to its art box)
    ///  3. an attribute-coloured placeholder
    public static Sprite ArtFor(CardData d)
    {
        if (d == null) return null;
        Sprite s;
        if (artCache.TryGetValue(d, out s) && s != null) return s;

        Texture2D tex = null;
        if (d.fmId > 0) tex = Resources.Load<Texture2D>("CardArt/" + d.fmId);
        if (tex == null && !string.IsNullOrEmpty(d.password)) tex = Resources.Load<Texture2D>("CardArt/" + d.password);
        if (tex != null)
            s = UnityEngine.Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        else if (d.artwork != null)
        {
            Rect r = d.artwork.textureRect;
            if (r.height > r.width * 1.25f)   // a whole card picture: crop the art box
            {
                Rect art = new Rect(r.x + r.width * 0.115f, r.y + r.height * 0.265f, r.width * 0.77f, r.height * 0.505f);
                s = UnityEngine.Sprite.Create(d.artwork.texture, art, new Vector2(0.5f, 0.5f));
            }
            else s = d.artwork;
        }
        else
        {
            string key = d.cardType == CardType.Spell ? "spell" : d.cardType == CardType.Trap ? "trap"
                       : d.attribute == CardAttribute.None ? "dark" : d.attribute.ToString().ToLowerInvariant();
            s = Sprite("art_" + key);
        }
        artCache[d] = s;
        return s;
    }

    public static bool HasRealArt(CardData d)
    {
        if (d == null) return false;
        if (d.artwork != null) return true;
        if (d.fmId > 0 && Resources.Load<Texture2D>("CardArt/" + d.fmId) != null) return true;
        return false;
    }

    // ── Factory ───────────────────────────────────────────────────

    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    public static Image Image(string name, Transform parent, Sprite sprite, Color color, bool raycast = false)
    {
        RectTransform rt = Rect(name, parent);
        Image img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = raycast;
        if (sprite != null && sprite.border != Vector4.zero) img.type = UnityEngine.UI.Image.Type.Sliced;
        return img;
    }

    public static Image Panel9(string name, Transform parent, Sprite sprite = null, Color? color = null)
    {
        Image img = Image(name, parent, sprite ?? Panel, color ?? Color.white, true);
        img.type = UnityEngine.UI.Image.Type.Sliced;
        return img;
    }

    public static TextMeshProUGUI Text(string name, Transform parent, string text, TMP_FontAsset font, float size,
                                       Color color, TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        RectTransform rt = Rect(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.overflowMode = TextOverflowModes.Ellipsis;
        return t;
    }

    public static TextMeshProUGUI AutoText(string name, Transform parent, TMP_FontAsset font, float max, Color color,
                                           TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var t = Text(name, parent, "", font, max, color, align);
        t.enableAutoSizing = true;
        t.fontSizeMin = 2f;
        t.fontSizeMax = max;
        t.margin = Vector4.zero;
        return t;
    }

    public enum ButtonStyle { Gold, Blue, Red, Gray }

    public static Button Button(string label, Transform parent, ButtonStyle style, Action onClick,
                                float fontSize = 22f)
    {
        string spr = style == ButtonStyle.Gold ? "btn_gold" : style == ButtonStyle.Blue ? "btn_blue"
                   : style == ButtonStyle.Red ? "btn_red" : "btn_gray";
        Image bg = Image("Btn_" + label, parent, Sprite(spr, 14), Color.white, true);
        bg.type = UnityEngine.UI.Image.Type.Sliced;
        Button b = bg.gameObject.AddComponent<Button>();
        ColorBlock cb = b.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.1f, 1.1f, 1.1f);
        cb.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.7f);
        cb.selectedColor = Color.white;
        cb.fadeDuration = 0.08f;
        b.colors = cb;
        if (onClick != null) b.onClick.AddListener(() => onClick());
        bg.gameObject.AddComponent<HoverScale>();

        Color tc = style == ButtonStyle.Gold ? Ink : TextLight;
        var t = Text("Label", bg.transform, label, TitleFont, fontSize, tc);
        t.fontStyle = FontStyles.Bold;
        Stretch(t.rectTransform, 6, 2);
        return b;
    }

    public static void SetButtonLabel(Button b, string label)
    {
        var t = b.GetComponentInChildren<TextMeshProUGUI>(true);
        if (t != null) t.text = label;
    }

    // ── Layout helpers (reference resolution 1920x1080, origin = screen centre) ──

    public static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    public static void Stretch(RectTransform rt, float padX = 0f, float padY = 0f)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(padX, padY);
        rt.offsetMax = new Vector2(-padX, -padY);
    }

    /// Anchor by normalised rectangle (x0,y0)-(x1,y1) measured from the TOP-left.
    public static void Norm(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        rt.anchorMin = new Vector2(x0, 1f - y1);
        rt.anchorMax = new Vector2(x1, 1f - y0);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }

    public static Canvas MakeCanvas(string name, int sortOrder)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas c = go.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = sortOrder;
        ConfigureScaler(go.GetComponent<CanvasScaler>());
        return c;
    }

    public static void ConfigureScaler(CanvasScaler s)
    {
        s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        s.referenceResolution = new Vector2(1920, 1080);
        s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        s.matchWidthOrHeight = 0.5f;
    }

    public static void EnsureEventSystem()
    {
        if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    // ── Tweens (coroutines) ───────────────────────────────────────

    public static float EaseOut(float t) => 1f - (1f - t) * (1f - t);
    public static float EaseInOut(float t) => t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) / 2f;

    public static IEnumerator Fade(CanvasGroup g, float from, float to, float time)
    {
        if (g == null) yield break;
        for (float t = 0; t < time; t += Time.deltaTime)
        {
            if (g == null) yield break;
            g.alpha = Mathf.Lerp(from, to, EaseInOut(t / time));
            yield return null;
        }
        if (g != null) g.alpha = to;
    }

    public static IEnumerator Scale(Transform tr, Vector3 from, Vector3 to, float time)
    {
        for (float t = 0; t < time; t += Time.deltaTime)
        {
            if (tr == null) yield break;
            tr.localScale = Vector3.LerpUnclamped(from, to, EaseOut(t / time));
            yield return null;
        }
        if (tr != null) tr.localScale = to;
    }

    public static IEnumerator MoveWorld(Transform tr, Vector3 from, Vector3 to, float time)
    {
        for (float t = 0; t < time; t += Time.deltaTime)
        {
            if (tr == null) yield break;
            tr.position = Vector3.LerpUnclamped(from, to, EaseInOut(t / time));
            yield return null;
        }
        if (tr != null) tr.position = to;
    }
}

/// Gentle grow on hover for buttons / clickable cards.
public class HoverScale : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public float scale = 1.05f;
    private Vector3 baseScale = Vector3.one;
    private bool hovered;

    void Awake() => baseScale = transform.localScale;

    public void OnPointerEnter(PointerEventData e)
    {
        if (hovered) return;
        hovered = true;
        baseScale = transform.localScale;
        transform.localScale = baseScale * scale;
    }

    public void OnPointerExit(PointerEventData e)
    {
        if (!hovered) return;
        hovered = false;
        transform.localScale = baseScale;
    }

    void OnDisable()
    {
        if (hovered) { transform.localScale = baseScale; hovered = false; }
    }
}

/// Generic hover / click callbacks.
public class PointerRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public Action onEnter, onExit, onLeftClick, onRightClick;

    public void OnPointerEnter(PointerEventData e) => onEnter?.Invoke();
    public void OnPointerExit(PointerEventData e) => onExit?.Invoke();
    public void OnPointerClick(PointerEventData e)
    {
        if (e.button == PointerEventData.InputButton.Right) onRightClick?.Invoke();
        else if (e.button == PointerEventData.InputButton.Left) onLeftClick?.Invoke();
    }
}
