using System.Collections.Generic;
using UnityEngine;

public class BattleField : MonoBehaviour
{
    [Header("Player Zones")]
    public CardZone[] playerMonsterZones = new CardZone[5];
    public CardZone[] playerSpellZones = new CardZone[5];

    [Header("Enemy Zones")]
    public CardZone[] enemyMonsterZones = new CardZone[5];
    public CardZone[] enemySpellZones = new CardZone[5];

    [Header("Graveyard Displays")]
    public GraveyardDisplay playerGraveyardDisplay;
    public GraveyardDisplay enemyGraveyardDisplay;

    private List<CardData> playerGraveyardCards = new List<CardData>();
    private List<CardData> enemyGraveyardCards = new List<CardData>();

    // ── Generic side helpers (isPlayer = whose side) ──────────────

    public CardZone[] MonsterZones(bool isPlayer) => isPlayer ? playerMonsterZones : enemyMonsterZones;
    public CardZone[] SpellZones(bool isPlayer) => isPlayer ? playerSpellZones : enemySpellZones;

    public List<CardInstance> Monsters(bool isPlayer)
    {
        var list = new List<CardInstance>();
        foreach (var z in MonsterZones(isPlayer))
            if (z != null && z.IsOccupied) list.Add(z.currentCard);
        return list;
    }

    public List<CardInstance> SpellsAndTraps(bool isPlayer)
    {
        var list = new List<CardInstance>();
        foreach (var z in SpellZones(isPlayer))
            if (z != null && z.IsOccupied) list.Add(z.currentCard);
        return list;
    }

    public CardZone FirstEmptyMonsterZone(bool isPlayer)
    {
        foreach (var z in MonsterZones(isPlayer))
            if (z != null && !z.IsOccupied) return z;
        return null;
    }

    public CardZone FirstEmptySpellZone(bool isPlayer)
    {
        foreach (var z in SpellZones(isPlayer))
            if (z != null && !z.IsOccupied) return z;
        return null;
    }

    public CardZone FindZone(CardInstance card)
    {
        if (card == null) return null;
        foreach (var arr in new[] { playerMonsterZones, enemyMonsterZones, playerSpellZones, enemySpellZones })
            foreach (var z in arr)
                if (z != null && z.currentCard == card) return z;
        return null;
    }

    public bool IsPlayerZone(CardZone zone) =>
        System.Array.IndexOf(playerMonsterZones, zone) >= 0 || System.Array.IndexOf(playerSpellZones, zone) >= 0;

    public bool IsMonsterZone(CardZone zone) =>
        System.Array.IndexOf(playerMonsterZones, zone) >= 0 || System.Array.IndexOf(enemyMonsterZones, zone) >= 0;

    public bool IsSpellZone(CardZone zone) =>
        System.Array.IndexOf(playerSpellZones, zone) >= 0 || System.Array.IndexOf(enemySpellZones, zone) >= 0;

    public void RefreshAllCards()
    {
        foreach (var arr in new[] { playerMonsterZones, enemyMonsterZones, playerSpellZones, enemySpellZones })
            foreach (var z in arr)
                if (z != null && z.IsOccupied) z.currentCard.Refresh();
    }

    // ── Legacy helpers (still used by older code paths) ───────────

    public bool PlayerCanPlaceMonster() => FirstEmptyMonsterZone(true) != null;
    public CardZone GetFirstEmptyPlayerMonsterZone() => FirstEmptyMonsterZone(true);
    public CardZone GetFirstEmptyEnemyMonsterZone() => FirstEmptyMonsterZone(false);
    public bool IsEnemyFieldFull() => FirstEmptyMonsterZone(false) == null;

    public void PlacePlayerCard(CardInstance card)
    {
        CardZone zone = FirstEmptyMonsterZone(true);
        if (zone != null) zone.PlaceCard(card);
    }

    public void PlaceEnemyCard(CardInstance card)
    {
        CardZone zone = FirstEmptyMonsterZone(false);
        if (zone != null) zone.PlaceCard(card);
    }

    // ── Graveyard ─────────────────────────────────────────────────

    /// Removes the card from whatever zone holds it, records it in the
    /// owner's graveyard and destroys the GameObject.
    public void SendToGraveyard(CardInstance card, bool isPlayer)
    {
        if (card == null) return;

        CardZone zone = FindZone(card);
        if (zone != null) zone.RemoveCard();

        AddToGraveyard(card.data, isPlayer);
        if (BattleBoard.Instance != null) BattleBoard.Instance.AnimateDestroy(card);
        else Destroy(card.gameObject);
    }

    public void AddToGraveyard(CardData data, bool isPlayer)
    {
        if (data == null) return;
        if (isPlayer)
        {
            playerGraveyardCards.Add(data);
            if (playerGraveyardDisplay != null) playerGraveyardDisplay.AddCard(data);
        }
        else
        {
            enemyGraveyardCards.Add(data);
            if (enemyGraveyardDisplay != null) enemyGraveyardDisplay.AddCard(data);
        }
    }

    public void RemoveFromGraveyard(CardData data, bool isPlayer)
    {
        if (isPlayer)
        {
            playerGraveyardCards.Remove(data);
            if (playerGraveyardDisplay != null) playerGraveyardDisplay.RemoveCard(data);
        }
        else
        {
            enemyGraveyardCards.Remove(data);
            if (enemyGraveyardDisplay != null) enemyGraveyardDisplay.RemoveCard(data);
        }
    }

    public List<CardData> Graveyard(bool isPlayer) => isPlayer ? playerGraveyardCards : enemyGraveyardCards;
    public List<CardData> GetPlayerGraveyard() => playerGraveyardCards;
    public List<CardData> GetEnemyGraveyard() => enemyGraveyardCards;
}
