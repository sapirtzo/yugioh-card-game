using System.Collections.Generic;
using UnityEngine;

/// Character portraits (downloaded into Resources/Portraits by  YuGiOh > Download Duelist Portraits).
///   Portraits/<fmId>   a duelist        Portraits/player   the prince (you)
///   Portraits/npc_<key> story characters who never duel (Sadin, the shopkeeper...)
/// A duelist's face is only revealed once you have beaten them - except the very first
/// duelist (Simon Muran). Until then the silhouette is shown.
public static class Portraits
{
    static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

    public static Sprite Load(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        Sprite s;
        if (cache.TryGetValue(key, out s)) return s;
        s = null;
        Texture2D tex = Resources.Load<Texture2D>("Portraits/" + key);
        if (tex != null)
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        else
            s = Resources.Load<Sprite>("Portraits/" + key);
        cache[key] = s;
        return s;
    }

    /// The duelist's portrait regardless of progress.
    public static Sprite For(DuelistData d)
    {
        if (d == null) return null;
        Sprite s = d.fmId > 0 ? Load(d.fmId.ToString()) : null;
        return s != null ? s : d.portrait;
    }

    /// A face is shown once you've beaten them - or once you've beaten the duelist who comes
    /// right before them in the story (so the next opponent is "met"). The first ones
    /// (Simon Muran and Teana) are known from the start.
    public static bool Revealed(DuelistData d)
    {
        if (d == null) return false;
        if (d.isDefeated) return true;
        int id = d.fmId > 0 ? d.fmId : d.order;
        if (id <= 2) return true;
        foreach (int p in Predecessors(id))
            if (Beaten(p)) return true;
        return false;
    }

    /// Who you must have beaten before a duelist's face is known (any one of them).
    public static int[] Predecessors(int id)
    {
        switch (id)
        {
            case 3: return new[] { 2 };                     // Jono: after Teana
            case 4: return new[] { 2 };                     // Villager 1: after Teana (Jono is a separate story duel)
            case 7: return new[] { 6, 5 };                  // Villager 3 can be missed
            case 9: return new[] { 8, 7 };                  // Heishin is a duel you must lose
            case 19: return new[] { 18 };
            case 21: case 23: case 25: case 27: case 29: return new[] { 18 };  // shrine gates, any order
            case 31: return new[] { 22, 24, 26, 28, 30 };
            case 33: return new[] { 32, 31 };               // Seto 2nd can be missed
        }
        return new[] { id - 1 };
    }

    public static bool Beaten(int fmId)
    {
        CardDatabase db = CardDatabase.Instance;
        if (db == null) return false;
        DuelistData d = db.duelists.Find(x => x != null && x.fmId == fmId);
        return d != null && d.isDefeated;
    }

    /// What to show for this duelist right now (null = silhouette).
    public static Sprite Shown(DuelistData d) => Revealed(d) ? For(d) : null;

    public static Sprite Player() => Load("player");

    public static Sprite Npc(string key) => Load("npc_" + key);

    /// Puts a portrait (or the tinted silhouette) into an Image.
    public static void Apply(UnityEngine.UI.Image img, Sprite portrait, Color silhouetteTint)
    {
        if (img == null) return;
        img.sprite = portrait != null ? portrait : UISkin.Sprite("avatar");
        img.color = portrait != null ? Color.white : silhouetteTint;
        img.preserveAspect = true;
    }
}
