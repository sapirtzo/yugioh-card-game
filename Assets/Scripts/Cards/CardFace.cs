using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// Draws a Forbidden Memories style card (frame, name, attribute, level stars,
/// artwork, description, ATK/DEF, Guardian Stars) inside its RectTransform.
/// Everything is laid out in normalised coordinates, so it works at any size:
/// hand cards, field cards, the big preview, deck-editor thumbnails...
public class CardFace : MonoBehaviour
{
    // Template measured on a 400 x 584 card
    const float TW = 400f, TH = 584f;

    private RectTransform root;
    private Image frame, art, attr, back, shade, glow, gs1, gs2;
    private TextMeshProUGUI nameText, descText, atkText, defText, typeText, setText, badge;
    private RectTransform starRow;
    private readonly List<Image> stars = new List<Image>();
    private GameObject statsGroup;
    private bool built;

    public CardData Data { get; private set; }

    public static CardFace Create(Transform parent, CardData data, float width)
    {
        RectTransform rt = UISkin.Rect("Card_" + (data != null ? data.CleanName : "?"), parent);
        rt.sizeDelta = new Vector2(width, width * TH / TW);
        CardFace f = rt.gameObject.AddComponent<CardFace>();
        f.Show(data);
        return f;
    }

    private RectTransform Box(string n, Transform parent, float x0, float y0, float x1, float y1)
    {
        RectTransform r = UISkin.Rect(n, parent);
        UISkin.Norm(r, x0 / TW, y0 / TH, x1 / TW, y1 / TH);
        return r;
    }

    private void Build()
    {
        if (built) return;
        built = true;
        root = UISkin.Rect("Face", transform);
        UISkin.Stretch(root);
        root.SetAsLastSibling();

        glow = UISkin.Image("Glow", root, UISkin.Sprite("glow_gold", 40), Color.white);
        glow.type = Image.Type.Sliced;
        RectTransform grt = glow.rectTransform;
        grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
        grt.offsetMin = new Vector2(-22, -22); grt.offsetMax = new Vector2(22, 22);
        glow.gameObject.SetActive(false);

        frame = UISkin.Image("Frame", root, UISkin.Sprite("frame_monster"), Color.white);
        UISkin.Stretch(frame.rectTransform);

        art = UISkin.Image("Art", Box("ArtBox", root, 46, 122, 354, 430), null, Color.white);
        art.preserveAspect = false;
        UISkin.Stretch(art.rectTransform);

        nameText = UISkin.AutoText("Name", Box("NameBox", root, 32, 24, 318, 74), UISkin.CardFont, 40, UISkin.Ink, TextAlignmentOptions.MidlineLeft);
        UISkin.Stretch(nameText.rectTransform);
        nameText.textWrappingMode = TextWrappingModes.NoWrap;
        nameText.overflowMode = TextOverflowModes.Truncate;

        attr = UISkin.Image("Attribute", Box("AttrBox", root, 322, 24, 372, 74), null, Color.white);
        UISkin.Stretch(attr.rectTransform);
        attr.preserveAspect = true;

        starRow = Box("Stars", root, 36, 82, 372, 112);
        typeText = UISkin.AutoText("TypeLabel", starRow, UISkin.BoldFont, 26, UISkin.Ink, TextAlignmentOptions.MidlineRight);
        UISkin.Stretch(typeText.rectTransform);

        descText = UISkin.AutoText("Desc", Box("DescBox", root, 30, 452, 212, 558), UISkin.BodyFont, 22, UISkin.Ink, TextAlignmentOptions.TopLeft);
        UISkin.Stretch(descText.rectTransform);
        descText.fontSizeMin = 6f;
        descText.overflowMode = TextOverflowModes.Ellipsis;

        statsGroup = Box("Stats", root, 232, 452, 372, 558).gameObject;
        atkText = UISkin.AutoText("ATK", statsGroup.transform, UISkin.BoldFont, 36, UISkin.Ink, TextAlignmentOptions.MidlineLeft);
        UISkin.Norm(atkText.rectTransform, 0, 0, 1, 0.5f);
        defText = UISkin.AutoText("DEF", statsGroup.transform, UISkin.BoldFont, 36, UISkin.Ink, TextAlignmentOptions.MidlineLeft);
        UISkin.Norm(defText.rectTransform, 0, 0.5f, 1, 1);

        gs1 = UISkin.Image("GS1", Box("GS1Box", root, 52, 376, 100, 424), null, Color.white);
        UISkin.Stretch(gs1.rectTransform);
        gs2 = UISkin.Image("GS2", Box("GS2Box", root, 104, 376, 152, 424), null, Color.white);
        UISkin.Stretch(gs2.rectTransform);

        shade = UISkin.Image("Shade", root, UISkin.White, new Color(0.05f, 0.05f, 0.12f, 0.55f));
        UISkin.Stretch(shade.rectTransform);
        setText = UISkin.AutoText("SetLabel", Box("SetBox", root, 60, 230, 340, 330), UISkin.TitleFont, 60, UISkin.Gold);
        UISkin.Stretch(setText.rectTransform);
        setText.text = "SET";
        setText.outlineWidth = 0.2f;

        back = UISkin.Image("Back", root, UISkin.Sprite("card_back"), Color.white);
        UISkin.Stretch(back.rectTransform);

        badge = UISkin.AutoText("Badge", Box("BadgeBox", root, 100, 180, 300, 400), UISkin.TitleFont, 200, UISkin.Gold);
        UISkin.Stretch(badge.rectTransform);
        badge.outlineWidth = 0.25f;
        badge.outlineColor = new Color32(40, 20, 0, 255);
        badge.gameObject.SetActive(false);
    }

    // ── Public API ────────────────────────────────────────────────

    public void Show(CardData d) => Show(d, d != null ? d.atk : 0, d != null ? d.def : 0, false, false, GuardianStar.None, true);

    /// hidden = show the card back; ownFaceDown = darkened face with "SET".
    public void Show(CardData d, int atk, int def, bool hidden, bool ownFaceDown,
                     GuardianStar chosenStar, bool showBothStars)
    {
        Build();
        Data = d;
        bool showBack = hidden || d == null;
        back.gameObject.SetActive(showBack);
        if (showBack)
        {
            shade.gameObject.SetActive(false);
            setText.gameObject.SetActive(false);
            return;
        }

        frame.sprite = UISkin.FrameFor(d);
        art.sprite = UISkin.ArtFor(d);
        nameText.text = d.CleanName;
        Sprite a = UISkin.AttributeIcon(d);
        attr.sprite = a;
        attr.gameObject.SetActive(a != null);

        bool monster = d.cardType == CardType.Monster;
        statsGroup.SetActive(monster);
        RectTransform descBox = (RectTransform)descText.transform.parent;
        UISkin.Norm(descBox, 30 / TW, 452 / TH, (monster ? 212 : 370) / TW, 558 / TH);
        descText.text = d.description;

        // Stars / type label
        int lvl = monster ? Mathf.Clamp(d.starLevel, 0, 12) : 0;
        typeText.gameObject.SetActive(!monster);
        typeText.text = monster ? "" : "[" + d.TypeLine + (d.cardType == CardType.Spell ? " Card]" : " Card]");
        for (int i = stars.Count; i < lvl; i++)
        {
            Image s = UISkin.Image("Star" + i, starRow, UISkin.Sprite("level_star"), Color.white);
            s.preserveAspect = true;
            stars.Add(s);
        }
        float step = 1f / 12f;
        for (int i = 0; i < stars.Count; i++)
        {
            bool on = i < lvl;
            stars[i].gameObject.SetActive(on);
            if (!on) continue;
            RectTransform r = stars[i].rectTransform;
            r.anchorMin = new Vector2(1f - step * (i + 1), 0f);
            r.anchorMax = new Vector2(1f - step * i, 1f);
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        // ATK / DEF (green = boosted, red = weakened)
        atkText.text = $"ATK <b>{atk}</b>";
        defText.text = $"DEF <b>{def}</b>";
        atkText.color = atk > d.atk ? new Color(0.05f, 0.45f, 0.08f) : atk < d.atk ? new Color(0.6f, 0.05f, 0.05f) : UISkin.Ink;
        defText.color = def > d.def ? new Color(0.05f, 0.45f, 0.08f) : def < d.def ? new Color(0.6f, 0.05f, 0.05f) : UISkin.Ink;

        // Guardian Stars
        GuardianStar s1 = showBothStars ? d.guardianStar1 : chosenStar;
        GuardianStar s2 = showBothStars ? d.guardianStar2 : GuardianStar.None;
        SetStar(gs1, monster && GuardianStars.Enabled ? s1 : GuardianStar.None);
        SetStar(gs2, monster && GuardianStars.Enabled ? s2 : GuardianStar.None);

        shade.gameObject.SetActive(ownFaceDown);
        setText.gameObject.SetActive(ownFaceDown);
    }

    private static void SetStar(Image img, GuardianStar s)
    {
        Sprite sp = UISkin.GuardianIcon(s);
        img.sprite = sp;
        img.gameObject.SetActive(sp != null);
    }

    public void SetGlow(bool on, string sprite = "glow_gold")
    {
        Build();
        glow.gameObject.SetActive(on);
        if (on) glow.sprite = UISkin.Sprite(sprite, 40);
    }

    public void SetBadge(int number)
    {
        Build();
        badge.gameObject.SetActive(number > 0);
        badge.text = number > 0 ? number.ToString() : "";
        if (number > 0) badge.transform.parent.SetAsLastSibling();
    }

    /// Moves the drawing up/down without moving the clickable area (used for hand hover/selection).
    public void SetLift(float y)
    {
        Build();
        root.anchoredPosition = new Vector2(0f, y);
    }

    public void SetDimmed(bool dim)
    {
        Build();
        frame.color = art.color = dim ? new Color(0.45f, 0.45f, 0.45f) : Color.white;
    }
}
