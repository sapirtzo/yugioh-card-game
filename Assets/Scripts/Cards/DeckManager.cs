using System.Collections.Generic;
using UnityEngine;

public class DeckManager : MonoBehaviour
{
    public List<CardData> deckData = new List<CardData>();

    // index 0 = next card to be drawn
    private readonly List<CardData> drawPile = new List<CardData>();

    /// Cards drawn so far this duel (FM's "cards used" rank statistic).
    public int CardsDrawn { get; private set; }

    void Awake() => Shuffle();

    /// Replace the deck contents (e.g. with the player's saved deck) and shuffle.
    public void SetDeck(List<CardData> cards)
    {
        deckData = new List<CardData>(cards.FindAll(c => c != null));
        Shuffle();
    }

    /// Online duels: both computers shuffle each deck with the same seed, so they draw the same cards.
    public void SetDeck(List<CardData> cards, int seed)
    {
        deckData = new List<CardData>(cards.FindAll(c => c != null));
        var rng = new System.Random(seed);
        drawPile.Clear();
        drawPile.AddRange(deckData);
        for (int i = 0; i < 160 && drawPile.Count > 1; i++)
        {
            int a = rng.Next(drawPile.Count), b = rng.Next(drawPile.Count);
            CardData t = drawPile[a]; drawPile[a] = drawPile[b]; drawPile[b] = t;
        }
        CardsDrawn = 0;
    }

    public void Shuffle()
    {
        drawPile.Clear();
        drawPile.AddRange(deckData.FindAll(c => c != null));
        // Forbidden Memories shuffles with 160 random pair swaps
        for (int i = 0; i < 160 && drawPile.Count > 1; i++)
        {
            int a = Random.Range(0, drawPile.Count), b = Random.Range(0, drawPile.Count);
            CardData t = drawPile[a]; drawPile[a] = drawPile[b]; drawPile[b] = t;
        }
        CardsDrawn = 0;
    }

    public CardData DrawCard()
    {
        if (drawPile.Count == 0) return null;
        CardData c = drawPile[0];
        drawPile.RemoveAt(0);
        CardsDrawn++;
        return c;
    }

    public int CardsRemaining => drawPile.Count;

    /// The next `count` cards, without drawing them (the FM AI looks ahead).
    public List<CardData> Peek(int count)
    {
        return drawPile.GetRange(0, Mathf.Min(count, drawPile.Count));
    }

    /// Swaps the upcoming card at `index` with a card from the hand
    /// (the hand card goes back into the deck at that position).
    public CardData SwapUpcoming(int index, CardData fromHand)
    {
        if (index < 0 || index >= drawPile.Count) return null;
        CardData taken = drawPile[index];
        drawPile[index] = fromHand;
        return taken;
    }
}
