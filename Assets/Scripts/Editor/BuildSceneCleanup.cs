#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;

/// Keeps File > Build Settings tidy: drops scenes that no longer exist (the old overworld
/// was replaced by the story screen in the main menu) and makes sure MainMenu comes first.
[InitializeOnLoad]
public static class BuildSceneCleanup
{
    static BuildSceneCleanup()
    {
        EditorApplication.delayCall += () =>
        {
            var scenes = EditorBuildSettings.scenes.Where(s => File.Exists(s.path)).ToList();
            int menu = scenes.FindIndex(s => s.path.EndsWith("/MainMenu.unity"));
            if (menu > 0) { var m = scenes[menu]; scenes.RemoveAt(menu); scenes.Insert(0, m); }
            if (scenes.Count != EditorBuildSettings.scenes.Length || menu > 0)
                EditorBuildSettings.scenes = scenes.ToArray();
        };
    }
}
#endif
