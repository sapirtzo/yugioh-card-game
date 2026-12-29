#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// Turns on the FM_NET define (online "Duel a Friend") once the networking packages
/// (Netcode for GameObjects, Relay, Authentication) are installed - and off if they're removed,
/// so the game always compiles.
[InitializeOnLoad]
public static class NetDefineSetup
{
    const string Define = "FM_NET";
    static readonly string[] Needed = { "Unity.Netcode.Runtime", "Unity.Services.Authentication", "Unity.Services.Core" };
    // Relay comes either as its own package or inside the newer Multiplayer Services package
    static readonly string[] RelayAny = { "Unity.Services.Relay", "Unity.Services.Multiplayer" };

    static NetDefineSetup()
    {
        EditorApplication.delayCall += Apply;
    }

    [MenuItem("YuGiOh/Online/Refresh Online Setup")]
    static void Apply()
    {
        var names = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name).ToList();
        bool ok = Needed.All(n => names.Contains(n)) && RelayAny.Any(n => names.Contains(n));
        var target = NamedBuildTarget.Standalone;
        string defs = PlayerSettings.GetScriptingDefineSymbols(target);
        var list = defs.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToList();
        bool has = list.Contains(Define);
        if (ok && !has) list.Add(Define);
        else if (!ok && has) list.Remove(Define);
        else return;
        PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", list));
        Debug.Log(ok ? "[Online] Networking packages found - Duel a Friend is enabled."
                     : "[Online] Networking packages missing - Duel a Friend is disabled.");
    }
}
#endif
