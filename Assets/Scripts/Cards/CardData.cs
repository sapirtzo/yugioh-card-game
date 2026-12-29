using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NewCard", menuName = "YuGiOh/Card")]
public class CardData : ScriptableObject
{
    [Header("Identity")]
    public string cardName;
    public Sprite artwork;
    public CardType cardType;
    public int atk;
    public int def;
    public int starLevel;
    [TextArea(2, 4)] public string description;

    [Header("Forbidden Memories data")]
    [Tooltip("Card number in Forbidden Memories (1-722). 0 = custom card.")]
    public int fmId;
    public string password;
    public CardAttribute attribute = CardAttribute.None;
    public int starchipCost;
    [Tooltip("Shown with the purple fusion frame.")]
    public bool isFusionMonster;
    [Tooltip("Shown with the blue ritual frame.")]
    public bool isRitualMonster;

    [Header("Monster (Forbidden Memories)")]
    public MonsterType monsterType = MonsterType.None;
    [Tooltip("The two Guardian Stars the player chooses between when playing this monster.")]
    public GuardianStar guardianStar1 = GuardianStar.None;
    public GuardianStar guardianStar2 = GuardianStar.None;

    [Header("Fusion")]
    [Tooltip("Optional extra fusion category (kept for compatibility).")]
    public FusionType fusionType;
    [Tooltip("Extra fusion tags such as \"Female\", \"Elf\", \"Fire\". Used by generic FusionRules.")]
    public List<string> extraFusionTags = new List<string>();

    [Header("Spell Effect")]
    public SpellEffect spellEffect;
    [Tooltip("Damage / heal amount, equip bonus, field bonus, number of turns...")]
    public int effectValue;
    [Tooltip("Equip: monster types it can be equipped to (empty = any monster).\n" +
             "Field: monster types that get +effectValue ATK/DEF.")]
    public List<MonsterType> affectedTypes = new List<MonsterType>();
    [Tooltip("Field: monster types that get -effectValue ATK/DEF.")]
    public List<MonsterType> weakenedTypes = new List<MonsterType>();

    [Tooltip("Equip: the exact monsters this equip works on (from FM data). Overrides affectedTypes.")]
    public List<CardData> equipTargets = new List<CardData>();

    [Header("Ritual")]
    public List<CardData> ritualMaterials = new List<CardData>();
    public CardData ritualResult;

    [Header("Trap Effect (activates automatically when the opponent attacks)")]
    public TrapEffect trapEffect;

    // ── Helpers ───────────────────────────────────────────────────

    public string CleanName => cardName == null ? name : cardName.Trim();

    public bool IsMonster => cardType == CardType.Monster;
    public bool IsEquip => cardType == CardType.Spell && spellEffect == SpellEffect.Equip;
    public bool IsRitual => cardType == CardType.Spell && spellEffect == SpellEffect.Ritual;

    public string TypeLine
    {
        get
        {
            if (cardType == CardType.Trap) return "Trap";
            if (cardType == CardType.Spell)
                return IsEquip ? "Equip" : IsRitual ? "Ritual" : spellEffect == SpellEffect.Field ? "Field" : "Magic";
            return MonsterTypeName(monsterType);
        }
    }

    public static string MonsterTypeName(MonsterType t)
    {
        switch (t)
        {
            case MonsterType.BeastWarrior: return "Beast-Warrior";
            case MonsterType.WingedBeast: return "Winged Beast";
            case MonsterType.SeaSerpent: return "Sea Serpent";
            default: return t.ToString();
        }
    }

    public bool HasGuardianStars =>
        guardianStar1 != GuardianStar.None || guardianStar2 != GuardianStar.None;

    /// All tags this card can be matched with by generic fusion rules.
    public IEnumerable<string> FusionTags()
    {
        if (monsterType != MonsterType.None) yield return monsterType.ToString();
        if (fusionType != FusionType.None) yield return fusionType.ToString();
        if (extraFusionTags != null)
            foreach (var t in extraFusionTags)
                if (!string.IsNullOrWhiteSpace(t)) yield return t.Trim();
    }

    public bool CanEquipTo(CardData monster)
    {
        if (!IsEquip || monster == null || !monster.IsMonster) return false;
        if (equipTargets != null && equipTargets.Count > 0) return equipTargets.Contains(monster);
        if (affectedTypes == null || affectedTypes.Count == 0) return true;
        return affectedTypes.Contains(monster.monsterType);
    }
}

public enum CardType { Monster, Spell, Trap }
public enum FusionType { None, Earth, Fire, Water, Wind, Dark, Light, Dream }

public enum MonsterType
{
    None, Dragon, Spellcaster, Zombie, Warrior, BeastWarrior, Beast, WingedBeast,
    Fiend, Fairy, Insect, Dinosaur, Reptile, Fish, SeaSerpent, Machine, Thunder,
    Aqua, Pyro, Rock, Plant
}

public enum CardAttribute { None, Light, Dark, Earth, Water, Fire, Wind }

public enum GuardianStar
{
    None, Sun, Moon, Mercury, Venus, Mars, Jupiter, Saturn, Uranus, Pluto, Neptune
}

// NOTE: keep existing numeric values (None = 0, ReviveMonster = 1) so old assets still load.
public enum SpellEffect
{
    None = 0,
    ReviveMonster = 1,            // Monster Reborn
    DamageOpponent = 2,           // Sparks, Hinotama, Final Flame, Ookazi...
    HealSelf = 3,                 // Dian Keto, Red Medicine...
    DestroyAllEnemyMonsters = 4,  // Raigeki
    DestroyAllMonsters = 5,       // Dark Hole
    DestroyEnemySpellTraps = 6,   // Harpie's Feather Duster
    Equip = 7,                    // Legendary Sword, Megamorph...
    Field = 8,                    // Forest, Wasteland, Mountain, Sogen, Umi, Yami
    PreventEnemyAttacks = 9,      // Swords of Revealing Light (effectValue = turns)
    FlipEnemyMonsters = 10,       // Dark-piercing Light: reveal all enemy face-down monsters
    DestroyEnemyType = 11,        // Dragon Capture Jar, Warrior Elimination... (affectedTypes)
    DestroyEnemyAtkAtLeast = 12,  // Crush Card (effectValue = ATK)
    WeakenEnemyMonsters = 13,     // Spellbinding Circle, Shadow Spell (effectValue)
    ForceEnemyAttackPosition = 14,// Stop Defense
    Ritual = 15                   // needs ritualMaterials on your field
}

public enum TrapEffect
{
    None = 0,              // does nothing (e.g. Fake Trap)
    DestroyAttacker = 1,   // effectValue = max ATK it can destroy (0 = any)
    NegateAttack = 2,      // the attack simply fails
    ReflectBurn = 3,       // Goblin Fan: bounces damage spells back
    ReverseHeal = 4        // Bad Reaction to Simochi: opponent's heals hurt them
}

public static class GuardianStars
{
    /// Guardian Stars are switched off in this remake (no +500 star bonus, no star icons).
    public const bool Enabled = false;

    // Forbidden Memories cycles:
    //   Sun > Moon > Venus > Mercury > Sun
    //   Mars > Jupiter > Saturn > Uranus > Pluto > Neptune > Mars
    public const int Bonus = 500;

    public static GuardianStar Beats(GuardianStar s)
    {
        switch (s)
        {
            case GuardianStar.Sun: return GuardianStar.Moon;
            case GuardianStar.Moon: return GuardianStar.Venus;
            case GuardianStar.Venus: return GuardianStar.Mercury;
            case GuardianStar.Mercury: return GuardianStar.Sun;
            case GuardianStar.Mars: return GuardianStar.Jupiter;
            case GuardianStar.Jupiter: return GuardianStar.Saturn;
            case GuardianStar.Saturn: return GuardianStar.Uranus;
            case GuardianStar.Uranus: return GuardianStar.Pluto;
            case GuardianStar.Pluto: return GuardianStar.Neptune;
            case GuardianStar.Neptune: return GuardianStar.Mars;
            default: return GuardianStar.None;
        }
    }

    public static bool HasAdvantage(GuardianStar a, GuardianStar b)
    {
        return a != GuardianStar.None && b != GuardianStar.None && Beats(a) == b;
    }

    public static string Symbol(GuardianStar s)
    {
        switch (s)
        {
            case GuardianStar.Sun: return "Sun";
            case GuardianStar.Moon: return "Moon";
            case GuardianStar.Mercury: return "Mercury";
            case GuardianStar.Venus: return "Venus";
            case GuardianStar.Mars: return "Mars";
            case GuardianStar.Jupiter: return "Jupiter";
            case GuardianStar.Saturn: return "Saturn";
            case GuardianStar.Uranus: return "Uranus";
            case GuardianStar.Pluto: return "Pluto";
            case GuardianStar.Neptune: return "Neptune";
            default: return "-";
        }
    }
}
