using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// Runs a duel with the rules of Yu-Gi-Oh! Forbidden Memories (as documented
/// from the game's decompiled code):
///  * 8000 LP each. 40-card decks. The player always moves first.
///  * Each turn: draw until you hold 5 cards (can't draw = you lose),
///    then you MUST play exactly one card or one combination,
///    then the field phase: attack, change positions, activate set magic; End Turn.
///  * The player cannot attack on the very first turn of the duel.
///  * No summoning sickness: a monster played this turn may attack.
///  * A monster attacks once per turn; once it attacked it can't change position.
///  * Holding all 5 Exodia pieces in your hand wins the duel.
///  * Some duels start on the opponent's home terrain.
public class BattleManager : MonoBehaviour
{
    public static BattleManager Instance;

    [Header("Life Points")]
    public int playerLP = 8000;
    public int enemyLP = 8000;
    public int maxLP = 8000;
    public int turnNumber = 0;

    public GameState _currentState;
    public BattleField field;
    public DeckManager playerDeck;
    public HandManager playerHand;
    public AIController enemyAI;
    public static DuelistData PendingDuelist;

    public bool revivePanelOpen = false;

    [Header("Rules")]
    public int deckSize = 40;
    [Tooltip("Original FM: the player (who always goes first) cannot attack on turn 1.")]
    public bool allowAttackOnFirstTurn = false;
    [Tooltip("Max ATK of random cards used to top up a custom deck to 40.")]
    public int enemyFillMaxAtk = 2000;
    public float drawDelay = 0.12f;

    // FM card numbers used by the rules
    public const int ExodiaFirst = 17, ExodiaLast = 21;
    public const int FakeTrapId = 690, ReverseTrapId = 689;

    // ── Runtime state ─────────────────────────────────────────────
    public bool gameOver { get; private set; }
    public string gameOverReason = "";
    public CardData activeField;
    private readonly bool[] playedThisTurn = new bool[2];      // [0]=player [1]=enemy
    private readonly int[] attackBlockTurns = new int[2];      // Swords of Revealing Light
    private bool firstTurnLock = true;                         // set at duel start, cleared when turn 1 ends
    private bool playerWon;
    private int resultAdjustment;                              // +2 LP win, -40 deck-out win, +40 Exodia
    private int attacksRunning;

    /// The ten counters Forbidden Memories scores the duel rank from.
    public class DuelStats
    {
        public int turns, effectiveAttacks, defensiveWins, faceDownPlays, pureMagic,
                   traps, fusions, equips;
    }
    public readonly DuelStats stats = new DuelStats();

    public GameState currentState
    {
        get => _currentState;
        set
        {
            _currentState = value;
            PhaseButtonUI ui = FindFirstObjectByType<PhaseButtonUI>();
            if (ui != null) ui.Refresh();
        }
    }

    private static int Side(bool isPlayer) => isPlayer ? 0 : 1;
    public bool HasPlayedThisTurn(bool isPlayer) => playedThisTurn[Side(isPlayer)];
    private readonly bool[] attackedThisTurn = new bool[2];
    /// House rule: any number of cards can be played each turn until that side's first attack.
    public bool CanPlayFromHand(bool isPlayer) => !attackedThisTurn[Side(isPlayer)];
    public bool HasAttackedThisTurn(bool isPlayer) => attackedThisTurn[Side(isPlayer)];
    public bool IsPlayerTurn => currentState == GameState.PlayerMainPhase ||
                                currentState == GameState.PlayerBattlePhase ||
                                currentState == GameState.PlayerDrawPhase;
    public bool IsBusy => attacksRunning > 0 || (BattleBoard.Instance != null && BattleBoard.Instance.IsAnimating);
    public bool FirstTurnLock => firstTurnLock;
    private BattleBoard Board => BattleBoard.Instance;
    public string Opponent => Pvp ? PvpSession.RemoteName : PendingDuelist != null ? PendingDuelist.DisplayName : "Opponent";

    // ── Online duel ("Duel a Friend") ─────────────────────────────
    public static bool Pvp => GameFlow.CurrentMode == GameFlow.Mode.Pvp && PvpSession.Active;
    /// The host moves first; in single player you always do.
    private bool localGoesFirst = true;
    public int LP(bool isPlayer) => isPlayer ? playerLP : enemyLP;
    public HandManager Hand(bool isPlayer) => isPlayer ? playerHand : enemyAI.aiHand;
    public DeckManager Deck(bool isPlayer) => isPlayer ? playerDeck : enemyAI.aiDeck;

    // ── Lifecycle ─────────────────────────────────────────────────

    void Awake()
    {
        Instance = this;
        if (GetComponent<BattleBoard>() == null) gameObject.AddComponent<BattleBoard>();
        if (GetComponent<DuelInput>() == null) gameObject.AddComponent<DuelInput>();
        if (GetComponent<RuntimeUI>() == null) gameObject.AddComponent<RuntimeUI>();
    }

    void Start()
    {
        WorldManager.EnsureExists();
        PendingDuelist = WorldManager.PendingDuelist != null ? WorldManager.PendingDuelist : GameFlow.Opponent;
        if (Pvp)
        {
            PendingDuelist = null;
            localGoesFirst = PvpSession.IsHost;
            PvpSession.OnDisconnectedEvent += OnFriendLeft;
        }
        else if (PendingDuelist == null) PendingDuelist = GameFlow.PickQuickOpponent();
        if (PendingDuelist != null && enemyAI != null) enemyAI.Configure(PendingDuelist);
        if (PendingDuelist != null && PendingDuelist.homeTerrain != null) activeField = PendingDuelist.homeTerrain;
        deckSize = CardDatabase.StandardDeckSize;
        // Hand limit: 5 cards. Each turn you only draw back up to 5, so skipping plays never lets it grow.
        if (playerHand != null) playerHand.maxHandSize = 5;
        if (enemyAI != null && enemyAI.aiHand != null) enemyAI.aiHand.maxHandSize = 5;
        SetupDecks();
        StartCoroutine(DelayedStart());
    }

    private void SetupDecks()
    {
        CardDatabase db = CardDatabase.Instance;
        if (Pvp)
        {
            // Same decks and the same shuffle on both computers: host deck uses seed+1, guest deck seed+2
            int mine = PvpSession.Seed + (PvpSession.IsHost ? 1 : 2), theirs = PvpSession.Seed + (PvpSession.IsHost ? 2 : 1);
            playerDeck.SetDeck(PvpSession.ToCards(PvpSession.LocalDeck), mine);
            enemyAI.aiDeck.SetDeck(PvpSession.ToCards(PvpSession.RemoteDeck), theirs);
            return;
        }

        List<CardData> pList = null;
        if (WorldManager.Instance != null && WorldManager.Instance.activeDeck.Count > 0)
            pList = WorldManager.Instance.activeDeck;
        else if (db != null)
            pList = db.BuildStarterDeck();
        else if (playerDeck != null)
            pList = playerDeck.deckData;
        if (pList == null) pList = new List<CardData>();

        int starterAtk = db != null ? db.starterMaxAtk : 1400;
        if (playerDeck != null)
            playerDeck.SetDeck(pList.Count < deckSize ? CardDatabase.FillDeck(pList, deckSize, starterAtk) : pList);

        if (enemyAI != null && enemyAI.aiDeck != null)
        {
            List<CardData> eList = PendingDuelist != null ? PendingDuelist.BuildDeck(deckSize) : enemyAI.aiDeck.deckData;
            enemyAI.aiDeck.SetDeck(eList.Count < deckSize ? CardDatabase.FillDeck(eList, deckSize, enemyFillMaxAtk) : eList);
        }
    }

    IEnumerator DelayedStart()
    {
        yield return null;
        yield return null;
        RuntimeUI.Log($"Duel vs <b>{Opponent}</b>!");
        if (activeField != null) RuntimeUI.Log($"The duel takes place on <b>{activeField.CleanName}</b>.");
        if (Board != null && PendingDuelist != null)
            yield return StartCoroutine(Board.Dialogue(PendingDuelist, PendingDuelist.greetingLine));
        StartCoroutine(GameLoop());
    }

    IEnumerator GameLoop()
    {
        if (!localGoesFirst)
        {
            // Online guest: the host's turn comes first
            turnNumber++;
            yield return StartCoroutine(EnemyTurn());
            firstTurnLock = false;
        }
        while (!gameOver)
        {
            turnNumber++;
            yield return StartCoroutine(PlayerTurn());
            if (gameOver) break;
            if (localGoesFirst) firstTurnLock = false;

            turnNumber++;
            yield return StartCoroutine(EnemyTurn());
        }
        yield return StartCoroutine(EndGame());
    }

    // ── Turns ─────────────────────────────────────────────────────

    IEnumerator PlayerTurn()
    {
        currentState = GameState.PlayerDrawPhase;
        if (Board != null) yield return StartCoroutine(Board.TurnBanner("YOUR TURN", UISkin.PlayerBlue));
        stats.turns++;
        BeginTurn(true);
        yield return StartCoroutine(DrawToFull(true));
        if (gameOver) yield break;

        // One phase: play as many cards as you like, change positions, activate set cards and
        // attack - after the first attack no more cards can be played. End Turn at any time.
        currentState = GameState.PlayerMainPhase;
        yield return new WaitUntil(() => gameOver || currentState == GameState.PlayerEndPhase);
        yield return new WaitUntil(() => !IsBusy);
        if (Pvp && !gameOver) PvpSession.Send(new PvpSession.Msg { t = "end", hash = StateHash() });
        DuelInput.Instance?.ResetAll();
        yield return new WaitForSeconds(0.2f);
    }

    IEnumerator EnemyTurn()
    {
        currentState = GameState.EnemyTurn;
        if (Board != null) yield return StartCoroutine(Board.TurnBanner(Opponent.ToUpperInvariant() + "'S TURN", UISkin.EnemyRed));
        BeginTurn(false);
        yield return StartCoroutine(DrawToFull(false));
        if (gameOver) yield break;

        if (Pvp) yield return StartCoroutine(RemoteTurn());
        else if (enemyAI != null) yield return StartCoroutine(enemyAI.TakeTurn());
        yield return new WaitUntil(() => !IsBusy);
        yield return new WaitForSeconds(0.3f);
    }

    private void BeginTurn(bool isPlayer)
    {
        playedThisTurn[Side(isPlayer)] = false;
        attackedThisTurn[Side(isPlayer)] = false;
        // Swords of Revealing Light: the pinned side's counter ticks at its draw phase
        if (attackBlockTurns[Side(isPlayer)] > 0) attackBlockTurns[Side(isPlayer)]--;
        // FM clears every card's "used this turn" flag at each draw phase
        foreach (bool side in new[] { true, false })
            foreach (var m in field.Monsters(side)) { m.hasAttackedThisTurn = false; m.positionChangedThisTurn = false; m.switchedAfterAttack = false; m.Refresh(); }
    }

    /// Draw until the hand has 5 cards. If the deck is empty, that player loses.
    public IEnumerator DrawToFull(bool isPlayer)
    {
        HandManager hand = Hand(isPlayer);
        DeckManager deck = Deck(isPlayer);

        while (hand.MissingCards > 0 && !gameOver)
        {
            if (deck.CardsRemaining == 0)
            {
                SetGameOver(!isPlayer, isPlayer ? "VICTORY BY ATTRITION - your deck ran out of cards!"
                                                : $"VICTORY BY ATTRITION - {Opponent}'s deck ran out of cards!", -40);
                yield break;
            }
            hand.DrawCard(deck);
            if (isPlayer) DuelInput.Instance?.RefreshHand();
            yield return new WaitForSeconds(drawDelay);
        }
        CheckExodia(isPlayer);
    }

    private void CheckExodia(bool isPlayer)
    {
        if (gameOver) return;
        var hand = Hand(isPlayer).cards;
        for (int id = ExodiaFirst; id <= ExodiaLast; id++)
            if (!hand.Exists(c => c != null && c.data.fmId == id)) return;
        if (!isPlayer) foreach (var c in hand) { c.isEnemyCard = false; c.Refresh(); }   // reveal the pieces
        if (Board != null) Board.Toast("EXODIA THE FORBIDDEN ONE!", UISkin.Gold);
        SetGameOver(isPlayer, isPlayer ? "SUMMON EXODIA - you assembled the Forbidden One!"
                                       : $"SUMMON EXODIA - {Opponent} assembled the Forbidden One!", 40);
    }

    // ── Playing cards (player and AI) ─────────────────────────────

    public FusionManager.ChainResult PreviewPlay(bool isPlayer, IList<CardInstance> handCards, CardZone target)
    {
        var mats = new List<CardData>();
        int firstBonus = 0;
        CardInstance fieldCard = FieldMaterial(isPlayer, target);
        if (fieldCard != null)
        {
            mats.Add(fieldCard.data);
            firstBonus = fieldCard.equipBonus;
        }
        foreach (var c in handCards) if (c != null) mats.Add(c.data);
        return FusionManager.Instance.ResolveChain(mats, firstBonus);
    }

    private CardInstance FieldMaterial(bool isPlayer, CardZone target)
    {
        if (target == null || !target.IsOccupied) return null;
        if (System.Array.IndexOf(field.MonsterZones(isPlayer), target) < 0) return null;
        return target.currentCard;
    }

    /// Why a play is not allowed (null = legal). House rules on top of Forbidden Memories:
    ///  * a combination must really fuse / equip - cards that don't combine can't be played together,
    ///    so nothing is ever lost or sent to the graveyard by a fusion attempt;
    ///  * a card can't be put on an occupied zone (no replacing), except a hand card that fuses with
    ///    or equips onto your own monster there;
    ///  * a monster needs a free monster zone, a set card needs a free Magic & Trap zone.
    // ── Sacrifices (tributes) ─────────────────────────────────────
    // A single monster from the hand (face-up or face-down) needs monsters from your own field:
    //   Level 1-4: none · 5-6: one · 7-9: two · 10+: three.  Fusions / equips are free.

    public static int TributesFor(CardData d)
    {
        if (d == null || !d.IsMonster) return 0;
        int lv = d.starLevel;
        if (lv >= 10) return 3;
        if (lv >= 7) return 2;
        if (lv >= 5) return 1;
        return 0;
    }

    public int TributesNeeded(bool isPlayer, IList<CardInstance> handCards, CardZone target)
    {
        if (handCards == null || handCards.Count != 1 || handCards[0] == null) return 0;
        if (FieldMaterial(isPlayer, target) != null) return 0;              // fusing / equipping onto a monster
        return TributesFor(handCards[0].data);
    }

    /// The weakest monsters of that side (what the computer sacrifices).
    public List<CardInstance> AutoTributes(bool isPlayer, int need)
    {
        var mons = field.Monsters(isPlayer);
        mons.Sort((a, b) => Mathf.Max(a.CurrentAtk, a.CurrentDef).CompareTo(Mathf.Max(b.CurrentAtk, b.CurrentDef)));
        return mons.GetRange(0, Mathf.Min(need, mons.Count));
    }

    public string PlayProblem(bool isPlayer, IList<CardInstance> handCards, CardZone target, bool faceDown)
    {
        if (handCards == null || handCards.Count == 0) return "Select a card first.";
        if (FusionManager.Instance == null) return "No fusion manager.";
        CardInstance fieldMat = FieldMaterial(isPlayer, target);
        FusionManager.ChainResult chain = PreviewPlay(isPlayer, handCards, target);
        if (chain.card == null) return "Nothing to play.";
        if (chain.discarded.Count > 0)
            return fieldMat != null ? $"{handCards[0].data.CleanName} can't fuse with {fieldMat.data.CleanName}."
                                    : "These cards don't fuse together.";
        if (fieldMat != null && chain.fusionCount == 0 && chain.equipCount == 0) return "That zone is already taken.";

        bool ownMonsterZone = target != null && System.Array.IndexOf(field.MonsterZones(isPlayer), target) >= 0;
        bool ownSpellZone = target != null && System.Array.IndexOf(field.SpellZones(isPlayer), target) >= 0;
        if (target != null && !ownMonsterZone && !ownSpellZone) return "You can only play on your own side of the field.";
        if (target != null && target.IsOccupied && fieldMat == null) return "That zone is already taken.";

        CardData final = chain.card;
        bool combination = handCards.Count > 1 || fieldMat != null;
        if (final.IsMonster)
        {
            if (fieldMat != null) return null;
            if (ownSpellZone) return "Monsters go in the monster zones.";
            int need = TributesNeeded(isPlayer, handCards, target);
            if (need > 0)
            {
                int have = field.Monsters(isPlayer).Count;
                if (have < need)
                    return $"{final.CleanName} (Level {final.starLevel}) needs {need} monster{(need > 1 ? "s" : "")} on your field to sacrifice - you have {have}.";
                return null;                                                 // the sacrifice frees a zone
            }
            if (target == null && field.FirstEmptyMonsterZone(isPlayer) == null) return "Your monster zones are full.";
            return null;
        }
        bool toBackRow = final.cardType == CardType.Trap || faceDown || (final.IsEquip && !combination);
        if (toBackRow)
        {
            if (ownMonsterZone) return "Set it in a Magic & Trap zone.";
            if (target == null && field.FirstEmptySpellZone(isPlayer) == null) return "Your Magic & Trap zones are full.";
        }
        return null;
    }

    public bool CanPlay(bool isPlayer, IList<CardInstance> handCards, CardZone target, bool faceDown) =>
        PlayProblem(isPlayer, handCards, target, faceDown) == null;

    /// Is there any legal play for this hand? (If not, the hand phase is skipped.)
    public bool HasLegalPlay(bool isPlayer)
    {
        List<CardInstance> h = Hand(isPlayer).cards;
        var one = new List<CardInstance> { null };
        var two = new List<CardInstance> { null, null };
        foreach (var c in h)
        {
            if (c == null) continue;
            one[0] = c;
            if (CanPlay(isPlayer, one, null, false) || CanPlay(isPlayer, one, null, true)) return true;
            foreach (var z in field.MonsterZones(isPlayer))
                if (z != null && z.IsOccupied && CanPlay(isPlayer, one, z, false)) return true;
            foreach (var d in h)
            {
                if (d == null || d == c) continue;
                two[0] = c; two[1] = d;
                if (CanPlay(isPlayer, two, null, false)) return true;
            }
        }
        return false;
    }

    /// Skip the hand phase when nothing can legally be played.
    public bool PassIfNoLegalPlay(bool isPlayer)
    {
        if (HasPlayedThisTurn(isPlayer) || HasLegalPlay(isPlayer)) return false;
        playedThisTurn[Side(isPlayer)] = true;
        string msg = isPlayer ? "You have no card you can play - the hand phase is skipped."
                              : $"{Opponent} has no card it can play.";
        RuntimeUI.Log(msg);
        if (isPlayer && Board != null) Board.Toast("No legal play - hand phase skipped", UISkin.Gold);
        return true;
    }

    /// Perform the turn's play. `faceDown` = face-down monster, or SET a magic card
    /// instead of activating it. Returns false if nothing happened.
    public bool ExecutePlay(bool isPlayer, List<CardInstance> handCards, CardZone target,
                            CardPosition pos, bool faceDown, GuardianStar star, List<CardInstance> tributes = null)
    {
        if (gameOver || handCards == null || handCards.Count == 0) return false;
        if (!CanPlayFromHand(isPlayer))
        {
            if (isPlayer && Board != null) Board.Toast("You can't play cards after attacking.", new Color(1f, 0.55f, 0.45f));
            return false;
        }
        string problem = PlayProblem(isPlayer, handCards, target, faceDown);
        if (problem != null)
        {
            if (isPlayer && Board != null) Board.Toast(problem, new Color(1f, 0.55f, 0.45f));
            return false;
        }

        HandManager hand = Hand(isPlayer);
        CardInstance fieldMat = FieldMaterial(isPlayer, target);
        FusionManager.ChainResult chain = PreviewPlay(isPlayer, handCards, target);
        if (chain.card == null) return false;

        // Sacrifices
        int needTrib = TributesNeeded(isPlayer, handCards, target);
        var trib = new List<CardInstance>();
        if (needTrib > 0)
        {
            if (tributes == null && !isPlayer) tributes = AutoTributes(false, needTrib);
            var mine = field.Monsters(isPlayer);
            if (tributes != null)
                foreach (var t in tributes)
                    if (t != null && mine.Contains(t) && !trib.Contains(t) && trib.Count < needTrib) trib.Add(t);
            if (trib.Count < needTrib)
            {
                if (isPlayer && Board != null) Board.Toast($"Choose {needTrib} monster{(needTrib > 1 ? "s" : "")} to sacrifice.", new Color(1f, 0.55f, 0.45f));
                return false;
            }
        }
        PvpSession.Msg netPlay = null;
        if (isPlayer && Pvp)
        {
            var idx = new List<int>();
            foreach (var c in handCards) idx.Add(hand.cards.IndexOf(c));
            int zk = 0, zi = -1;
            if (target != null)
            {
                zi = System.Array.IndexOf(field.MonsterZones(true), target);
                if (zi >= 0) zk = 1;
                else { zi = System.Array.IndexOf(field.SpellZones(true), target); if (zi >= 0) zk = 2; }
            }
            var tz = new List<int>();
            foreach (var t in trib) tz.Add(System.Array.IndexOf(field.MonsterZones(true), field.FindZone(t)));
            netPlay = new PvpSession.Msg { t = "play", hand = idx.ToArray(), zk = zk, zi = zi,
                                           pos = pos == CardPosition.Defense ? 1 : 0, fd = faceDown, trib = tz.ToArray() };
        }

        bool combination = handCards.Count > 1 || fieldMat != null;
        if (combination) faceDown = false;          // fusion/equip results are always face-up

        playedThisTurn[Side(isPlayer)] = true;
        string who = isPlayer ? "You" : Opponent;
        if (isPlayer)
        {
            if (fieldMat == null) stats.fusions += chain.fusionCount;
            stats.equips += chain.equipCount;
            if (!combination && faceDown) stats.faceDownPlays++;
        }
        foreach (var line in chain.log) RuntimeUI.Log(line);

        // Reverse Trap: an equip power-up turns into a power-down
        int bonus = chain.equipBonus;
        if (chain.equipCount > 0 && bonus > 0 && TryPassiveTrapById(!isPlayer, ReverseTrapId))
        {
            bonus = (fieldMat != null ? fieldMat.equipBonus : 0) - (bonus - (fieldMat != null ? fieldMat.equipBonus : 0));
            RuntimeUI.Log("Reverse Trap turned the power-up into a power-down!");
        }

        // Sacrifice: the chosen monsters go to the graveyard and free their zone
        if (trib.Count > 0)
        {
            CardZone freed = field.FindZone(trib[0]);
            var names = new List<string>();
            foreach (var t in trib) { names.Add(t.data.CleanName); field.SendToGraveyard(t, isPlayer); }
            RuntimeUI.Log($"{(isPlayer ? "You" : Opponent)} sacrificed {string.Join(" and ", names)}.");
            if (target == null || target.IsOccupied) target = freed;
        }

        // Remember the materials for the fusion animation
        var materialData = new List<CardData>();
        if (fieldMat != null) materialData.Add(fieldMat.data);
        foreach (var c in handCards) if (c != null) materialData.Add(c.data);

        // Consume the materials
        int penalty = fieldMat != null ? fieldMat.levelPenalty : 0;
        if (fieldMat != null)
        {
            target.RemoveCard();
            Destroy(fieldMat.gameObject);
        }
        foreach (var c in handCards)
        {
            hand.RemoveCard(c);
            Destroy(c.gameObject);
        }
        // Fusion materials simply vanish (they are never sent to the graveyard).

        CardData final = chain.card;
        switch (final.cardType)
        {
            case CardType.Monster:
            {
                CardZone zone = MonsterZoneFor(isPlayer, target);
                if (zone == null) break;                                                  // can't happen: PlayProblem checked it
                CardInstance inst = SpawnCard(final, isPlayer);
                inst.equipBonus = bonus;
                if (chain.fusionCount == 0) inst.levelPenalty = penalty;
                inst.guardianStar = star != GuardianStar.None ? star : final.guardianStar1;
                zone.PlaceCard(inst);
                inst.isFaceDown = faceDown;
                inst.GetComponent<CardPositionToggle>().Apply(pos);
                inst.Refresh();
                RuntimeUI.Log(faceDown && !isPlayer
                    ? $"{who} set a monster face-down."
                    : $"{who} played <b>{final.CleanName}</b> ({pos}{(faceDown ? ", face-down" : "")}).");
                if (chain.fusionCount > 0 && Board != null)
                    StartCoroutine(Board.FusionReveal(final, inst.CurrentAtk, inst.CurrentDef, materialData, inst));
                break;
            }

            case CardType.Trap:
                SetBackRow(isPlayer, final, target, who);
                break;

            default: // Magic / Equip / Ritual
                if (faceDown || final.IsEquip)
                {
                    if (final.IsEquip && combination)
                    {
                        RuntimeUI.Log($"{final.CleanName} had nothing to equip and was lost.");
                        field.AddToGraveyard(final, isPlayer);
                    }
                    else SetBackRow(isPlayer, final, target, who);
                }
                else
                {
                    UseMagic(final, isPlayer, null);
                    field.AddToGraveyard(final, isPlayer);
                }
                break;
        }

        if (isPlayer) DuelInput.Instance?.RefreshHand();
        field.RefreshAllCards();
        if (netPlay != null) PvpSession.Send(netPlay);
        CheckGameOver();
        return true;
    }

    private CardZone MonsterZoneFor(bool isPlayer, CardZone target)
    {
        CardZone[] zones = field.MonsterZones(isPlayer);
        // target is either empty, or held the field material that was just consumed
        if (target != null && System.Array.IndexOf(zones, target) >= 0 && !target.IsOccupied) return target;
        return field.FirstEmptyMonsterZone(isPlayer);   // no replacing: null when the field is full
    }

    private void SetBackRow(bool isPlayer, CardData card, CardZone target, string who)
    {
        CardZone[] zones = field.SpellZones(isPlayer);
        CardZone zone = target != null && System.Array.IndexOf(zones, target) >= 0 && !target.IsOccupied
            ? target : field.FirstEmptySpellZone(isPlayer);
        if (zone == null) return;                       // no replacing - PlayProblem prevents this
        CardInstance inst = SpawnCard(card, isPlayer);
        zone.PlaceCard(inst);
        inst.PlaceFaceDown();
        RuntimeUI.Log($"{who} set a card face-down.");
    }

    public CardInstance SpawnCard(CardData data, bool isPlayer)
    {
        GameObject prefab = FusionManager.Instance != null && FusionManager.Instance.cardPrefab != null
            ? FusionManager.Instance.cardPrefab : playerHand.cardPrefab;
        GameObject go = Instantiate(prefab);
        CardInstance inst = go.GetComponent<CardInstance>();
        inst.isEnemyCard = !isPlayer;
        inst.Initialize(data);
        inst.inHand = false;
        return inst;
    }

    // ── Activating a set magic card from the field ────────────────

    public bool CanActivateFromField(CardInstance c, bool isPlayer)
    {
        return c != null && !gameOver && c.data.cardType == CardType.Spell &&
               System.Array.IndexOf(field.SpellZones(isPlayer), field.FindZone(c)) >= 0;
    }

    /// Activates a magic/equip/ritual sitting in the back row. Equips need a target monster.
    public void ActivateFromField(CardInstance spell, bool isPlayer, CardInstance equipTarget)
    {
        if (!CanActivateFromField(spell, isPlayer)) return;
        CardData d = spell.data;
        // An equip card needs a monster of the right type - otherwise it isn't used at all
        if (d.IsEquip && (equipTarget == null || !d.CanEquipTo(equipTarget.data))) return;
        if (isPlayer && Pvp)
            PvpSession.Send(new PvpSession.Msg { t = "act",
                s = System.Array.IndexOf(field.SpellZones(true), field.FindZone(spell)),
                e = equipTarget != null ? System.Array.IndexOf(field.MonsterZones(true), field.FindZone(equipTarget)) : -1 });
        CardZone z = field.FindZone(spell);
        if (z != null) z.RemoveCard();
        spell.FlipFaceUp();
        if (Board != null) Board.AnimateDestroy(spell); else Destroy(spell.gameObject);

        if (d.IsEquip)
        {
            if (equipTarget != null && d.CanEquipTo(equipTarget.data))
            {
                int b = d.effectValue;
                if (TryPassiveTrapById(!isPlayer, ReverseTrapId)) { b = -b; RuntimeUI.Log("Reverse Trap turned the power-up into a power-down!"); }
                equipTarget.equipBonus += b;
                equipTarget.Refresh();
                if (isPlayer) stats.equips++;
                RuntimeUI.Log($"{equipTarget.data.CleanName} equipped with <b>{d.CleanName}</b> ({(b > 0 ? "+" : "")}{b}).");
            }
            else RuntimeUI.Log($"{d.CleanName} could not be equipped and was lost.");
        }
        else UseMagic(d, isPlayer, null);

        field.AddToGraveyard(d, isPlayer);
        field.RefreshAllCards();
        CheckGameOver();
    }

    // ── Magic effects ─────────────────────────────────────────────

    private void UseMagic(CardData spell, bool isPlayer, CardInstance unused)
    {
        string who = isPlayer ? "You" : Opponent;
        if (isPlayer && spell.cardType == CardType.Spell && !spell.IsEquip && !spell.IsRitual) stats.pureMagic++;
        RuntimeUI.Log($"{who} activated <b>{spell.CleanName}</b>!");
        if (Board != null) Board.Toast(spell.CleanName.ToUpperInvariant(), new Color(0.5f, 1f, 0.85f));
        ActivateSpell(spell, isPlayer);
    }

    public void ActivateSpell(CardData spell, bool isPlayer)
    {
        bool opp = !isPlayer;
        switch (spell.spellEffect)
        {
            case SpellEffect.ReviveMonster:
                if (Pvp)
                {
                    // Online: you pick the monster; your choice is sent to your friend's game
                    if (isPlayer) PvpRevivePick();          // the friend's choice arrives as a "rev" message
                }
                else if (isPlayer && ReviveManager.Instance != null) ReviveManager.Instance.OpenRevivePanel();
                else AutoRevive(isPlayer);
                break;

            case SpellEffect.DamageOpponent:
                if (TryPassiveTrap(opp, TrapEffect.ReflectBurn)) DealDamage(isPlayer, Mathf.Max(0, spell.effectValue));
                else DealDamage(opp, Mathf.Max(0, spell.effectValue));
                break;

            case SpellEffect.HealSelf:
                if (TryPassiveTrap(opp, TrapEffect.ReverseHeal)) DealDamage(isPlayer, spell.effectValue);
                else
                {
                    if (isPlayer) playerLP = Mathf.Min(maxLP, playerLP + spell.effectValue);
                    else enemyLP = Mathf.Min(maxLP, enemyLP + spell.effectValue);
                    RuntimeUI.Log($"{(isPlayer ? "You" : Opponent)} recovered {spell.effectValue} LP.");
                }
                break;

            case SpellEffect.DestroyAllEnemyMonsters:      // Raigeki
                foreach (var m in field.Monsters(opp)) field.SendToGraveyard(m, opp);
                break;

            case SpellEffect.DestroyAllMonsters:           // Dark Hole
                foreach (var m in field.Monsters(true)) field.SendToGraveyard(m, true);
                foreach (var m in field.Monsters(false)) field.SendToGraveyard(m, false);
                break;

            case SpellEffect.DestroyEnemySpellTraps:       // Harpie's Feather Duster
                foreach (var s in field.SpellsAndTraps(opp)) field.SendToGraveyard(s, opp);
                break;

            case SpellEffect.DestroyEnemyType:
                foreach (var m in field.Monsters(opp))
                    if (spell.affectedTypes.Contains(m.data.monsterType)) field.SendToGraveyard(m, opp);
                break;

            case SpellEffect.DestroyEnemyAtkAtLeast:       // Crush Card
                foreach (var m in field.Monsters(opp))
                    if (m.CurrentAtk >= spell.effectValue) field.SendToGraveyard(m, opp);
                break;

            case SpellEffect.WeakenEnemyMonsters:          // Spellbinding Circle / Shadow Spell
                foreach (var m in field.Monsters(opp)) { m.levelPenalty += spell.effectValue; m.Refresh(); }
                RuntimeUI.Log($"Opposing monsters lose {spell.effectValue} ATK/DEF.");
                break;

            case SpellEffect.ForceEnemyAttackPosition:     // Stop Defense: one defending monster
                foreach (var m in field.Monsters(opp))
                    if (m.position == CardPosition.Defense)
                    {
                        m.FlipFaceUp();
                        m.GetComponent<CardPositionToggle>().SetAttack();
                        RuntimeUI.Log($"{m.data.CleanName} was forced into attack position.");
                        break;
                    }
                break;

            case SpellEffect.Field:
                activeField = spell;
                RuntimeUI.Log($"The field became <b>{spell.CleanName}</b>.");
                break;

            case SpellEffect.PreventEnemyAttacks:          // Swords: count 4, ticks at their draw -> 3 turns
                attackBlockTurns[Side(opp)] = (spell.effectValue > 0 ? spell.effectValue : 3) + 1;
                foreach (var m in field.Monsters(opp)) m.FlipFaceUp();
                RuntimeUI.Log($"{(opp ? "You" : Opponent)} can't attack for 3 turns.");
                break;

            case SpellEffect.FlipEnemyMonsters:            // Dark-piercing Light
                foreach (var m in field.Monsters(opp)) m.FlipFaceUp();
                break;

            case SpellEffect.Ritual:
                PerformRitual(spell, isPlayer);
                break;

            default:
                if (spell.fmId == 655)                     // Cursebreaker
                {
                    foreach (var m in field.Monsters(isPlayer)) { m.levelPenalty = 0; m.Refresh(); }
                    RuntimeUI.Log("Level reductions on your monsters were cancelled.");
                }
                else RuntimeUI.Log("Nothing happened.");
                break;
        }
        field.RefreshAllCards();
        UIManager.Instance?.RefreshLP();
    }

    /// FM rituals: the three required monsters must be on your field (face-down is fine).
    public bool CanPerformRitual(CardData ritual, bool isPlayer)
    {
        if (ritual == null || ritual.ritualResult == null || ritual.ritualMaterials.Count == 0) return false;
        var mine = field.Monsters(isPlayer);
        var used = new List<CardInstance>();
        foreach (var mat in ritual.ritualMaterials)
        {
            CardInstance found = mine.Find(m => m.data == mat && !used.Contains(m));
            if (found == null) return false;
            used.Add(found);
        }
        return true;
    }

    private void PerformRitual(CardData ritual, bool isPlayer)
    {
        if (!CanPerformRitual(ritual, isPlayer))
        {
            RuntimeUI.Log(ritual.ritualMaterials.Count > 0
                ? $"The ritual failed - it needs {string.Join(", ", ritual.ritualMaterials.ConvertAll(x => x.CleanName))}."
                : "The ritual failed.");
            return;
        }
        var mine = field.Monsters(isPlayer);
        var used = new List<CardInstance>();
        foreach (var mat in ritual.ritualMaterials) used.Add(mine.Find(m => m.data == mat && !used.Contains(m)));
        CardZone zone = field.FindZone(used[0]);
        foreach (var m in used) field.SendToGraveyard(m, isPlayer);
        CardInstance inst = SpawnCard(ritual.ritualResult, isPlayer);
        zone.PlaceCard(inst);
        inst.GetComponent<CardPositionToggle>().SetAttack();
        RuntimeUI.Log($"<b>{ritual.ritualResult.CleanName}</b> was summoned by ritual!");
        if (Board != null) StartCoroutine(Board.FusionReveal(ritual.ritualResult, inst.CurrentAtk, inst.CurrentDef, null, inst));
    }

    /// Online Monster Reborn: choose a monster from your graveyard (same picker as the rest of the game).
    private void PvpRevivePick()
    {
        var grave = field.Graveyard(true);
        var monsters = grave.FindAll(c => c != null && c.IsMonster);
        if (monsters.Count == 0 || field.FirstEmptyMonsterZone(true) == null || Board == null)
        {
            RuntimeUI.Log("Monster Reborn had no effect.");
            PvpSession.Send(new PvpSession.Msg { t = "rev", a = -1 });
            return;
        }
        Board.PickCard("MONSTER REBORN", "Choose a monster from your graveyard to revive", monsters, c =>
        {
            int index = field.Graveyard(true).IndexOf(c);
            ReviveFromGraveyard(true, index);
            PvpSession.Send(new PvpSession.Msg { t = "rev", a = index });
        }, "NONE");
    }

    /// Brings the graveyard card at `index` back in attack position (both computers use the same index).
    private void ReviveFromGraveyard(bool isPlayer, int index)
    {
        var grave = field.Graveyard(isPlayer);
        CardZone zone = field.FirstEmptyMonsterZone(isPlayer);
        if (index < 0 || index >= grave.Count || zone == null) { RuntimeUI.Log("Monster Reborn had no effect."); return; }
        CardData c = grave[index];
        field.RemoveFromGraveyard(c, isPlayer);
        CardInstance inst = SpawnCard(c, isPlayer);
        zone.PlaceCard(inst);
        inst.GetComponent<CardPositionToggle>().SetAttack();
        inst.Refresh();
        RuntimeUI.Log($"{c.CleanName} was revived!");
        field.RefreshAllCards();
    }

    private void AutoRevive(bool isPlayer)
    {
        CardZone zone = field.FirstEmptyMonsterZone(isPlayer);
        CardData best = null;
        foreach (var c in field.Graveyard(isPlayer))
            if (c != null && c.IsMonster && (best == null || c.atk > best.atk)) best = c;
        if (zone == null || best == null) { RuntimeUI.Log("Monster Reborn had no effect."); return; }
        field.RemoveFromGraveyard(best, isPlayer);
        CardInstance inst = SpawnCard(best, isPlayer);
        zone.PlaceCard(inst);
        inst.GetComponent<CardPositionToggle>().SetAttack();
        RuntimeUI.Log($"{best.CleanName} was revived!");
    }

    /// Terrain bonus (+/-500 by monster type) of the current field.
    public int FieldModifierFor(CardData d)
    {
        if (activeField == null || d == null || !d.IsMonster) return 0;
        int v = activeField.effectValue != 0 ? activeField.effectValue : 500;
        if (activeField.affectedTypes != null && activeField.affectedTypes.Contains(d.monsterType)) return v;
        if (activeField.weakenedTypes != null && activeField.weakenedTypes.Contains(d.monsterType)) return -v;
        return 0;
    }

    // ── Positions ─────────────────────────────────────────────────

    /// Positions can be toggled freely until the monster attacks; after attacking it may
    /// still switch to DEFENSE (but not back to attack that turn).
    public bool CanChangePosition(CardInstance m, bool isPlayer)
    {
        return m != null && (!m.hasAttackedThisTurn || (m.position == CardPosition.Attack && !m.switchedAfterAttack)) &&
               System.Array.IndexOf(field.MonsterZones(isPlayer), field.FindZone(m)) >= 0;
    }

    public void ChangePosition(CardInstance m)
    {
        if (m != null && m.IsPlayerOwned && Pvp)
            PvpSession.Send(new PvpSession.Msg { t = "pos", a = System.Array.IndexOf(field.MonsterZones(true), field.FindZone(m)) });
        if (m.hasAttackedThisTurn) m.switchedAfterAttack = true;
        var toggle = m.GetComponent<CardPositionToggle>();
        if (m.position == CardPosition.Attack) toggle.SetDefense(); else toggle.SetAttack();
        m.Refresh();
    }

    // ── Combat ────────────────────────────────────────────────────

    public bool CanAttackThisTurn(bool isPlayer)
    {
        if (gameOver) return false;
        if (isPlayer == localGoesFirst && firstTurnLock && !allowAttackOnFirstTurn) return false;
        return attackBlockTurns[Side(isPlayer)] <= 0;
    }

    public bool CanAttackWith(CardInstance m, bool isPlayer)
    {
        return m != null && CanAttackThisTurn(isPlayer) && !m.hasAttackedThisTurn &&
               m.position == CardPosition.Attack &&
               System.Array.IndexOf(field.MonsterZones(isPlayer), field.FindZone(m)) >= 0;
    }

    public int AttackBlockTurns(bool isPlayer) => Mathf.Max(0, attackBlockTurns[Side(isPlayer)] - (IsPlayerTurn == isPlayer ? 0 : 1));
    public bool IsPinned(bool isPlayer) => attackBlockTurns[Side(isPlayer)] > 0;

    /// +500 / -500 / 0 for the attacker's chosen Guardian Star against the defender's.
    public static int GuardianAdjust(CardInstance a, CardInstance d)
    {
        if (!GuardianStars.Enabled || a == null || d == null) return 0;
        if (GuardianStars.HasAdvantage(a.guardianStar, d.guardianStar)) return GuardianStars.Bonus;
        if (GuardianStars.HasAdvantage(d.guardianStar, a.guardianStar)) return -GuardianStars.Bonus;
        return 0;
    }

    /// Animated attack. defender == null means a direct attack.
    public IEnumerator AttackRoutine(CardInstance attacker, CardInstance defender)
    {
        if (attacker == null || gameOver) yield break;
        if (attacker.IsPlayerOwned && Pvp)
            PvpSession.Send(new PvpSession.Msg { t = "atk",
                a = System.Array.IndexOf(field.MonsterZones(true), field.FindZone(attacker)),
                d = defender != null ? System.Array.IndexOf(field.MonsterZones(false), field.FindZone(defender)) : -1 });
        attacksRunning++;
        attacker.hasAttackedThisTurn = true;
        attackedThisTurn[Side(attacker.IsPlayerOwned)] = true;      // no more cards from the hand this turn
        attacker.FlipFaceUp();
        if (Board != null)
        {
            Vector3 target = defender != null ? defender.transform.position : Board.SidePanelWorld(!attacker.IsPlayerOwned);
            yield return StartCoroutine(Board.AnimateAttack(attacker, target));
        }
        if (defender != null && field.FindZone(defender) != null) ResolveAttack(attacker, defender);
        else if (defender == null) DirectAttack(attacker);
        if (attacker != null) attacker.Refresh();
        yield return new WaitForSeconds(0.25f);
        attacksRunning--;
    }

    public void ResolveAttack(CardInstance attacker, CardInstance defender)
    {
        if (attacker == null || defender == null || gameOver) return;
        bool attackerIsPlayer = attacker.IsPlayerOwned;
        bool defenderIsPlayer = defender.IsPlayerOwned;
        attacker.hasAttackedThisTurn = true;

        if (TryActivateTrap(attacker, defenderIsPlayer)) { CheckGameOver(); return; }

        if (defender.isFaceDown)
        {
            defender.FlipFaceUp();
            RuntimeUI.Log($"The face-down monster was <b>{defender.data.CleanName}</b>!");
        }

        // Forbidden Memories: the monster whose Guardian Star beats the other's gets +500 for this fight.
        int adj = GuardianAdjust(attacker, defender);
        bool defenderInDefense = defender.position == CardPosition.Defense;
        int atkBase = attacker.CurrentAtk;
        int defBase = defenderInDefense ? defender.CurrentDef : defender.CurrentAtk;
        int atk = Mathf.Min(9999, atkBase + Mathf.Max(0, adj));
        int defStat = Mathf.Min(9999, defBase + Mathf.Max(0, -adj));
        int margin = atk - defStat;

        string starA = GuardianStars.Symbol(attacker.guardianStar), starD = GuardianStars.Symbol(defender.guardianStar);
        if (adj > 0) RuntimeUI.Log($"Guardian Star: {starA} beats {starD} - {attacker.data.CleanName} gets +500.");
        else if (adj < 0) RuntimeUI.Log($"Guardian Star: {starD} beats {starA} - {defender.data.CleanName} gets +500.");
        RuntimeUI.Log($"{attacker.data.CleanName} (ATK {atk}{(adj > 0 ? $" = {atkBase}+500" : "")}) attacks " +
                      $"{defender.data.CleanName} ({(defenderInDefense ? "DEF" : "ATK")} {defStat}{(adj < 0 ? $" = {defBase}+500" : "")})");
        ShowBattleSummary(attacker, defender, atk, defStat, defenderInDefense, adj);

        if (defenderInDefense)
        {
            if (margin > 0)
            {
                RuntimeUI.Log($"{defender.data.CleanName} was destroyed.");
                field.SendToGraveyard(defender, defenderIsPlayer);
            }
            else if (margin < 0)
            {
                RuntimeUI.Log("The attack was repelled!");
                DealDamage(attackerIsPlayer, -margin);
                if (defenderIsPlayer) stats.defensiveWins++;
            }
            else
            {
                RuntimeUI.Log("Nothing happens.");
                if (defenderIsPlayer) stats.defensiveWins++;
            }
        }
        else
        {
            if (margin > 0)
            {
                DealDamage(defenderIsPlayer, margin);
                field.SendToGraveyard(defender, defenderIsPlayer);
                if (attackerIsPlayer) stats.effectiveAttacks++;
            }
            else if (margin < 0)
            {
                DealDamage(attackerIsPlayer, -margin);
                field.SendToGraveyard(attacker, attackerIsPlayer);
                if (defenderIsPlayer) stats.defensiveWins++;
            }
            else
            {
                RuntimeUI.Log("Equal strength - both monsters are destroyed.");
                field.SendToGraveyard(attacker, attackerIsPlayer);
                field.SendToGraveyard(defender, defenderIsPlayer);
            }
        }
        CheckGameOver();
    }

    /// Big, clear result of a fight (both numbers, star bonus and the damage) in the middle of the screen.
    private void ShowBattleSummary(CardInstance a, CardInstance d, int atk, int def, bool defense, int adj)
    {
        if (Board == null) return;
        int margin = atk - def;
        string left = $"{a.data.CleanName}  ATK {atk}" + (adj > 0 ? " (star +500)" : "");
        string right = $"{(defense ? "DEF" : "ATK")} {def}" + (adj < 0 ? " (star +500)" : "") + $"  {d.data.CleanName}";
        string attackerSide = a.IsPlayerOwned ? "You" : Opponent;
        string defenderSide = d.IsPlayerOwned ? "You" : Opponent;
        string result;
        if (defense)
            result = margin > 0 ? $"{d.data.CleanName} destroyed (defense position: no damage)" :
                     margin < 0 ? $"Repelled! {attackerSide} take{(a.IsPlayerOwned ? "" : "s")} {-margin} damage" : "Equal - nothing happens";
        else
            result = margin > 0 ? $"{d.data.CleanName} destroyed - {defenderSide} take{(d.IsPlayerOwned ? "" : "s")} {margin} damage" :
                     margin < 0 ? $"{a.data.CleanName} destroyed - {attackerSide} take{(a.IsPlayerOwned ? "" : "s")} {-margin} damage" :
                                  "Equal - both monsters are destroyed";
        bool goodForPlayer = a.IsPlayerOwned ? margin > 0 : margin < 0;
        Board.BattleResult($"{left}   vs   {right}", result, goodForPlayer);
    }

    public void DirectAttack(CardInstance attacker)
    {
        if (attacker == null || gameOver) return;
        bool attackerIsPlayer = attacker.IsPlayerOwned;
        attacker.hasAttackedThisTurn = true;

        if (TryActivateTrap(attacker, !attackerIsPlayer)) { CheckGameOver(); return; }

        RuntimeUI.Log($"{attacker.data.CleanName} attacks directly!");
        if (attackerIsPlayer) stats.effectiveAttacks++;
        DealDamage(!attackerIsPlayer, attacker.CurrentAtk);
        CheckGameOver();
    }

    /// FM attack traps: the set trap with the LOWEST threshold that still covers
    /// the attacker fires; Fake Trap is used only if no other trap qualifies.
    private bool TryActivateTrap(CardInstance attacker, bool defenderSideIsPlayer)
    {
        CardInstance best = null;
        int bestLimit = int.MaxValue;
        CardInstance fake = null;
        foreach (var t in field.SpellsAndTraps(defenderSideIsPlayer))
        {
            if (t == null || t.data.cardType != CardType.Trap) continue;
            if (t.data.fmId == FakeTrapId) { if (fake == null) fake = t; continue; }
            TrapEffect e = t.data.trapEffect;
            if (e != TrapEffect.DestroyAttacker && e != TrapEffect.NegateAttack) continue;
            int limit = t.data.effectValue > 0 ? t.data.effectValue : 99999;
            if (attacker.CurrentAtk > limit) continue;
            if (limit < bestLimit) { bestLimit = limit; best = t; }
        }

        if (best == null)
        {
            if (fake != null) { ShowTrap(fake, defenderSideIsPlayer); RuntimeUI.Log("...but Fake Trap does nothing!"); }
            return false;
        }

        ShowTrap(best, defenderSideIsPlayer);
        if (best.data.trapEffect == TrapEffect.DestroyAttacker)
        {
            RuntimeUI.Log($"{attacker.data.CleanName} was destroyed by the trap.");
            field.SendToGraveyard(attacker, attacker.IsPlayerOwned);
        }
        else RuntimeUI.Log("The attack was stopped.");
        return true;
    }

    private bool TryPassiveTrap(bool ownerIsPlayer, TrapEffect effect)
    {
        foreach (var t in field.SpellsAndTraps(ownerIsPlayer))
        {
            if (t == null || t.data.cardType != CardType.Trap || t.data.trapEffect != effect) continue;
            ShowTrap(t, ownerIsPlayer);
            return true;
        }
        return false;
    }

    private bool TryPassiveTrapById(bool ownerIsPlayer, int fmId)
    {
        foreach (var t in field.SpellsAndTraps(ownerIsPlayer))
        {
            if (t == null || t.data.fmId != fmId) continue;
            ShowTrap(t, ownerIsPlayer);
            return true;
        }
        return false;
    }

    private void ShowTrap(CardInstance t, bool ownerIsPlayer)
    {
        t.FlipFaceUp();
        if (ownerIsPlayer) stats.traps++;
        RuntimeUI.Log($"Trap activated: <b>{t.data.CleanName}</b>!");
        if (Board != null) Board.Toast("TRAP!  " + t.data.CleanName.ToUpperInvariant(), new Color(1f, 0.55f, 0.85f));
        field.SendToGraveyard(t, ownerIsPlayer);
    }

    public void DealDamage(bool toPlayer, int amount)
    {
        if (amount <= 0) return;
        if (toPlayer) playerLP = Mathf.Max(0, playerLP - amount);
        else enemyLP = Mathf.Max(0, enemyLP - amount);
        RuntimeUI.Log($"{(toPlayer ? "You take" : Opponent + " takes")} <color=#FF7A6A>{amount}</color> damage.");
        if (Board != null) Board.DamageNumber(toPlayer, amount);
        UIManager.Instance?.RefreshLP();
        CheckGameOver();
    }

    public void OnPlayerPlacedCard(CardInstance card, CardZone zone) { }

    // ── End of duel ───────────────────────────────────────────────

    public void CheckGameOver()
    {
        if (gameOver) return;
        if (enemyLP <= 0) SetGameOver(true, $"TOTAL ANNIHILATION - {Opponent}'s Life Points reached 0!", 2);
        else if (playerLP <= 0) SetGameOver(false, "TOTAL ANNIHILATION - your Life Points reached 0!", 2);
    }

    private void SetGameOver(bool playerWins, string reason, int adjustment)
    {
        if (gameOver) return;
        gameOver = true;
        playerWon = playerWins;
        gameOverReason = reason;
        resultAdjustment = adjustment;
        RuntimeUI.Log(reason);
    }

    // ── Online duel: the friend's turn, replayed from their messages ──

    IEnumerator RemoteTurn()
    {
        float idle = 0f;
        while (!gameOver)
        {
            if (!Pvp) { SetGameOver(true, "Your friend left the duel.", 0); yield break; }
            if (PvpSession.DuelQueue.Count == 0 || IsBusy) { idle += Time.deltaTime; yield return null; continue; }
            idle = 0f;
            PvpSession.Msg m = PvpSession.DuelQueue.Dequeue();
            switch (m.t)
            {
                case "end":
                    yield return new WaitUntil(() => !IsBusy);
                    string mine = StateHash();
                    if (!string.IsNullOrEmpty(m.hash) && m.hash != mine)
                    {
                        Debug.LogWarning("[PvP] boards differ!\n them: " + m.hash + "\n us:   " + mine);
                        RuntimeUI.Log("<color=#FF8A80>Warning: the two games got out of sync.</color>");
                    }
                    yield break;
                case "play":
                {
                    HandManager h = Hand(false);
                    var cards = new List<CardInstance>();
                    if (m.hand != null) foreach (int i in m.hand) if (i >= 0 && i < h.cards.Count) cards.Add(h.cards[i]);
                    CardZone z = m.zk == 1 && m.zi >= 0 ? field.MonsterZones(false)[m.zi]
                               : m.zk == 2 && m.zi >= 0 ? field.SpellZones(false)[m.zi] : null;
                    List<CardInstance> tr = null;
                    if (m.trib != null && m.trib.Length > 0)
                    {
                        tr = new List<CardInstance>();
                        foreach (int ti in m.trib)
                            if (ti >= 0 && field.MonsterZones(false)[ti].currentCard != null) tr.Add(field.MonsterZones(false)[ti].currentCard);
                    }
                    if (!ExecutePlay(false, cards, z, m.pos == 1 ? CardPosition.Defense : CardPosition.Attack, m.fd, GuardianStar.None, tr))
                        Debug.LogWarning("[PvP] a play from your friend could not be repeated here");
                    break;
                }
                case "rev":
                    ReviveFromGraveyard(false, m.a);
                    break;
                case "pos":
                {
                    CardZone z = m.a >= 0 ? field.MonsterZones(false)[m.a] : null;
                    if (z != null && z.currentCard != null) ChangePosition(z.currentCard);
                    break;
                }
                case "act":
                {
                    CardZone sz = m.s >= 0 ? field.SpellZones(false)[m.s] : null;
                    CardZone tz = m.e >= 0 ? field.MonsterZones(false)[m.e] : null;
                    if (sz != null && sz.currentCard != null)
                        ActivateFromField(sz.currentCard, false, tz != null ? tz.currentCard : null);
                    break;
                }
                case "atk":
                {
                    CardZone az = m.a >= 0 ? field.MonsterZones(false)[m.a] : null;
                    CardZone dz = m.d >= 0 ? field.MonsterZones(true)[m.d] : null;
                    if (az != null && az.currentCard != null)
                        yield return StartCoroutine(AttackRoutine(az.currentCard, dz != null ? dz.currentCard : null));
                    break;
                }
            }
            yield return new WaitForSeconds(0.25f);
        }
    }

    /// The same text on both computers when their boards match (host's side first).
    private string StateHash()
    {
        bool hostIsPlayer = PvpSession.IsHost;
        return SideHash(hostIsPlayer) + "|" + SideHash(!hostIsPlayer);
    }

    private string SideHash(bool isPlayer)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(LP(isPlayer)).Append(',').Append(Hand(isPlayer).cards.Count).Append(',').Append(Deck(isPlayer).CardsRemaining).Append(',')
          .Append(field.Graveyard(isPlayer).Count).Append(':');
        foreach (var z in field.MonsterZones(isPlayer))
        {
            var c = z != null ? z.currentCard : null;
            sb.Append(c == null ? "-" : c.data.fmId + (c.position == CardPosition.Defense ? "d" : "a") + c.equipBonus).Append(';');
        }
        foreach (var z in field.SpellZones(isPlayer))
            sb.Append(z != null && z.currentCard != null ? z.currentCard.data.fmId.ToString() : "-").Append(';');
        return sb.ToString();
    }

    private void OnFriendLeft()
    {
        if (gameOver) return;
        if (Board != null) Board.Toast("Your friend left the duel.", UISkin.Gold);
        SetGameOver(true, "Your friend disconnected - you win.", 0);
    }

    void OnDestroy()
    {
        PvpSession.OnDisconnectedEvent -= OnFriendLeft;
    }

    IEnumerator EndGame()
    {
        yield return new WaitUntil(() => !IsBusy);
        DuelInput.Instance?.ResetAll();
        currentState = playerWon ? GameState.Victory : GameState.Defeat;
        yield return new WaitForSeconds(0.8f);

        // Beating a duelist reveals their portrait (from now on, everywhere)
        if (playerWon && PendingDuelist != null && !PendingDuelist.isDefeated)
        {
            PendingDuelist.isDefeated = true;
            Board?.RevealOpponentPortrait(PendingDuelist);
        }

        if (Board != null && PendingDuelist != null)
            yield return StartCoroutine(Board.Dialogue(PendingDuelist,
                playerWon ? PendingDuelist.defeatLine : PendingDuelist.victoryLine));

        int cardsUsed = playerDeck != null ? playerDeck.CardsDrawn : 0;
        int points = RankPoints(cardsUsed);
        string rank = RankName(points);
        var r = new BattleBoard.ResultInfo { won = playerWon, reason = gameOverReason, rank = rank, points = points };
        r.statLines.Add($"Turns                      {stats.turns}");
        r.statLines.Add($"Effective attacks       {stats.effectiveAttacks}");
        r.statLines.Add($"Defensive wins          {stats.defensiveWins}");
        r.statLines.Add($"Face-down plays        {stats.faceDownPlays}");
        r.statLines.Add($"Initiate fusion          {stats.fusions}");
        r.statLines.Add($"Equip magic              {stats.equips}");
        r.statLines.Add($"Pure magic               {stats.pureMagic}");
        r.statLines.Add($"Trigger trap              {stats.traps}");
        r.statLines.Add($"Cards used                {cardsUsed}");
        r.statLines.Add($"Remaining LP             {playerLP}");

        WorldManager wm = WorldManager.Instance;
        if (playerWon && PendingDuelist != null)
        {
            r.reward = PendingDuelist.RollDrop(rank);
            r.starchips = RankChips(rank);
            if (wm != null) wm.RegisterWin(PendingDuelist, r.reward, r.starchips);
        }
        else if (!playerWon && wm != null && !Pvp) wm.RegisterLoss(PendingDuelist);
        r.totalStarchips = wm != null ? wm.starChips : 0;
        r.continueLabel = GameFlow.ContinueLabel;

        if (Board != null) yield return StartCoroutine(Board.Results(r));
        else UIManager.Instance?.ShowEndScreen(currentState, gameOverReason);

        GameFlow.FinishDuel(playerWon, PendingDuelist);
    }

    /// Forbidden Memories duel score: 50 + way-of-winning + ten table rows.
    private int RankPoints(int cardsUsed)
    {
        int p = 50 + (playerWon ? resultAdjustment : 0);
        int t = stats.turns;
        p += t <= 4 ? 12 : t <= 8 ? 8 : t <= 28 ? 0 : t <= 32 ? -8 : -12;
        int ea = stats.effectiveAttacks;
        p += ea <= 1 ? 4 : ea <= 3 ? 2 : ea <= 9 ? 0 : ea <= 19 ? -2 : -4;
        int dw = stats.defensiveWins;
        p += dw <= 1 ? 0 : dw <= 5 ? -10 : dw <= 9 ? -20 : dw <= 14 ? -30 : -40;
        int fd = stats.faceDownPlays;
        p += fd == 0 ? 0 : fd <= 10 ? -2 : fd <= 20 ? -4 : fd <= 30 ? -6 : -8;
        int pm = stats.pureMagic;
        p += pm == 0 ? 2 : pm <= 3 ? -4 : pm <= 6 ? -8 : pm <= 9 ? -12 : -16;
        int tr = stats.traps;
        p += tr == 0 ? 2 : tr <= 2 ? -8 : tr <= 4 ? -16 : tr <= 6 ? -24 : -32;
        p += cardsUsed <= 8 ? 15 : cardsUsed <= 12 ? 12 : cardsUsed <= 32 ? 0 : cardsUsed <= 36 ? -5 : -7;
        int lp = playerLP;
        p += lp < 100 ? -7 : lp < 1000 ? -5 : lp < 7000 ? 0 : lp < 8000 ? 4 : 6;
        int fu = stats.fusions;
        p += fu == 0 ? 4 : fu <= 4 ? 0 : fu <= 9 ? -4 : fu <= 14 ? -8 : -12;
        int eq = stats.equips;
        p += eq == 0 ? 4 : eq <= 4 ? 0 : eq <= 9 ? -4 : eq <= 14 ? -8 : -12;
        return p;
    }

    private static string RankName(int p)
    {
        if (p >= 90) return "S-POW";
        if (p >= 80) return "A-POW";
        if (p >= 70) return "B-POW";
        if (p >= 60) return "C-POW";
        if (p >= 50) return "D-POW";
        if (p >= 40) return "D-TEC";
        if (p >= 30) return "C-TEC";
        if (p >= 20) return "B-TEC";
        if (p >= 10) return "A-TEC";
        return "S-TEC";
    }

    private static int RankChips(string rank)
    {
        switch (rank[0])
        {
            case 'S': return 5;
            case 'A': return 4;
            case 'B': return 3;
            case 'C': return 2;
            default: return 1;
        }
    }
}
