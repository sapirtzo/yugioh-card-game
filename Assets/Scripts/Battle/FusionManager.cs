using System.Collections.Generic;
using UnityEngine;

/// Forbidden Memories fusion engine.
/// Cards are fused in the order they were selected:
///   (1 + 2) -> R,  (R + 3) -> R2, ...
/// When two cards can't fuse, the FIRST card is sent to the graveyard and
/// the chain continues with the second one.
/// Monster + compatible Equip = the monster gets the equip bonus.
public class FusionManager : MonoBehaviour
{
    public static FusionManager Instance;

    [Header("Specific fusions (A + B = C)")]
    public List<FusionRecipe> recipes = new List<FusionRecipe>();

    [Header("Generic type fusions (e.g. Dragon + Thunder)")]
    public List<FusionRule> rules = new List<FusionRule>();

    [Header("References")]
    public BattleField battleField;
    public HandManager handManager;
    public GameObject cardPrefab;

    void Awake()
    {
        Instance = this;

        // Merge in everything from the card database (Resources/CardDatabase)
        CardDatabase db = CardDatabase.Instance;
        if (db != null)
        {
            foreach (var r in db.recipes) if (r != null && !recipes.Contains(r)) recipes.Add(r);
            foreach (var r in db.rules) if (r != null && !rules.Contains(r)) rules.Add(r);
        }
    }

    // ── Single pair ───────────────────────────────────────────────

    /// Result of fusing a with b, or null if they don't fuse.
    public CardData FindResult(CardData a, CardData b)
    {
        if (a == null || b == null) return null;

        // 1) Specific recipes always win
        foreach (var recipe in recipes)
        {
            if (recipe == null) continue;
            if ((recipe.materialA == a && recipe.materialB == b) ||
                (recipe.materialA == b && recipe.materialB == a))
                return recipe.result;
        }

        // 2) The real Forbidden Memories fusion table
        CardDatabase db = CardDatabase.Instance;
        if (db != null)
        {
            CardData fm = db.FmFusion(a, b);
            if (fm != null) return fm;
        }

        // 3) Optional generic rules (monster + monster)
        if (!a.IsMonster || !b.IsMonster) return null;

        int threshold = Mathf.Max(a.atk, b.atk);
        CardData best = null;
        foreach (var rule in rules)
        {
            if (rule == null || !rule.Matches(a, b)) continue;
            foreach (var res in rule.results)
            {
                if (res == null || res.atk <= threshold) continue;
                if (best == null || res.atk < best.atk) best = res;
            }
        }
        return best;
    }

    // ── Chains ────────────────────────────────────────────────────

    public class ChainResult
    {
        public CardData card;              // the card that ends up being played
        public int equipBonus;             // bonus carried by the final monster
        public List<CardData> discarded = new List<CardData>();
        public List<string> log = new List<string>();
        public int fusionCount;
        public int equipCount;
    }

    /// Resolve a list of materials in order, with Forbidden Memories rules:
    ///  1. fusion table, 2. equip table (monster + compatible equip, either order),
    ///  3. failure: if exactly one card is a monster it stays and the other is lost;
    ///     otherwise the FIRST card is lost and the second carries on.
    /// `firstBonus` is the equip bonus of the first material (a monster already on the field).
    public ChainResult ResolveChain(IList<CardData> materials, int firstBonus = 0)
    {
        var res = new ChainResult();
        if (materials == null || materials.Count == 0) return res;

        CardData cur = materials[0];
        int bonus = firstBonus;

        for (int i = 1; i < materials.Count; i++)
        {
            CardData next = materials[i];
            if (next == null) continue;

            CardData fused = FindResult(cur, next);
            if (fused != null)
            {
                res.log.Add($"{cur.CleanName} + {next.CleanName} = <b>{fused.CleanName}</b>");
                cur = fused;
                bonus = 0;
                res.fusionCount++;
                continue;
            }

            if (cur.IsMonster && next.IsEquip && next.CanEquipTo(cur))
            {
                bonus += next.effectValue;
                res.equipCount++;
                res.log.Add($"{cur.CleanName} equipped with {next.CleanName} (+{next.effectValue})");
                continue;
            }
            if (cur.IsEquip && next.IsMonster && cur.CanEquipTo(next))
            {
                res.log.Add($"{next.CleanName} equipped with {cur.CleanName} (+{cur.effectValue})");
                bonus = cur.effectValue;
                res.equipCount++;
                cur = next;
                continue;
            }

            // Failure
            if (cur.IsMonster && !next.IsMonster)
            {
                res.log.Add($"{next.CleanName} had no effect on {cur.CleanName}");
                res.discarded.Add(next);
            }
            else
            {
                res.log.Add($"{cur.CleanName} + {next.CleanName}: no fusion");
                res.discarded.Add(cur);
                cur = next;
                bonus = 0;
            }
        }

        res.card = cur;
        res.equipBonus = bonus;
        return res;
    }

    /// Every fusion possible between pairs of the given cards (AI helper).
    public List<FusionOption> GetPossibleFusions(List<CardInstance> hand)
    {
        var options = new List<FusionOption>();
        for (int i = 0; i < hand.Count; i++)
            for (int j = 0; j < hand.Count; j++)
            {
                if (i == j) continue;
                CardData result = FindResult(hand[i].data, hand[j].data);
                if (result != null)
                    options.Add(new FusionOption { cardA = hand[i], cardB = hand[j], result = result });
            }
        return options;
    }
}

public struct FusionOption
{
    public CardInstance cardA;
    public CardInstance cardB;
    public CardData result;
}
