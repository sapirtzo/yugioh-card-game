#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// YuGiOh > Import Card Database
/// Reads Assets/CardDatabase/fm_data.json (the real Forbidden Memories data:
/// 722 cards, the full fusion table, equips, rituals and all 39 duelists with
/// their deck pools and drop pools) and creates / updates the assets.
/// Existing cards are matched by FM number or name and keep their artwork.
/// Also creates the MainMenu scene and sets the Build Settings order.
[InitializeOnLoad]
public static class CardDatabaseImporter
{
    const string JsonPath = "Assets/CardDatabase/fm_data.json";
    const string CardsFolder = "Assets/ScriptableObjects/Cards/FM";
    const string DuelistFolder = "Assets/ScriptableObjects/Duelists/FM";
    const string DbPath = "Assets/Resources/CardDatabase.asset";
    const string MenuScenePath = "Assets/Scenes/MainMenu.unity";
    const string VersionKey = "YuGiOhFM.ImportVersion";
    const int ImportVersion = 3;

    // Old (v1) generated content that the real data replaces
    static readonly string[] ObsoleteFolders =
    {
        "Assets/ScriptableObjects/Cards/Generated",
        "Assets/ScriptableObjects/Recipes/Generated",
        "Assets/ScriptableObjects/FusionRules",
    };

    static CardDatabaseImporter()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(JsonPath)) return;
            var db = AssetDatabase.LoadAssetAtPath<CardDatabase>(DbPath);
            bool outdated = db == null || db.fusionA == null || db.fusionA.Length == 0 ||
                            EditorPrefs.GetInt(VersionKey + Application.dataPath, 0) < ImportVersion;
            if (outdated) { Import(false); SetupMenuScene(false); }
        };
    }

    // ── JSON model ────────────────────────────────────────────────
    [Serializable] class JCard
    {
        public int id, level, atk, defense, cost, value, ritualResult;
        public string name, desc, kind, mtype, attr, star1, star2, password, spell, trap;
        public bool isFusionMonster, isRitualMonster;
        public string[] affects, weakens;
        public int[] ritualMats;
    }
    [Serializable] class JDuelist
    {
        public int id, order, aiLevel, window, lpThreshold, depthA, depthB, duster, blind;
        public bool seesHidden, fieldAggressive, copiesPlayerDeck, alwaysUnlocked;
        public string name, greeting, defeat, victory, homeTerrain;
        public int[] deck, saPow, bcd, saTec, strong, weak;
    }
    [Serializable] class JStarter { public int draws; public int[] cards; }
    [Serializable] class JRoot
    {
        public JCard[] cards; public int[] fusions; public int[] equips; public JDuelist[] duelists;
        public JStarter[] starterPools;
    }

    // ── Menu items ────────────────────────────────────────────────

    [MenuItem("YuGiOh/Import Card Database")]
    public static void ImportMenu() { Import(true); SetupMenuScene(false); }

    [MenuItem("YuGiOh/Delete Save File (New Game)")]
    public static void DeleteSave()
    {
        SaveSystem.Delete();
        EditorUtility.DisplayDialog("Save", "Save file deleted. The next play starts a new game with a fresh starter deck.", "OK");
    }

    [MenuItem("YuGiOh/Open Main Menu Scene")]
    public static void OpenMenu()
    {
        SetupMenuScene(false);
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            EditorSceneManager.OpenScene(MenuScenePath);
    }

    // ── Import ────────────────────────────────────────────────────

    public static void Import(bool showDialog)
    {
        if (!File.Exists(JsonPath))
        {
            if (showDialog) EditorUtility.DisplayDialog("Card Database", "Missing " + JsonPath, "OK");
            return;
        }

        JRoot root = JsonUtility.FromJson<JRoot>(File.ReadAllText(JsonPath));
        EnsureFolder(CardsFolder); EnsureFolder(DuelistFolder); EnsureFolder("Assets/Resources");

        // Existing cards by FM number and by name
        var all = LoadAll<CardData>();
        var byId = new Dictionary<int, CardData>();
        var byName = new Dictionary<string, CardData>();
        foreach (var c in all)
        {
            if (c.fmId > 0 && !byId.ContainsKey(c.fmId)) byId[c.fmId] = c;
            string k = CardDatabase.Normalize(c.CleanName);
            // prefer the user's own hand-made assets (outside the generated folders)
            if (!byName.ContainsKey(k) || !IsGenerated(AssetDatabase.GetAssetPath(c))) byName[k] = c;
        }

        var cards = new Dictionary<int, CardData>();
        var used = new HashSet<CardData>();
        int created = 0, updated = 0;

        try
        {
            AssetDatabase.StartAssetEditing();
            int i = 0;
            foreach (JCard j in root.cards)
            {
                if (i++ % 40 == 0)
                    EditorUtility.DisplayProgressBar("Forbidden Memories", "Importing cards... " + j.name, i / (float)root.cards.Length);

                CardData card;
                if (!byId.TryGetValue(j.id, out card) || used.Contains(card))
                {
                    if (!byName.TryGetValue(CardDatabase.Normalize(j.name), out card) || used.Contains(card)) card = null;
                }

                string desired = $"{CardsFolder}/{j.id:000} {Safe(j.name)}.asset";
                if (card == null)
                {
                    card = ScriptableObject.CreateInstance<CardData>();
                    AssetDatabase.CreateAsset(card, desired);
                    created++;
                }
                else
                {
                    string path = AssetDatabase.GetAssetPath(card);
                    if (IsGenerated(path) && path != desired && !File.Exists(desired)) AssetDatabase.MoveAsset(path, desired);
                    updated++;
                }
                used.Add(card);
                cards[j.id] = card;
                Fill(card, j);
                EditorUtility.SetDirty(card);
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            EditorUtility.ClearProgressBar();
        }

        // Second pass: references between cards (equips, rituals)
        foreach (var c in cards.Values) c.equipTargets = new List<CardData>();
        for (int k = 0; k + 1 < root.equips.Length; k += 2)
        {
            CardData eq, target;
            if (cards.TryGetValue(root.equips[k], out eq) && cards.TryGetValue(root.equips[k + 1], out target))
                eq.equipTargets.Add(target);
        }
        foreach (JCard j in root.cards)
        {
            CardData c = cards[j.id];
            c.ritualMaterials = new List<CardData>();
            c.ritualResult = null;
            if (j.ritualMats != null)
                foreach (int m in j.ritualMats) { CardData mc; if (cards.TryGetValue(m, out mc)) c.ritualMaterials.Add(mc); }
            if (j.ritualResult > 0) { CardData rc; if (cards.TryGetValue(j.ritualResult, out rc)) c.ritualResult = rc; }
            EditorUtility.SetDirty(c);
        }

        // Remove the old generated (v1) content that the real data replaces
        foreach (var c in LoadAll<CardData>())
            if (!used.Contains(c) && IsGenerated(AssetDatabase.GetAssetPath(c)))
                AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(c));
        foreach (var f in ObsoleteFolders)
            if (AssetDatabase.IsValidFolder(f)) AssetDatabase.DeleteAsset(f);

        // Duelists
        var duelists = new List<DuelistData>();
        var existingDuelists = LoadAll<DuelistData>();
        foreach (JDuelist jd in root.duelists)
        {
            string path = $"{DuelistFolder}/{jd.order:00} {Safe(jd.name)}.asset";
            DuelistData d = existingDuelists.Find(x => x.fmId == jd.id && AssetDatabase.GetAssetPath(x).StartsWith(DuelistFolder));
            if (d == null)
            {
                d = ScriptableObject.CreateInstance<DuelistData>();
                AssetDatabase.CreateAsset(d, path);
            }
            d.fmId = jd.id;
            d.order = jd.order;
            d.duelistName = jd.name;
            d.aiLevel = Mathf.Clamp(jd.aiLevel, 1, 3);
            d.greetingLine = jd.greeting; d.defeatLine = jd.defeat; d.victoryLine = jd.victory;
            d.deckPool = Pool(jd.deck, cards);
            d.dropSAPow = Pool(jd.saPow, cards);
            d.dropBCD = Pool(jd.bcd, cards);
            d.dropSATec = Pool(jd.saTec, cards);
            d.deck = new List<CardData>();
            d.starChipReward = 1 + jd.order / 8;
            d.aiWindow = jd.window > 0 ? jd.window : 5;
            d.aiSeesHidden = jd.seesHidden;
            d.aiLpThreshold = jd.lpThreshold;
            d.aiDepthA = Mathf.Clamp(jd.depthA, 1, 3);
            d.aiDepthB = Mathf.Clamp(jd.depthB, 1, 3);
            d.aiDusterChance = jd.duster;
            d.aiBlindAttackChance = jd.blind;
            if (jd.strong != null && jd.strong.Length == 3) d.aiStrongDist = jd.strong;
            if (jd.weak != null && jd.weak.Length == 3) d.aiWeakDist = jd.weak;
            d.aiRestoresTerrain = jd.fieldAggressive;
            d.copiesPlayerDeck = jd.copiesPlayerDeck;
            d.alwaysUnlocked = jd.alwaysUnlocked;
            d.homeTerrain = null;
            if (!string.IsNullOrEmpty(jd.homeTerrain))
                foreach (var c in cards.Values)
                    if (c.spellEffect == SpellEffect.Field && c.CleanName == jd.homeTerrain) d.homeTerrain = c;
            d.themeColor = Color.HSVToRGB((jd.id * 0.137f) % 1f, 0.55f, 0.85f);
            EditorUtility.SetDirty(d);
            duelists.Add(d);
        }

        // The overworld Kaiba (custom asset) uses Seto's real pools
        DuelistData seto = duelists.Find(x => x.fmId == 7);
        foreach (var d in existingDuelists)
        {
            if (d == null || d.fmId != 0 || seto == null) continue;
            d.deckPool = new List<PoolEntry>(seto.deckPool);
            d.dropSAPow = new List<PoolEntry>(seto.dropSAPow);
            d.dropBCD = new List<PoolEntry>(seto.dropBCD);
            d.dropSATec = new List<PoolEntry>(seto.dropSATec);
            d.aiLevel = seto.aiLevel;
            d.aiWindow = seto.aiWindow; d.aiLpThreshold = seto.aiLpThreshold;
            d.aiDepthA = seto.aiDepthA; d.aiDepthB = seto.aiDepthB;
            d.aiDusterChance = seto.aiDusterChance; d.aiBlindAttackChance = seto.aiBlindAttackChance;
            d.aiStrongDist = seto.aiStrongDist; d.aiWeakDist = seto.aiWeakDist;
            d.deck = new List<CardData>();
            EditorUtility.SetDirty(d);
        }

        // Runtime database
        var db = AssetDatabase.LoadAssetAtPath<CardDatabase>(DbPath);
        if (db == null)
        {
            db = ScriptableObject.CreateInstance<CardDatabase>();
            AssetDatabase.CreateAsset(db, DbPath);
        }
        var allCards = LoadAll<CardData>();
        allCards.Sort((x, y) =>
        {
            int ax = x.fmId > 0 ? x.fmId : 100000, ay = y.fmId > 0 ? y.fmId : 100000;
            return ax != ay ? ax.CompareTo(ay) : string.Compare(x.CleanName, y.CleanName, StringComparison.OrdinalIgnoreCase);
        });
        db.cards = allCards;
        db.recipes = new List<FusionRecipe>();
        db.rules = new List<FusionRule>();
        db.duelists = duelists;

        int n = root.fusions.Length / 3;
        db.fusionA = new int[n]; db.fusionB = new int[n]; db.fusionResult = new int[n];
        for (int k = 0; k < n; k++)
        {
            db.fusionA[k] = root.fusions[k * 3];
            db.fusionB[k] = root.fusions[k * 3 + 1];
            db.fusionResult[k] = root.fusions[k * 3 + 2];
        }

        // Starter pool: the early duelists' (Simon, Teana, Jono, villagers) deck pools, weak cards only
        var weights = new Dictionary<CardData, int>();
        foreach (var d in duelists.Where(x => x.order <= 6))
            foreach (var e in d.deckPool)
            {
                if (e.card == null) continue;
                if (e.card.IsMonster && e.card.atk > 1500) continue;
                if (e.card.IsRitual || e.card.spellEffect == SpellEffect.DestroyAllEnemyMonsters ||
                    e.card.spellEffect == SpellEffect.DestroyAllMonsters) continue;
                int w; weights.TryGetValue(e.card, out w); weights[e.card] = w + e.weight;
            }
        db.starterPool = weights.Select(kv => new PoolEntry(kv.Key, kv.Value)).ToList();
        db.starterGroups = new List<StarterGroup>();
        if (root.starterPools != null)
            foreach (var sp in root.starterPools)
                db.starterGroups.Add(new StarterGroup { draws = sp.draws, pool = Pool(sp.cards, cards) });
        EditorUtility.SetDirty(db);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorPrefs.SetInt(VersionKey + Application.dataPath, ImportVersion);

        string msg = $"Cards: {created} created, {updated} updated ({db.cards.Count} total)\n" +
                     $"Fusions: {n}\nDuelists: {duelists.Count}";
        Debug.Log("[Importer] " + msg.Replace("\n", " | "));
        if (showDialog) EditorUtility.DisplayDialog("Forbidden Memories data imported", msg, "OK");
    }

    static void Fill(CardData card, JCard j)
    {
        card.fmId = j.id;
        card.cardName = j.name;
        card.description = j.desc;
        card.password = j.password;
        card.starchipCost = j.cost;
        card.starLevel = j.level;
        card.atk = j.atk;
        card.def = j.defense;
        card.attribute = Parse(j.attr, CardAttribute.None);
        card.guardianStar1 = Parse(j.star1, GuardianStar.None);
        card.guardianStar2 = Parse(j.star2, GuardianStar.None);
        card.isFusionMonster = j.isFusionMonster;
        card.isRitualMonster = j.isRitualMonster;
        card.extraFusionTags = new List<string>();
        card.fusionType = FusionType.None;
        card.effectValue = j.value;
        card.affectedTypes = ParseList<MonsterType>(j.affects);
        card.weakenedTypes = ParseList<MonsterType>(j.weakens);
        card.spellEffect = SpellEffect.None;
        card.trapEffect = TrapEffect.None;

        switch (j.kind)
        {
            case "Spell":
                card.cardType = CardType.Spell;
                card.monsterType = MonsterType.None;
                card.spellEffect = Parse(j.spell, SpellEffect.None);
                break;
            case "Trap":
                card.cardType = CardType.Trap;
                card.monsterType = MonsterType.None;
                card.trapEffect = Parse(j.trap, TrapEffect.None);
                break;
            default:
                card.cardType = CardType.Monster;
                card.monsterType = Parse(j.mtype, MonsterType.None);
                break;
        }
    }

    static List<PoolEntry> Pool(int[] flat, Dictionary<int, CardData> cards)
    {
        var list = new List<PoolEntry>();
        if (flat == null) return list;
        for (int k = 0; k + 1 < flat.Length; k += 2)
        {
            CardData c;
            if (cards.TryGetValue(flat[k], out c) && flat[k + 1] > 0) list.Add(new PoolEntry(c, flat[k + 1]));
        }
        return list;
    }

    // ── Main menu scene + build settings ─────────────────────────

    public static void SetupMenuScene(bool force)
    {
        if (!File.Exists(MenuScenePath) || force)
        {
            Scene active = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var go = new GameObject("MainMenu");
            go.AddComponent<MainMenu>();
            SceneManager.MoveGameObjectToScene(go, scene);
            EditorSceneManager.SaveScene(scene, MenuScenePath);
            EditorSceneManager.CloseScene(scene, true);
            if (active.IsValid()) SceneManager.SetActiveScene(active);
            AssetDatabase.Refresh();
        }

        var wanted = new List<string> { MenuScenePath, "Assets/Scenes/BattleScene.unity" };
        var list = new List<EditorBuildSettingsScene>();
        foreach (var p in wanted) if (File.Exists(p)) list.Add(new EditorBuildSettingsScene(p, true));
        foreach (var s in EditorBuildSettings.scenes)
            if (!wanted.Contains(s.path)) list.Add(new EditorBuildSettingsScene(s.path, false));
        EditorBuildSettings.scenes = list.ToArray();
    }

    // ── helpers ───────────────────────────────────────────────────

    static bool IsGenerated(string path)
    {
        foreach (var f in ObsoleteFolders) if (path.StartsWith(f)) return true;
        return path.StartsWith(CardsFolder);
    }

    static List<T> LoadAll<T>() where T : UnityEngine.Object
    {
        var list = new List<T>();
        foreach (string guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
            if (a != null) list.Add(a);
        }
        return list;
    }

    static T Parse<T>(string s, T fallback) where T : struct
    {
        T v;
        if (!string.IsNullOrEmpty(s) && Enum.TryParse(s.Replace("-", "").Replace(" ", ""), true, out v)) return v;
        return fallback;
    }

    static List<T> ParseList<T>(string[] arr) where T : struct
    {
        var list = new List<T>();
        if (arr == null) return list;
        foreach (var s in arr)
        {
            T v;
            if (Enum.TryParse(s.Replace("-", "").Replace(" ", ""), true, out v)) list.Add(v);
        }
        return list;
    }

    static string Safe(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s.Replace('#', '_').Replace(',', '_').Replace('.', '_').Trim();
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
#endif
