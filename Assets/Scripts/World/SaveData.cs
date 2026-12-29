using System;
using System.Collections.Generic;

[Serializable]
public class SaveData
{
    public int starChips = 0;
    public int wins = 0;
    public int losses = 0;
    public List<string> duelRecords = new List<string>();   // "name|wins|losses"
    public List<string> defeatedDuelists = new List<string>();
    public List<string> cardCollection = new List<string>(); // card names
    public List<string> activeDeck = new List<string>();     // card names
    public PlayerPosition playerPosition = new PlayerPosition();
    public bool hasPosition = false;
}

[Serializable]
public class PlayerPosition
{
    public float x = 0f;
    public float y = 0f;
}
