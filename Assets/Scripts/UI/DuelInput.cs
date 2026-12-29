using System.Collections.Generic;
using UnityEngine;

/// The human player's controls, following Forbidden Memories' turn flow.
///
/// HAND PHASE - you must play one card (or one combination) every turn:
///   * Click one card and press PLAY, or click several in order (1, 2, 3...) and press FUSE.
///   * Pick a zone. Choosing one of YOUR monsters combines with it (fusion / equip / replace).
///   * A single monster can be face-up or face-down, attack or defence; then pick a Guardian Star.
///   * A magic card can be activated at once or set face-down to use later. Traps are set.
///
/// FIELD PHASE - after playing:
///   * Click your monster: attack (once per turn) or switch attack/defence (until it attacks).
///   * Click a set magic card in your back row to activate it.
///   * END TURN when done. (You can't attack on the duel's first turn.)
///
/// Right-click any card for its details.
public class DuelInput : MonoBehaviour
{
    public static DuelInput Instance;

    private enum Mode { Idle, ChoosingZone, ChoosingTarget, ChoosingEquipTarget, ChoosingTributes }
    private readonly List<CardInstance> tributes = new List<CardInstance>();
    private int tributesNeeded;
    private CardZone tributeZone;          // an empty zone the player pointed at (optional)
    private Mode mode = Mode.Idle;

    private readonly List<CardInstance> selected = new List<CardInstance>();
    private CardInstance attacker, equipCard;
    private bool setMode;      // placing a magic/equip face-down
    private bool busy;

    private BattleManager BM => BattleManager.Instance;
    private BattleField Field => BM.field;

    void Awake() => Instance = this;

    void Start()
    {
        if (RuntimeUI.Instance != null)
        {
            RuntimeUI.Instance.onPlay = OnPlayPressed;
            RuntimeUI.Instance.onClear = () => { ResetAll(); };
            RuntimeUI.Instance.onDirectAttack = () => { };
        }
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape) && !busy) ResetAll();
        if (BM != null && !busy) UpdateActionBar();
    }

    // One phase per turn: hand plays are allowed until your first attack; field actions any time.
    private bool MyTurn => BM != null && !BM.gameOver &&
                           (BM.currentState == GameState.PlayerMainPhase || BM.currentState == GameState.PlayerBattlePhase);
    private bool InHand => MyTurn && BM.CanPlayFromHand(true);
    private bool InField => MyTurn;
    private bool Blocked => busy || BM == null || BM.revivePanelOpen || BM.IsBusy ||
                            (RuntimeUI.Instance != null && RuntimeUI.Instance.IsPromptOpen) ||
                            (BattleBoard.Instance != null && (BattleBoard.Instance.IsAnimating || BattleBoard.Instance.ModalOpen));

    // ── Public hooks ──────────────────────────────────────────────

    public void ResetAll()
    {
        ClearTributes();
        selected.Clear();
        attacker = null;
        equipCard = null;
        setMode = false;
        mode = Mode.Idle;
        ClearHighlights();
        RefreshHand();
    }

    public void RefreshHand()
    {
        if (BM == null || BM.playerHand == null) return;
        selected.RemoveAll(c => c == null || !BM.playerHand.cards.Contains(c));
        BM.playerHand.RefreshLayout(selected, FusableWithSelection());
    }

    /// Hand cards that would fuse with (or equip onto) the current selection - shown with a blue glow.
    private List<CardInstance> FusableWithSelection()
    {
        var list = new List<CardInstance>();
        var basis = new List<CardInstance>(selected);
        if (DragDropHandler.Current != null && !basis.Contains(DragDropHandler.Current)) basis.Add(DragDropHandler.Current);
        if (basis.Count == 0 || !InHand || FusionManager.Instance == null) return list;
        FusionManager.ChainResult now = BM.PreviewPlay(true, basis, null);
        var probe = new List<CardInstance>(basis);
        probe.Add(null);
        foreach (var c in BM.playerHand.cards)
        {
            if (c == null || basis.Contains(c)) continue;
            probe[probe.Count - 1] = c;
            FusionManager.ChainResult r = BM.PreviewPlay(true, probe, null);
            if (r.fusionCount > now.fusionCount || r.equipCount > now.equipCount) list.Add(c);
        }
        return list;
    }

    /// While dragging: show what the dragged card (plus any selection) makes with the
    /// hand card or own monster under the pointer.
    public void UpdateDragPreview(CardInstance dragged, CardInstance overCard, CardZone overZone)
    {
        BattleBoard board = BattleBoard.Instance;
        if (board == null) return;
        if (dragged == null || (overCard == null && overZone == null) || !InHand) { board.HideFusionPreview(); return; }

        var mats = new List<CardInstance>(selected);
        mats.Remove(dragged);
        mats.Insert(0, dragged);
        CardZone target = null;
        Vector3 where;
        if (overCard != null)
        {
            mats.Remove(overCard);
            mats.Add(overCard);
            where = overCard.transform.position;
        }
        else
        {
            bool ownMonster = System.Array.IndexOf(Field.playerMonsterZones, overZone) >= 0;
            if (!ownMonster || !overZone.IsOccupied) { board.HideFusionPreview(); return; }
            target = overZone;
            where = overZone.transform.position;
        }

        FusionManager.ChainResult r = BM.PreviewPlay(true, mats, target);
        bool real = r.card != null && r.discarded.Count == 0 && (r.fusionCount > 0 || r.equipCount > 0);
        if (real)
        {
            int atk = r.card.atk + r.equipBonus + BM.FieldModifierFor(r.card);
            int def = r.card.def + r.equipBonus + BM.FieldModifierFor(r.card);
            board.ShowFusionPreview(where, r.card, atk, def, r.fusionCount > 0 ? "FUSION" : "EQUIP");
            board.ShowPreview(r.card);
        }
        else board.ShowFusionPreview(where, null, 0, 0, "NO FUSION");
    }

    public void OnDragStarted(CardInstance card)
    {
        if (mode == Mode.ChoosingZone) { mode = Mode.Idle; setMode = false; ClearHighlights(); }
        RefreshHand();
    }

    /// A hand card was dropped on another hand card: fuse them (dragged card first, then the target).
    public void OnCardDroppedOnCard(CardInstance dragged, CardInstance target)
    {
        if (Blocked || !InHand) { RefreshHand(); return; }
        var trial = new List<CardInstance>(selected);
        if (!trial.Contains(dragged)) trial.Add(dragged);
        if (!trial.Contains(target)) trial.Add(target);
        FusionManager.ChainResult p = BM.PreviewPlay(true, trial, null);
        if (p.card == null || p.discarded.Count > 0)
        {
            // Not a real fusion: nothing happens, both cards stay in the hand.
            Toast($"{dragged.data.CleanName} and {target.data.CleanName} can't fuse.", false);
            RefreshHand();
            return;
        }
        selected.Clear();
        selected.AddRange(trial);
        RefreshHand();
        Toast((p.fusionCount > 0 ? "Fusion: " : "Equip: ") + p.card.CleanName, true);
        OnPlayPressed();
    }

    // ── Hand ──────────────────────────────────────────────────────

    public void OnHandCardClicked(CardInstance card)
    {
        if (Blocked || card == null || card.isEnemyCard) return;
        if (!InHand) { Hint(InField ? "You can't play cards after attacking." : "Wait for your turn."); return; }

        if (mode != Mode.Idle) { mode = Mode.Idle; setMode = false; attacker = null; equipCard = null; ClearHighlights(); }
        if (selected.Contains(card)) selected.Remove(card);
        else selected.Add(card);
        RefreshHand();
    }

    public void OnCardDroppedOnZone(CardInstance card, CardZone zone)
    {
        if (Blocked || !InHand) { RefreshHand(); return; }
        if (!selected.Contains(card)) selected.Add(card);
        RefreshHand();
        FusionManager.ChainResult preview = BM.PreviewPlay(true, selected, null);
        if (preview.card == null) return;
        setMode = !preview.card.IsMonster && Field.IsSpellZone(zone);
        mode = Mode.ChoosingZone;
        OnZoneClicked(zone);
        if (mode == Mode.ChoosingZone && !busy) { mode = Mode.Idle; ClearHighlights(); RefreshHand(); }
    }

    private void OnPlayPressed()
    {
        if (Blocked || !InHand) return;
        if (selected.Count == 0) { Hint("Select a card from your hand first."); return; }

        FusionManager.ChainResult preview = BM.PreviewPlay(true, selected, null);
        CardData r = preview.card;
        if (r == null) return;
        if (preview.discarded.Count > 0)
        {
            Toast("These cards don't fuse together - pick cards that combine into a new card.", false);
            return;
        }
        bool single = selected.Count == 1;

        if (r.IsMonster)
        {
            if (BM.TributesNeeded(true, selected, null) > 0) { BeginTributes(null, null); return; }
            BeginZoneChoice(false);
            return;
        }

        if (r.cardType == CardType.Trap) { BeginZoneChoice(true); return; }

        if (!single)
        {
            // A combination that ends in a non-monster: it is used straight away
            Execute(null, CardPosition.Attack, false, GuardianStar.None);
            return;
        }

        // A single magic / equip / ritual card
        busy = true;
        if (r.IsEquip)
        {
            RuntimeUI.Instance.ShowPrompt(r.CleanName, "Equip it to one of your monsters, or set it face-down to use later.",
                new[] { "Equip to a monster", "Set face-down", "Cancel" }, i =>
                {
                    busy = false;
                    if (i == 0) BeginZoneChoice(false);
                    else if (i == 1) BeginZoneChoice(true);
                    else ResetAll();
                }, r);
        }
        else
        {
            RuntimeUI.Instance.ShowPrompt(r.CleanName, ChainText(preview),
                new[] { "Activate", "Set face-down", "Cancel" }, i =>
                {
                    busy = false;
                    if (i == 0) Execute(null, CardPosition.Attack, false, GuardianStar.None);
                    else if (i == 1) BeginZoneChoice(true);
                    else ResetAll();
                }, r);
        }
    }

    private void BeginZoneChoice(bool backRow)
    {
        setMode = backRow;
        FusionManager.ChainResult preview = BM.PreviewPlay(true, selected, null);
        List<CardZone> zones = ValidZones(preview.card, backRow);
        if (zones.Count == 0)
        {
            Toast(backRow ? "Your Magic & Trap zones are full." :
                  preview.card.IsEquip ? "None of your monsters can take this equip." :
                  "Your monster zones are full - fuse with one of your monsters instead.", false);
            return;
        }
        mode = Mode.ChoosingZone;
        ClearHighlights();
        foreach (var z in zones) z.SetHighlight(true);
        Hint(backRow ? "Choose a Magic & Trap zone." :
             preview.card.IsEquip ? "Choose the monster to equip." :
             "Choose a zone - or one of your monsters to combine with it.");
    }

    private List<CardZone> ValidZones(CardData result, bool backRow)
    {
        // Only empty zones, or one of your monsters the selection really fuses with / equips onto.
        var list = new List<CardZone>();
        if (result == null) return list;
        if (backRow)
        {
            foreach (var z in Field.playerSpellZones)
                if (z != null && !z.IsOccupied) list.Add(z);
            return list;
        }
        foreach (var z in Field.playerMonsterZones)
        {
            if (z == null) continue;
            if (z.IsOccupied ? BM.CanPlay(true, selected, z, false)
                             : result.IsMonster && BM.CanPlay(true, selected, z, false)) list.Add(z);
        }
        return list;
    }

    // ── Zones ─────────────────────────────────────────────────────

    public void OnZoneClicked(CardZone zone)
    {
        if (Blocked || zone == null) return;

        if (mode == Mode.ChoosingZone) { ChooseZone(zone); return; }
        if (mode == Mode.ChoosingEquipTarget) { ChooseEquipTarget(zone); return; }
        if (mode == Mode.ChoosingTributes) { ToggleTribute(zone); return; }

        bool own = Field.IsPlayerZone(zone);
        // Cards selected in the hand + click on your side = play them there (or fuse onto that monster)
        if (InHand && selected.Count > 0 && own && mode == Mode.Idle)
        {
            OnCardDroppedOnZone(selected[0], zone);
            return;
        }
        if (InField)
        {
            if (mode == Mode.ChoosingTarget)
            {
                if (!own && Field.IsMonsterZone(zone) && zone.IsOccupied) { Attack(zone.currentCard); return; }
                ResetAll();
                return;
            }
            if (own && Field.IsMonsterZone(zone) && zone.IsOccupied) { ShowMonsterActions(zone.currentCard); return; }
            if (own && Field.IsSpellZone(zone) && zone.IsOccupied) { ShowBackRowActions(zone.currentCard); return; }
        }
        else if (InHand && own && zone.IsOccupied)
            Hint("Play a card from your hand first.");
    }

    private void ChooseZone(CardZone zone)
    {
        // A Level 5+ monster on its own needs sacrifices - pointing at one of your monsters picks it as one
        if (!setMode && BM.TributesNeeded(true, selected, null) > 0)
        {
            bool ownMonster = Field.IsPlayerZone(zone) && Field.IsMonsterZone(zone);
            bool fuses = ownMonster && zone.IsOccupied && BM.CanPlay(true, selected, zone, false);
            if (!fuses)
            {
                if (!ownMonster) { Toast("Monsters go in your monster zones.", false); return; }
                BeginTributes(zone.IsOccupied ? null : zone, zone.IsOccupied ? zone.currentCard : null);
                return;
            }
        }
        FusionManager.ChainResult hand = BM.PreviewPlay(true, selected, null);
        if (hand.card == null || !ValidZones(hand.card, setMode).Contains(zone))
        {
            string why = BM.PlayProblem(true, selected, zone, setMode);
            Toast(why ?? "You can't play it there.", false);
            return;
        }

        if (setMode) { Execute(zone, CardPosition.Attack, true, GuardianStar.None); return; }

        FusionManager.ChainResult full = BM.PreviewPlay(true, selected, zone);
        CardData final = full.card;
        bool combination = selected.Count > 1 || zone.IsOccupied;

        if (!final.IsMonster) { Execute(zone, CardPosition.Attack, false, GuardianStar.None); return; }

        busy = true;
        int atk = final.atk + full.equipBonus, def = final.def + full.equipBonus;
        string body = ChainText(full) + (string.IsNullOrEmpty(ChainText(full)) ? "" : "\n") + $"ATK {atk} / DEF {def}";
        string[] options = combination
            ? new[] { "ATTACK position", "DEFENSE position", "Cancel" }
            : new[] { "Face-up  ATTACK", "Face-up  DEFENSE", "Face-down  ATTACK", "Face-down  DEFENSE", "Cancel" };
        RuntimeUI.Instance.ShowPrompt(final.CleanName, body, options, choice =>
        {
            if (choice == options.Length - 1) { busy = false; ResetAll(); return; }
            CardPosition pos = (choice % 2 == 0) ? CardPosition.Attack : CardPosition.Defense;
            bool faceDown = !combination && choice >= 2;
            AskGuardianStar(final, star => { busy = false; Execute(zone, pos, faceDown, star); });
        }, final);
    }

    /// The Guardian Star isn't asked for: the card's first star is used (like the computer does).
    private void AskGuardianStar(CardData card, System.Action<GuardianStar> done)
    {
        done(card != null ? card.guardianStar1 : GuardianStar.None);
    }

    private void Execute(CardZone zone, CardPosition pos, bool faceDown, GuardianStar star, List<CardInstance> sacrifice = null)
    {
        var cards = new List<CardInstance>(selected);
        var trib = sacrifice != null ? new List<CardInstance>(sacrifice) : null;
        ClearTributes();
        ClearHighlights();
        mode = Mode.Idle;
        setMode = false;
        selected.Clear();
        if (!BM.ExecutePlay(true, cards, zone, pos, faceDown, star, trib))
        {
            // Not allowed - keep the cards selected so the player can try something else.
            selected.AddRange(cards);
        }
        RefreshHand();
    }

    // ── Sacrifices ────────────────────────────────────────────────

    private void BeginTributes(CardZone emptyZone, CardInstance first)
    {
        FusionManager.ChainResult p = BM.PreviewPlay(true, selected, null);
        if (p.card == null) return;
        string why = BM.PlayProblem(true, selected, null, false);
        if (why != null) { Toast(why, false); return; }
        ClearTributes();
        tributesNeeded = BM.TributesNeeded(true, selected, null);
        tributeZone = emptyZone;
        mode = Mode.ChoosingTributes;
        ClearHighlights();
        foreach (var z in Field.playerMonsterZones) if (z != null && z.IsOccupied) z.SetHighlight(true);
        Toast($"{p.card.CleanName} (Level {p.card.starLevel}): choose {tributesNeeded} monster{(tributesNeeded > 1 ? "s" : "")} to sacrifice", true);
        if (first != null) ToggleTribute(Field.FindZone(first));
    }

    private void ToggleTribute(CardZone zone)
    {
        if (zone == null || !Field.IsPlayerZone(zone) || !Field.IsMonsterZone(zone))
        {
            if (zone != null && Field.IsPlayerZone(zone) && Field.IsMonsterZone(zone) == false) Hint("Pick monsters on your field.");
            return;
        }
        if (!zone.IsOccupied) { tributeZone = zone; Hint("The monster will go here. Now pick the sacrifices."); return; }
        CardInstance m = zone.currentCard;
        CardDisplay d = m.GetComponent<CardDisplay>();
        if (tributes.Contains(m)) { tributes.Remove(m); if (d != null) d.Face.SetGlow(false); }
        else { tributes.Add(m); if (d != null) d.Face.SetGlow(true, "glow_red"); }
        if (tributes.Count >= tributesNeeded) AskSacrificePosition();
        else Hint($"Sacrifice {tributesNeeded - tributes.Count} more monster{(tributesNeeded - tributes.Count > 1 ? "s" : "")} (Esc to cancel).");
    }

    private void AskSacrificePosition()
    {
        FusionManager.ChainResult p = BM.PreviewPlay(true, selected, null);
        CardData final = p.card;
        if (final == null) { ResetAll(); return; }
        var sac = new List<CardInstance>(tributes);
        CardZone zone = tributeZone != null && !tributeZone.IsOccupied ? tributeZone : null;
        busy = true;
        var names = new List<string>();
        foreach (var t in sac) names.Add(t.data.CleanName);
        string body = $"Sacrifice: {string.Join(", ", names)}\nATK {final.atk} / DEF {final.def}";
        string[] options = { "Face-up  ATTACK", "Face-up  DEFENSE", "Face-down  ATTACK", "Face-down  DEFENSE", "Cancel" };
        RuntimeUI.Instance.ShowPrompt(final.CleanName, body, options, choice =>
        {
            busy = false;
            if (choice == options.Length - 1) { ResetAll(); return; }
            CardPosition pos = (choice % 2 == 0) ? CardPosition.Attack : CardPosition.Defense;
            bool faceDown = choice >= 2;
            Execute(zone, pos, faceDown, final.guardianStar1, sac);
        }, final);
    }

    private void ClearTributes()
    {
        foreach (var t in tributes)
            if (t != null) { CardDisplay d = t.GetComponent<CardDisplay>(); if (d != null) d.Face.SetGlow(false); }
        tributes.Clear();
        tributesNeeded = 0;
        tributeZone = null;
    }

    // ── Field phase ───────────────────────────────────────────────

    private void ShowMonsterActions(CardInstance m)
    {
        var options = new List<string>();
        var actions = new List<System.Action>();

        if (m.hasAttackedThisTurn)
        {
            if (BM.CanChangePosition(m, true))
            {
                options.Add("Switch to DEFENSE");
                actions.Add(() => BM.ChangePosition(m));
            }
            else options.Add("(already attacked this turn)");
        }
        else
        {
            if (m.position == CardPosition.Attack)
            {
                options.Add("ATTACK");
                actions.Add(() => BeginAttack(m));
            }
            options.Add(m.position == CardPosition.Attack ? "Switch to DEFENSE" : "Switch to ATTACK");
            actions.Add(() => BM.ChangePosition(m));
        }
        if (m.hasAttackedThisTurn && actions.Count < options.Count) actions.Add(null);
        options.Add("Close");
        actions.Add(null);

        busy = true;
        RuntimeUI.Instance.ShowPrompt(m.data.CleanName, CardInfo(m), options, i =>
        {
            busy = false;
            actions[i]?.Invoke();
        }, m.data);
    }

    private void BeginAttack(CardInstance m)
    {
        if (!BM.CanAttackThisTurn(true))
        {
            Hint(BM.FirstTurnLock ? "You can't attack on the first turn of the duel." :
                 BM.IsPinned(true) ? "Swords of Revealing Light stops your attacks." : "You can't attack now.");
            return;
        }
        if (!BM.CanAttackWith(m, true)) { Hint("This monster can't attack."); return; }

        if (Field.Monsters(false).Count == 0)
        {
            // No monsters on the opponent's field: a direct attack
            ResetAll();
            BM.StartCoroutine(BM.AttackRoutine(m, null));
            return;
        }
        ClearHighlights();
        attacker = m;
        mode = Mode.ChoosingTarget;
        Field.FindZone(m)?.SetHighlight(true);
        foreach (var z in Field.enemyMonsterZones) if (z.IsOccupied) z.SetHighlight(true);
        Hint("Choose the monster to attack.");
    }

    private void Attack(CardInstance target)
    {
        CardInstance a = attacker;
        ResetAll();
        if (a != null) BM.StartCoroutine(BM.AttackRoutine(a, target));
    }

    private void ShowBackRowActions(CardInstance c)
    {
        busy = true;
        CardData d = c.data;
        if (d.cardType == CardType.Trap)
        {
            RuntimeUI.Instance.ShowPrompt(d.CleanName, "Traps activate by themselves when the opponent triggers them.",
                new[] { "Close" }, _ => busy = false, d);
            return;
        }
        RuntimeUI.Instance.ShowPrompt(d.CleanName, d.IsEquip ? "Equip this card to one of your monsters?" : "Activate this card now?",
            new[] { d.IsEquip ? "Equip..." : "Activate", "Close" }, i =>
            {
                busy = false;
                if (i != 0) return;
                if (d.IsEquip)
                {
                    // only monsters this equip card works on
                    var targets = Field.Monsters(true).FindAll(m => d.CanEquipTo(m.data));
                    if (targets.Count == 0) { Toast($"None of your monsters can use {d.CleanName}.", false); return; }
                    equipCard = c;
                    mode = Mode.ChoosingEquipTarget;
                    ClearHighlights();
                    foreach (var z in Field.playerMonsterZones)
                        if (z.IsOccupied && d.CanEquipTo(z.currentCard.data)) z.SetHighlight(true);
                    Hint("Choose the monster to equip.");
                }
                else BM.ActivateFromField(c, true, null);
            }, d);
    }

    private void ChooseEquipTarget(CardZone zone)
    {
        if (!Field.IsPlayerZone(zone) || !Field.IsMonsterZone(zone) || !zone.IsOccupied) { ResetAll(); return; }
        CardInstance target = zone.currentCard, eq = equipCard;
        if (eq == null) { ResetAll(); return; }
        if (!eq.data.CanEquipTo(target.data))
        {
            // wrong type: nothing happens, the card stays where it is - pick another monster or Esc
            Toast($"{eq.data.CleanName} can't be equipped to {target.data.CleanName}.", false);
            return;
        }
        ResetAll();
        BM.ActivateFromField(eq, true, target);
    }

    // ── Right-click: card details ─────────────────────────────────

    public void OnCardRightClicked(CardInstance card)
    {
        if (Blocked || card == null || card.data == null) return;
        bool hidden = card.isEnemyCard && (card.inHand || card.isFaceDown);
        busy = true;
        RuntimeUI.Instance.ShowPrompt(hidden ? "Face-down card" : card.data.CleanName,
            hidden ? "You can't see this card." : CardInfo(card),
            new[] { "Close" }, _ => busy = false, hidden ? null : card.data);
    }

    private static string CardInfo(CardInstance c)
    {
        CardData d = c.data;
        string s;
        if (d.IsMonster)
        {
            s = $"{d.TypeLine}  ·  Lv {d.starLevel}\nATK {c.CurrentAtk} / DEF {c.CurrentDef}";
            if (c.equipBonus != 0) s += $"  (equips {(c.equipBonus > 0 ? "+" : "")}{c.equipBonus})";
            if (c.levelPenalty != 0) s += $"  (-{c.levelPenalty})";
            if (GuardianStars.Enabled && !c.inHand && c.guardianStar != GuardianStar.None)
                s += $"\nGuardian Star: {GuardianStars.Symbol(c.guardianStar)}";
            if (!c.inHand) s += $"   ·   {c.position}{(c.isFaceDown ? ", face-down" : "")}";
        }
        else s = d.TypeLine + " card";
        if (!string.IsNullOrEmpty(d.description)) s += "\n<size=85%><color=#C8C8D0>" + d.description + "</color></size>";
        return s;
    }

    // ── Helpers ───────────────────────────────────────────────────

    private static string ChainText(FusionManager.ChainResult r)
    {
        return r.log.Count == 0 ? "" : string.Join("\n", r.log);
    }

    private void ClearHighlights()
    {
        if (BM == null || Field == null) return;
        foreach (var arr in new[] { Field.playerMonsterZones, Field.playerSpellZones, Field.enemyMonsterZones, Field.enemySpellZones })
            foreach (var z in arr) if (z != null) z.SetHighlight(false);
    }

    private string hint = "";
    private float hintUntil;

    private void Toast(string msg, bool good)
    {
        if (BattleBoard.Instance != null) BattleBoard.Instance.Toast(msg, good ? UISkin.Gold : new Color(1f, 0.55f, 0.45f));
        else Hint(msg);
    }

    private void Hint(string msg)
    {
        hint = msg;
        hintUntil = Time.time + 3f;
    }

    private void UpdateActionBar()
    {
        RuntimeUI ui = RuntimeUI.Instance;
        if (ui == null) return;
        string info = Time.time < hintUntil ? hint : "";
        CardData pv = null; int pAtk = 0, pDef = 0; string pText = "";

        if (InHand && (selected.Count > 0 || mode == Mode.Idle || mode == Mode.ChoosingZone))
        {
            if (selected.Count > 0)
            {
                FusionManager.ChainResult p = BM.PreviewPlay(true, selected, null);
                if (p.card != null)
                {
                    pv = p.card;
                    pAtk = p.card.atk + p.equipBonus + BM.FieldModifierFor(p.card);
                    pDef = p.card.def + p.equipBonus + BM.FieldModifierFor(p.card);
                    pText = (selected.Count > 1 ? (p.fusionCount > 0 ? "<color=#F2CC73><b>FUSION</b></color>\n" :
                                                   p.equipCount > 0 ? "<color=#7CFF8A><b>EQUIP</b></color>\n" :
                                                   "<color=#FF8A80>No fusion</color>\n") : "") +
                            $"<b>{p.card.CleanName}</b>\n" +
                            (p.card.IsMonster ? $"ATK {pAtk} / DEF {pDef}" : p.card.TypeLine) +
                            (p.discarded.Count > 0 ? "\n<size=85%><color=#FF8A80>Can't fuse - choose other cards</color></size>" : "");
                }
                if (string.IsNullOrEmpty(info))
                    info = mode == Mode.ChoosingZone ? "Choose a zone on the field" :
                           selected.Count == 1 ? "PLAY it, or click more cards to fuse" : "FUSE them in this order";
            }
            else if (string.IsNullOrEmpty(info))
                info = "Play cards from your hand (click in order to fuse),\nattack with your monsters, then END TURN.\n<size=85%>No more cards can be played after an attack.</size>";
            bool playable = selected.Count > 0 && mode != Mode.ChoosingZone &&
                            BM.PreviewPlay(true, selected, null).discarded.Count == 0;
            ui.SetActionBar(info, playable, selected.Count > 0, false,
                            selected.Count > 1 ? "Fuse!" : "Play");
        }
        else if (InField)
        {
            if (string.IsNullOrEmpty(info))
            {
                if (mode == Mode.ChoosingTarget && attacker != null) info = $"{attacker.data.CleanName}:\nchoose a target";
                else if (mode == Mode.ChoosingEquipTarget) info = "Choose the monster to equip";
                else if (BM.FirstTurnLock) info = "First turn: no attacks.\nPress END TURN.";
                else info = "Click your monsters to attack\nor change position, then END TURN.";
            }
            if (attacker != null) { pv = attacker.data; pAtk = attacker.CurrentAtk; pDef = attacker.CurrentDef; pText = $"<b>Attacker</b>\n{attacker.data.CleanName}\nATK {pAtk}"; }
            ui.SetActionBar(info, false, mode != Mode.Idle, false);
        }
        else if (BM.currentState == GameState.EnemyTurn)
            ui.SetActionBar(string.IsNullOrEmpty(info) ? $"{BM.Opponent} is thinking..." : info, false, false, false);
        else ui.SetActionBar(info, false, false, false);

        ui.SetPreview(pv, pAtk, pDef, pText);
    }
}
