#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Shows the duel board in the Battle scene while editing (before pressing Play), built by the
/// same code the game uses, so the scene looks the same in the editor as it does in play mode.
/// The preview is never saved into the scene and is removed as soon as Play starts.
/// Menu: YuGiOh > Refresh Duel Board Preview / Hide Duel Board Preview.
[InitializeOnLoad]
public static class DuelBoardScenePreview
{
    const string HiddenKey = "YuGiOhFM.HideBoardPreview";

    static DuelBoardScenePreview()
    {
        EditorApplication.delayCall += Refresh;
        EditorSceneManager.sceneOpened += (s, m) => EditorApplication.delayCall += Refresh;
        EditorApplication.playModeStateChanged += st =>
        {
            if (st == PlayModeStateChange.ExitingEditMode) Clear();
            else if (st == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += Refresh;
        };
    }

    [MenuItem("YuGiOh/Refresh Duel Board Preview")]
    static void RefreshMenu()
    {
        EditorPrefs.SetBool(HiddenKey, false);
        Refresh();
    }

    [MenuItem("YuGiOh/Hide Duel Board Preview (edit the scene objects)")]
    static void HideMenu()
    {
        EditorPrefs.SetBool(HiddenKey, true);
        Clear();
    }

    static void Refresh()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Clear();
        if (EditorPrefs.GetBool(HiddenKey, false)) return;
        foreach (var bm in Object.FindObjectsByType<BattleManager>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            try { BattleBoard.BuildEditorPreview(bm); }
            catch (System.Exception e) { Debug.LogWarning("[Board preview] " + e.Message); }
        }
        SceneView.RepaintAll();
    }

    static void Clear()
    {
        foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c.isRootCanvas) BattleBoard.DestroyEditorPreviews(c.transform);
    }
}
#endif
