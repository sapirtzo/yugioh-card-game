# Yu-Gi-Oh! Card Game (Unity, C#)

A fan-made remake of the card duels from a classic console game, with 39 computer opponents, a campaign and an
online two-player mode. A personal, non-commercial project.

**Unity 6 · C# · Netcode for GameObjects · Unity Relay**

A duel against Seto, one of the computer opponents (sped up, played with a prepared demo deck).


https://github.com/user-attachments/assets/f986f5e6-121e-41db-8d32-22b18f3a7b4b



## What to look at

| Area | File |
|---|---|
| Duel flow: turns, battles, traps, sacrifices | [`Battle/BattleManager.cs`](Assets/Scripts/Battle/BattleManager.cs) |
| Card fusions | [`Battle/FusionManager.cs`](Assets/Scripts/Battle/FusionManager.cs) |
| Computer opponents | [`AI/AIController.cs`](Assets/Scripts/AI/AIController.cs) |
| Online duel state and messages | [`World/PvpSession.cs`](Assets/Scripts/World/PvpSession.cs) |
| Connection through Unity Relay | [`Network/PvpNet.cs`](Assets/Scripts/Network/PvpNet.cs) |

## How the online mode works

1. One player creates a room and shares a short join code. The other player enters it.
2. Both computers run the same duel, with the same decks and the same shuffle seed.
3. Only the player's actions are sent, as small JSON messages. The other computer replays them.
4. At the end of each turn, both sides compare a summary of the board. If the boards differ, the game shows a warning.

The duel code talks to an `ITransport` interface, so it does not depend on the networking packages.

## About this repository

This is the source code only. Card images, portraits, fonts and the card database are left out because they belong to
their owners, so the project will not run as is.

I built this project with Claude as an AI coding assistant.

## Credits

- Game data research: [sg4e/YGOFM-gamedata](https://github.com/sg4e/YGOFM-gamedata) (MIT) and
  [GenericMadScientist/FM-Manip-Tool](https://github.com/GenericMadScientist/FM-Manip-Tool) (MIT)
- Yu-Gi-Oh! belongs to Kazuki Takahashi and Konami. This project is not affiliated with them.
