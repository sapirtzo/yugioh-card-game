using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// Computer opponent modelled on Forbidden Memories' own AI scripts
/// (documented from the game's decompiled bytecode):
///  * Each opponent has a "hand window": it may use its 5 cards PLUS the next
///    (window - 5) cards of its deck, swapping them into its hand (5 for villagers,
///    up to 20 for the final bosses).
///  * Hand phase: lethal burn > home terrain > (ahead) Duster / strategy A, B or C
///    by the opponent's own percentages > (behind) strong monster, fusion, removal list.
///  * Field phase: activate set magic by card-specific rules, wall monsters to
///    defense, greedy winning attacks, blind attacks on face-downs, then the rest
///    goes to defense (except a few aces).
///  * Always uses the card's first Guardian Star. Heishin, Pegasus and the final
///    bosses can see your face-down cards.
public class AIController : MonoBehaviour
{
    [Header("References")]
    public HandManager aiHand;
    public BattleField battleField;
    public FusionManager fusionManager;
    public DeckManager aiDeck;

    [Header("Timing")]
    public float thinkDelay = 1.0f;
    public float actionDelay = 0.8f;

    [Header("Personality (filled from the duelist's FM data)")]
    public int window = 5;
    public bool seesHidden;
    public int lpThreshold = 2000;
    public int depthA = 2, depthB = 2;
    public int dusterChance = 50, blindChance = 50;
    public int[] strongDist = { 40, 30, 30 };
    public int[] weakDist = { 30, 30, 40 };
    public bool restoresTerrain;
    public CardData homeTerrain;

    // FM card numbers the scripts single out
    const int Duster = 672, Raigeki = 337, DarkHole = 336, Swords = 348, Spellbinding = 349,
              ShadowSpell = 669, CrushCard = 661, StopDefense = 320, DarkPiercing = 350;
    static readonly int[] Burns = { 343, 344, 345, 346, 347 };
    static readonly int[] TypeRemoval = { 329, 653, 656, 660, 662, 663, 664 };
    static readonly int[] TrapOrder = { 686, 685, 684, 683, 682, 681, 690 };
    static readonly HashSet<int> Walls = new HashSet<int> { 72, 362, 366, 2, 40, 83, 88, 121, 156, 170, 255, 274, 277, 369, 416, 418, 449, 468, 497, 518 };
    static readonly HashSet<int> KeepPosition = new HashSet<int> { 380, 374, 67, 713, 217, 364, 1, 392 };

    private BattleManager BM => BattleManager.Instance;

    public void Configure(DuelistData d)
    {
        window = Mathf.Max(5, d.aiWindow);
        seesHidden = d.aiSeesHidden;
        lpThreshold = d.aiLpThreshold;
        depthA = d.aiDepthA; depthB = d.aiDepthB;
        dusterChance = d.aiDusterChance; blindChance = d.aiBlindAttackChance;
        if (d.aiStrongDist != null && d.aiStrongDist.Length == 3) strongDist = d.aiStrongDist;
        if (d.aiWeakDist != null && d.aiWeakDist.Length == 3) weakDist = d.aiWeakDist;
        restoresTerrain = d.aiRestoresTerrain;
        homeTerrain = d.homeTerrain;
    }

    // Kept for compatibility with older callers
    public void ApplyLevel(int level) { }

    // ── Turn ──────────────────────────────────────────────────────

    public IEnumerator TakeTurn()
    {
        yield return new WaitForSeconds(thinkDelay);
        if (BM.gameOver) yield break;

        if (!BM.HasPlayedThisTurn(false))
        {
            HandPhase();
            if (!BM.HasPlayedThisTurn(false)) LegalFallback();   // the chosen play wasn't allowed
        }
        // House rule: more cards may be played before the first attack - the computer adds
        // up to two more useful plays (another monster / fusion, a power-up, a trap).
        for (int extra = 0; extra < 2 && !BM.gameOver; extra++)
        {
            yield return new WaitForSeconds(actionDelay);
            yield return new WaitUntil(() => !BM.IsBusy);
            if (!ExtraPlay()) break;
        }
        yield return new WaitForSeconds(actionDelay);
        yield return new WaitUntil(() => !BM.IsBusy);
        if (BM.gameOver) yield break;

        yield return StartCoroutine(FieldPhase());
    }

    // ── Candidates: hand + look-ahead into the deck ───────────────

    private class Cand
    {
        public CardData data;
        public CardInstance hand;     // in hand
        public int deckIndex = -1;    // or upcoming deck card
    }

    private List<Cand> Window()
    {
        var list = new List<Cand>();
        foreach (var c in aiHand.cards) if (c != null) list.Add(new Cand { data = c.data, hand = c });
        int extra = Mathf.Max(0, window - 5);
        var upcoming = aiDeck.Peek(extra);
        for (int i = 0; i < upcoming.Count; i++) list.Add(new Cand { data = upcoming[i], deckIndex = i });
        return list;
    }

    /// Turns the chosen candidates into real hand cards (swapping deck cards in).
    private List<CardInstance> Materialize(List<Cand> chosen)
    {
        var reserved = new HashSet<CardInstance>(chosen.Where(c => c.hand != null).Select(c => c.hand));
        var result = new List<CardInstance>();
        foreach (var c in chosen)
        {
            if (c.hand != null) { result.Add(c.hand); continue; }
            CardInstance slot = aiHand.cards.FirstOrDefault(h => h != null && !reserved.Contains(h));
            if (slot == null) continue;
            CardData taken = aiDeck.SwapUpcoming(c.deckIndex, slot.data);
            if (taken == null) continue;
            bool enemy = slot.isEnemyCard;
            slot.Initialize(taken);
            slot.isEnemyCard = enemy;
            slot.Refresh();
            reserved.Add(slot);
            result.Add(slot);
        }
        return result;
    }

    // ── Evaluation helpers ────────────────────────────────────────

    private int Terrain(CardData d) => BM.FieldModifierFor(d);
    private int Power(CardData d) => d == null || !d.IsMonster ? 0 : Mathf.Max(d.atk, d.def) + Terrain(d);
    private static int Power(CardInstance m) => Mathf.Max(m.CurrentAtk, m.CurrentDef);

    private bool Visible(CardInstance m) => seesHidden || !m.isFaceDown;
    private List<CardInstance> Mine => battleField.Monsters(false);
    private List<CardInstance> Theirs => battleField.Monsters(true);
    private int TheirBest => Theirs.Where(Visible).Select(Power).DefaultIfEmpty(0).Max();
    private int MyBest => Mine.Select(Power).DefaultIfEmpty(0).Max();
    private bool PlayerHasBackRow => battleField.SpellsAndTraps(true).Count > 0;
    private static bool Roll(int percent) => Random.Range(0, 100) < percent;

    private Cand FindId(List<Cand> w, int id) => w.FirstOrDefault(c => c.data.fmId == id);

    // ── Hand phase ────────────────────────────────────────────────

    private void HandPhase()
    {
        var w = Window();
        if (w.Count == 0) return;

        // 1. Lethal burn when the player has no back row (Goblin Fan can't reflect it)
        if (!PlayerHasBackRow)
            foreach (int id in Burns)
            {
                Cand b = FindId(w, id);
                if (b != null && b.data.effectValue >= BM.playerLP) { PlayMagic(b, false); return; }
            }

        // 2. Mages and Neku restore their home terrain
        if (restoresTerrain && homeTerrain != null && BM.activeField != homeTerrain)
        {
            Cand t = w.FirstOrDefault(c => c.data == homeTerrain);
            if (t != null) { PlayMagic(t, false); return; }
        }

        // 3. Board comparison
        bool mineEmpty = Mine.Count == 0, theirsEmpty = Theirs.Count(Visible) == 0;
        bool ahead = (mineEmpty && theirsEmpty) || (!mineEmpty && MyBest > TheirBest);

        if (ahead)
        {
            if (PlayerHasBackRow)
            {
                Cand duster = FindId(w, Duster);
                if (duster != null && Roll(dusterChance)) { PlayMagic(duster, false); return; }
            }
            char strategy;
            if (BM.enemyLP < lpThreshold) strategy = 'B';
            else
            {
                int weakest = Mine.Select(Power).DefaultIfEmpty(int.MaxValue).Min();
                int[] dist = (mineEmpty || weakest >= TheirBest) ? strongDist : weakDist;
                int r = Random.Range(0, 100);
                strategy = r < dist[0] ? 'A' : r < dist[0] + dist[1] ? 'B' : 'C';
            }
            if (strategy == 'B' && StrategyB(w)) return;
            if (strategy == 'C' && StrategyC(w)) return;
            if (StrategyA(w, false)) return;
        }
        else
        {
            // Behind: a monster that can stand up to the player's best
            Cand strong = w.Where(c => c.data.IsMonster && Power(c.data) >= TheirBest)
                           .OrderByDescending(c => Power(c.data)).FirstOrDefault();
            if (strong != null) { PlayMonster(new List<Cand> { strong }, null); return; }

            if (aiDeck.CardsRemaining >= 33 && StrategyA(w, true)) return;
            if (Removal(w)) return;
            if (StrategyA(w, false)) return;
        }

        // Must play something
        Fallback(w);
    }

    /// Strategy A: the strongest single monster or fusion/equip chain from the field and window.
    private bool StrategyA(List<Cand> w, bool fusionOnly)
    {
        Plan best = BestChain(w, depthA, null);
        if (best == null) return false;
        if (fusionOnly && best.fusions == 0) return false;

        // If a monster already on the field is better, try a terrain that suits it instead
        if (!fusionOnly && Mine.Count > 0 && MyBest >= best.power)
        {
            CardInstance top = Mine.OrderByDescending(Power).First();
            Cand field = w.FirstOrDefault(c => c.data.spellEffect == SpellEffect.Field &&
                                               c.data.affectedTypes.Contains(top.data.monsterType) &&
                                               BM.activeField != c.data);
            if (field != null) { PlayMagic(field, false); return true; }
        }
        PlayMonster(best.cards, best.target);
        return true;
    }

    /// Strategy B: improve the weakest own monster with a fusion or equip.
    private bool StrategyB(List<Cand> w)
    {
        foreach (var m in Mine.OrderBy(Power))
        {
            Plan p = BestChain(w, depthB, battleField.FindZone(m));
            if (p != null && p.target != null && p.power > Power(m)) { PlayMonster(p.cards, p.target); return true; }
        }
        return false;
    }

    /// Strategy C: trap, else equip, else magic, else ritual - set on the back row.
    private bool StrategyC(List<Cand> w)
    {
        Cand c = w.FirstOrDefault(x => x.data.cardType == CardType.Trap && x.data.trapEffect != TrapEffect.None)
              ?? w.FirstOrDefault(x => x.data.IsEquip)
              ?? w.FirstOrDefault(x => x.data.cardType == CardType.Spell && !x.data.IsEquip && !x.data.IsRitual)
              ?? w.FirstOrDefault(x => x.data.IsRitual);
        if (c == null) return false;
        PlayMagic(c, true);
        return true;
    }

    /// The "behind" answer list, in the game's order.
    private bool Removal(List<Cand> w)
    {
        var theirs = Theirs.Where(Visible).ToList();
        foreach (int id in TypeRemoval)
        {
            Cand c = FindId(w, id);
            if (c != null && theirs.Any(m => c.data.affectedTypes.Contains(m.data.monsterType))) { PlayMagic(c, false); return true; }
        }
        Cand x;
        if (theirs.Count > 0 && (x = FindId(w, Spellbinding)) != null) { PlayMagic(x, false); return true; }
        if (theirs.Count > 0 && (x = FindId(w, ShadowSpell)) != null) { PlayMagic(x, false); return true; }
        if (theirs.Any(m => m.data.atk >= 1500) && (x = FindId(w, CrushCard)) != null) { PlayMagic(x, false); return true; }
        if (Theirs.Count > 0 && (x = FindId(w, Raigeki)) != null) { PlayMagic(x, false); return true; }
        foreach (int id in TrapOrder)
            if ((x = FindId(w, id)) != null) { PlayMagic(x, true); return true; }
        if (!BM.IsPinned(true) && (x = FindId(w, Swords)) != null) { PlayMagic(x, false); return true; }
        if (Mine.Count < Theirs.Count && (x = FindId(w, DarkHole)) != null) { PlayMagic(x, false); return true; }
        return false;
    }

    private void Fallback(List<Cand> w)
    {
        Cand m = w.Where(c => c.hand != null && c.data.IsMonster).OrderBy(c => Power(c.data)).FirstOrDefault();
        if (m != null) { PlayMonster(new List<Cand> { m }, null, true); return; }
        Cand any = w.FirstOrDefault(c => c.hand != null) ?? w[0];
        if (any.data.IsMonster) PlayMonster(new List<Cand> { any }, null, true);
        else PlayMagic(any, any.data.cardType == CardType.Trap || any.data.IsEquip || any.data.IsRitual);
    }

    // ── Chain search (fusions / equips) ───────────────────────────

    private class Plan
    {
        public List<Cand> cards;
        public CardZone target;
        public int power, fusions, length;
    }

    /// Searches single cards and ordered chains of up to `depth` window cards,
    /// optionally starting from a monster on the field.
    private Plan BestChain(List<Cand> w, int depth, CardZone onlyTarget)
    {
        Plan best = null;
        var targets = new List<CardZone>();
        if (onlyTarget != null) targets.Add(onlyTarget);
        else
        {
            targets.Add(null);
            foreach (var m in Mine) targets.Add(battleField.FindZone(m));
        }

        var pool = w.Where(c => c.data.IsMonster || c.data.IsEquip).ToList();
        int maxLen = Mathf.Clamp(depth, 1, 3);

        bool freeZone = battleField.FirstEmptyMonsterZone(false) != null;
        foreach (var t in targets)
        {
            // (no free zone: only a sacrifice summon can still bring a monster out)
            int startLen = t == null ? 1 : 1;
            foreach (var seq in Sequences(pool, maxLen))
            {
                if (seq.Count < startLen) continue;
                if (t == null && seq.Count >= 2 && depth < 2) continue;          // depth 1: no pure-hand fusions
                var mats = new List<CardData>();
                int bonus = 0;
                CardInstance fieldMon = t != null ? t.currentCard : null;
                if (fieldMon != null) { mats.Add(fieldMon.data); bonus = fieldMon.equipBonus; }
                mats.AddRange(seq.Select(c => c.data));
                var res = fusionManager.ResolveChain(mats, bonus);
                if (res.card == null || !res.card.IsMonster || res.discarded.Count > 0) continue;
                if (t == null && seq.Count == 1 && !seq[0].data.IsMonster) continue;
                bool singleFromHand = t == null && seq.Count == 1;
                int needTrib = singleFromHand ? BattleManager.TributesFor(seq[0].data) : 0;
                if (t == null && !freeZone && needTrib == 0) continue;     // no replacing: needs an empty zone
                if (needTrib > 0 && !TributeWorthIt(seq[0].data, needTrib)) continue;
                int power = Power(res.card) + res.equipBonus;
                if (fieldMon != null && res.fusionCount == 0 && res.equipCount == 0) continue;
                bool better = best == null || power > best.power ||
                              (power == best.power && seq.Count < best.length);
                if (better) best = new Plan { cards = seq, target = t, power = power, fusions = res.fusionCount, length = seq.Count };
            }
        }
        return best;
    }

    private static IEnumerable<List<Cand>> Sequences(List<Cand> items, int maxLen)
    {
        var stack = new List<Cand>();
        var used = new bool[items.Count];
        return Build(items, used, stack, maxLen);
    }

    private static IEnumerable<List<Cand>> Build(List<Cand> items, bool[] used, List<Cand> stack, int maxLen)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (used[i]) continue;
            used[i] = true;
            stack.Add(items[i]);
            yield return new List<Cand>(stack);
            if (stack.Count < maxLen)
                foreach (var s in Build(items, used, stack, maxLen)) yield return s;
            stack.RemoveAt(stack.Count - 1);
            used[i] = false;
        }
    }

    // ── Executing plays ───────────────────────────────────────────

    private void PlayMonster(List<Cand> cands, CardZone target, bool defensive = false)
    {
        if (!PlanLegal(cands, target, false)) return;
        var cards = Materialize(cands);
        if (cards.Count == 0) return;
        var preview = BM.PreviewPlay(false, cards, target);
        if (preview.card == null) return;
        bool single = cards.Count == 1 && target == null;
        GuardianStar star = preview.card.guardianStar1;           // the FM AI always takes the first star
        bool faceDown = single && preview.card.IsMonster;         // single monsters are set face-down
        CardPosition pos = defensive ? CardPosition.Defense : CardPosition.Attack;
        if (preview.fusionCount > 0) RuntimeUI.Log($"{BM.Opponent} fuses {cards.Count + (target != null ? 1 : 0)} cards!");
        BM.ExecutePlay(false, cards, target, pos, faceDown, star);
    }

    private void PlayMagic(Cand c, bool set)
    {
        if (!PlanLegal(new List<Cand> { c }, null, set)) return;
        var cards = Materialize(new List<Cand> { c });
        if (cards.Count == 0) return;
        BM.ExecutePlay(false, cards, null, CardPosition.Attack, set, GuardianStar.None);
    }

    /// One optional extra play. Returns true if a card was played.
    private bool ExtraPlay()
    {
        if (BM.gameOver || !BM.CanPlayFromHand(false) || aiHand.cards.Count == 0) return false;
        int before = aiHand.cards.Count;
        var w = Window();
        if (w.Count == 0) return false;

        // Another monster (or fusion) into a free zone, if it adds something to the board
        if (battleField.FirstEmptyMonsterZone(false) != null)
        {
            Plan p = BestChain(w, depthA, null);
            int weakest = Mine.Count > 0 ? Mine.Min(m => Power(m)) : 0;
            if (p != null && (Mine.Count < 3 || p.power > weakest || p.power >= TheirBest))
                PlayMonster(p.cards, p.target, p.power < TheirBest);
        }
        // Power up one of its monsters with a fusion / equip
        if (aiHand.cards.Count == before && StrategyB(w)) { }
        // Set a trap
        if (aiHand.cards.Count == before && battleField.FirstEmptySpellZone(false) != null)
        {
            Cand t = w.FirstOrDefault(x => x.hand != null && x.data.cardType == CardType.Trap && x.data.trapEffect != TrapEffect.None);
            if (t != null) PlayMagic(t, true);
        }
        return aiHand.cards.Count < before;
    }

    /// A sacrifice summon is only worth it if the new monster clearly beats what it costs.
    private bool TributeWorthIt(CardData d, int need)
    {
        var mine = Mine;
        if (mine.Count < need) return false;
        var weakest = mine.OrderBy(m => Power(m)).Take(need).ToList();
        int best = weakest.Max(m => Power(m));
        int sum = weakest.Sum(m => Power(m));
        int p = Power(d);
        return p > best + 400 && p > sum * 0.6f;
    }

    /// Checks a plan against the play rules before any deck card is swapped into the hand.
    private bool PlanLegal(List<Cand> cands, CardZone target, bool set)
    {
        var mats = new List<CardData>();
        int bonus = 0;
        CardInstance fieldMon = target != null && target.IsOccupied ? target.currentCard : null;
        if (fieldMon != null) { mats.Add(fieldMon.data); bonus = fieldMon.equipBonus; }
        foreach (var c in cands) mats.Add(c.data);
        var res = fusionManager.ResolveChain(mats, bonus);
        if (res.card == null || res.discarded.Count > 0) return false;
        if (fieldMon != null) return res.fusionCount > 0 || res.equipCount > 0;
        if (target != null && target.IsOccupied) return false;
        bool combo = cands.Count > 1;
        if (res.card.IsMonster)
        {
            int need = !combo ? BattleManager.TributesFor(res.card) : 0;
            if (need > 0) return TributeWorthIt(res.card, need);
            return battleField.FirstEmptyMonsterZone(false) != null;
        }
        bool backRow = res.card.cardType == CardType.Trap || set || (res.card.IsEquip && !combo);
        return !backRow || battleField.FirstEmptySpellZone(false) != null;
    }

    /// Last resort: any legal play with the actual hand (monster, then set card, then magic).
    private void LegalFallback()
    {
        var hand = new List<CardInstance>(aiHand.cards);
        hand.Sort((a, b) => Power(a.data).CompareTo(Power(b.data)));
        var one = new List<CardInstance> { null };
        foreach (var c in hand)
        {
            if (c == null || !c.data.IsMonster || BattleManager.TributesFor(c.data) > 0) continue;
            one[0] = c;
            if (BM.CanPlay(false, one, null, true)) { BM.ExecutePlay(false, new List<CardInstance> { c }, null, CardPosition.Defense, true, c.data.guardianStar1); return; }
        }
        foreach (var c in hand)
        {
            if (c == null || c.data.IsMonster) continue;
            one[0] = c;
            if (BM.CanPlay(false, one, null, true)) { BM.ExecutePlay(false, new List<CardInstance> { c }, null, CardPosition.Attack, true, GuardianStar.None); return; }
        }
        foreach (var c in hand)
        {
            if (c == null || c.data.IsMonster) continue;
            one[0] = c;
            if (BM.CanPlay(false, one, null, false)) { BM.ExecutePlay(false, new List<CardInstance> { c }, null, CardPosition.Attack, false, GuardianStar.None); return; }
        }
        BM.PassIfNoLegalPlay(false);
    }

    // ── Field phase ───────────────────────────────────────────────

    private IEnumerator FieldPhase()
    {
        // 1. Set magic cards, by the scripts' card-specific rules
        for (int guard = 0; guard < 6 && !BM.gameOver; guard++)
        {
            if (!ActivateOneBackRowCard()) break;
            yield return new WaitForSeconds(actionDelay);
            yield return new WaitUntil(() => !BM.IsBusy);
        }
        if (BM.gameOver) yield break;

        // 2. Wall monsters go to defense before attacking
        foreach (var m in Mine.ToList())
            if (Walls.Contains(m.data.fmId) && m.position == CardPosition.Attack && !m.hasAttackedThisTurn)
            {
                BM.ChangePosition(m);
                m.hasAttackedThisTurn = true;
            }

        // 3. Attacks - first bring defenders that can win a fight back into attack position
        //    (without this the AI ended up with a wall of defense monsters and never attacked again)
        if (BM.CanAttackThisTurn(false)) PrepareAttackers();
        if (BM.CanAttackThisTurn(false))
        {
            for (int guard = 0; guard < 6 && !BM.gameOver; guard++)
            {
                CardInstance attacker, target;
                if (!ChooseAttack(out attacker, out target)) break;
                yield return StartCoroutine(BM.AttackRoutine(attacker, target));
                yield return new WaitForSeconds(actionDelay * 0.4f);
            }
        }
        if (BM.gameOver) yield break;

        // 4. Leftover monsters go to defense if the player could beat them (the aces keep their position)
        int playerBest = Theirs.Where(Visible).Select(t => t.CurrentAtk).DefaultIfEmpty(0).Max();
        foreach (var m in Mine.ToList())
        {
            if (m.hasAttackedThisTurn || KeepPosition.Contains(m.data.fmId)) continue;
            bool safe = m.CurrentAtk > playerBest && Theirs.All(Visible);
            if (m.position == CardPosition.Attack && !safe) BM.ChangePosition(m);
            m.hasAttackedThisTurn = true;
        }
        yield return new WaitForSeconds(actionDelay * 0.5f);
    }

    /// Defense-position monsters (face-up or set) switch to attack when they have a fight worth taking.
    private void PrepareAttackers()
    {
        var theirs = Theirs;
        var visible = theirs.Where(Visible).ToList();
        bool hiddenTargets = theirs.Any(t => !Visible(t));
        foreach (var m in Mine.OrderByDescending(x => x.CurrentAtk).ToList())
        {
            if (m.position != CardPosition.Defense || m.hasAttackedThisTurn || Walls.Contains(m.data.fmId)) continue;
            if (!BM.CanChangePosition(m, false)) continue;
            int atk = m.CurrentAtk;
            bool worth = theirs.Count == 0 ||
                         visible.Any(t => atk + BattleManager.GuardianAdjust(m, t) > (t.position == CardPosition.Attack ? t.CurrentAtk : t.CurrentDef)) ||
                         (hiddenTargets && atk >= 1500 && Roll(blindChance));
            if (!worth) continue;
            BM.ChangePosition(m);
            m.Refresh();
        }
    }

    private bool ChooseAttack(out CardInstance attacker, out CardInstance target)
    {
        attacker = null; target = null;
        var attackers = Mine.Where(m => BM.CanAttackWith(m, false)).ToList();
        if (attackers.Count == 0) return false;
        var theirs = Theirs;

        // Direct attack when the player's field is empty
        if (theirs.Count == 0)
        {
            attacker = attackers.OrderByDescending(m => m.CurrentAtk).First();
            return true;
        }

        // Lethal: strongest attacker vs weakest attack-position monster
        CardInstance strongest = attackers.OrderByDescending(m => m.CurrentAtk).First();
        var visibleAtk = theirs.Where(m => Visible(m) && m.position == CardPosition.Attack).ToList();
        if (visibleAtk.Count > 0)
        {
            CardInstance weak = visibleAtk.OrderBy(m => m.CurrentAtk).First();
            int margin = strongest.CurrentAtk + BattleManager.GuardianAdjust(strongest, weak) - weak.CurrentAtk;
            if (margin >= BM.playerLP) { attacker = strongest; target = weak; return true; }
        }

        // Attack-position targets, strongest first: weakest attacker that strictly wins
        foreach (var t in visibleAtk.OrderByDescending(m => m.CurrentAtk))
        {
            CardInstance k = Killer(attackers, t, t.CurrentAtk);
            if (k != null) { attacker = k; target = t; return true; }
        }
        // Defense-position targets
        foreach (var t in theirs.Where(m => Visible(m) && m.position == CardPosition.Defense).OrderByDescending(m => m.CurrentDef))
        {
            CardInstance k = Killer(attackers, t, t.CurrentDef);
            if (k != null) { attacker = k; target = t; return true; }
        }
        // Blind attacks on face-down monsters it can't see
        var hidden = theirs.Where(m => !Visible(m)).ToList();
        if (hidden.Count > 0 && Roll(blindChance))
        {
            attacker = strongest;
            target = hidden[Random.Range(0, hidden.Count)];
            return true;
        }
        return false;
    }

    private static CardInstance Killer(List<CardInstance> attackers, CardInstance target, int stat)
    {
        return attackers.Where(a => a.CurrentAtk + BattleManager.GuardianAdjust(a, target) > stat)
                        .OrderBy(a => a.CurrentAtk).FirstOrDefault();
    }

    /// One activation from the AI's back row, following the FM field script.
    private bool ActivateOneBackRowCard()
    {
        var mine = Mine;
        var theirs = Theirs.Where(Visible).ToList();
        bool threat = TheirBest >= MyBest && Theirs.Count > 0;

        foreach (var s in battleField.SpellsAndTraps(false).ToList())
        {
            CardData d = s.data;
            if (d.cardType != CardType.Spell) continue;
            bool use = false;
            CardInstance equipTarget = null;

            switch (d.spellEffect)
            {
                case SpellEffect.DestroyEnemySpellTraps:
                    use = PlayerHasBackRow && Roll(dusterChance); break;
                case SpellEffect.DamageOpponent:
                case SpellEffect.HealSelf:
                    if (BM.enemyLP >= BM.playerLP) use = false;
                    else if (BM.enemyLP > lpThreshold || !PlayerHasBackRow) use = true;
                    else use = !Roll(dusterChance);
                    break;
                case SpellEffect.Equip:
                    equipTarget = mine.FirstOrDefault(m => d.CanEquipTo(m.data));
                    use = equipTarget != null; break;
                case SpellEffect.Ritual:
                    use = BM.CanPerformRitual(d, false); break;
                case SpellEffect.FlipEnemyMonsters:
                    use = Theirs.Count > 0 && Theirs.All(m => m.isFaceDown) && Theirs.Count > mine.Count; break;
                case SpellEffect.PreventEnemyAttacks:
                    use = !BM.IsPinned(true) && (mine.Count == 0 || TheirBest > MyBest); break;
                case SpellEffect.ForceEnemyAttackPosition:
                    use = !BM.IsPinned(false) && Theirs.Any(m => m.position == CardPosition.Defense) && mine.Count > 0; break;
                case SpellEffect.DestroyEnemyType:
                    use = threat && theirs.Any(m => d.affectedTypes.Contains(m.data.monsterType)); break;
                case SpellEffect.DestroyEnemyAtkAtLeast:
                    use = threat && theirs.Any(m => m.CurrentAtk >= d.effectValue); break;
                case SpellEffect.WeakenEnemyMonsters:
                    use = threat; break;
                case SpellEffect.DestroyAllEnemyMonsters:
                    use = threat && Theirs.Count >= mine.Count; break;
                case SpellEffect.DestroyAllMonsters:
                    use = threat && Theirs.Count > mine.Count; break;
                case SpellEffect.Field:
                    if (BM.activeField != d && mine.Count > 0)
                    {
                        CardInstance top = mine.OrderByDescending(Power).First();
                        CardInstance their = Theirs.Where(Visible).OrderByDescending(Power).FirstOrDefault();
                        bool helpsMe = d.affectedTypes.Contains(top.data.monsterType);
                        bool helpsThem = their != null && d.affectedTypes.Contains(their.data.monsterType);
                        use = (threat || restoresTerrain) && helpsMe && !helpsThem;
                    }
                    if (restoresTerrain && d == homeTerrain && BM.activeField != d) use = true;
                    break;
            }

            if (use)
            {
                BM.ActivateFromField(s, false, equipTarget);
                return true;
            }
        }
        return false;
    }
}
