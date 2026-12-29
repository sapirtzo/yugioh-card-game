using UnityEngine;
using UnityEngine.SceneManagement;

/// Where duels come from and where to go afterwards.
public static class GameFlow
{
    public enum Mode { Quick, FreeDuel, Campaign, Pvp }

    public const string MenuScene = "MainMenu";
    public const string BattleScene = "BattleScene";

    public static Mode CurrentMode = Mode.Quick;
    public static DuelistData Opponent;

    public static string ContinueLabel
    {
        get
        {
            switch (CurrentMode)
            {
                case Mode.FreeDuel: return "BACK TO MENU";
                case Mode.Pvp: return "BACK TO MENU";
                case Mode.Campaign: return "CONTINUE";
                default: return "DUEL AGAIN";
            }
        }
    }

    public static void StartFreeDuel(DuelistData d)
    {
        CurrentMode = Mode.FreeDuel;
        Opponent = d;
        WorldManager.PendingDuelist = null;
        SceneManager.LoadScene(BattleScene);
    }

    public static void StartCampaignDuel(DuelistData d)
    {
        CurrentMode = Mode.Campaign;
        Opponent = d;
        WorldManager.PendingDuelist = d;
        SceneManager.LoadScene(BattleScene);
    }

    public static void GoToMenu()
    {
        WorldManager.PendingDuelist = null;
        Opponent = null;
        if (Application.CanStreamedLevelBeLoaded(MenuScene)) SceneManager.LoadScene(MenuScene);
        else SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }


    /// Called by BattleManager after the results screen.
    public static void FinishDuel(bool playerWon, DuelistData opponent)
    {
        switch (CurrentMode)
        {
            case Mode.Campaign:
                // back to the story screen, which continues with the win / lose scene
                CampaignState.LastDuelWon = playerWon;
                CampaignState.ReturningFromDuel = true;
                CampaignState.OpenOnMenuLoad = true;
                GoToMenu();
                break;
            case Mode.FreeDuel:
                GoToMenu();
                break;
            case Mode.Pvp:
                PvpSession.Shutdown();
                CurrentMode = Mode.Quick;
                GoToMenu();
                break;
            default:
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                break;
        }
    }

    /// Opening BattleScene directly in the editor: fight a random early duelist.
    public static DuelistData PickQuickOpponent()
    {
        CardDatabase db = CardDatabase.Instance;
        if (db == null || db.duelists.Count == 0) return null;
        var list = db.DuelistsInOrder();
        int max = Mathf.Min(list.Count, 8);
        return list[Random.Range(0, max)];
    }
}
