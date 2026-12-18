using UnityEngine;

public enum Skill { Easy, Normal, Hard, Brutal }

// What the player carries between levels (like classic shooters: weapons, ammo,
// health and armor carry over; keys do not).
[System.Serializable]
public class Loadout
{
    public int health = 100, armor = 0, armorClass = 0;
    public int[] ammo = { 50, 0, 0 };              // bullets, shells, rockets
    public bool[] owned = { true, false, false, false, false };   // pistol, shotgun, chaingun, rifle, launcher
    public int weapon = 0;

    public Loadout Clone()
    {
        var l = (Loadout)MemberwiseClone();
        l.ammo = (int[])ammo.Clone();
        l.owned = (bool[])owned.Clone();
        return l;
    }

    // Used when a level is started directly (level select or Play in the editor).
    public static Loadout ForLevel(int level)
    {
        var l = new Loadout();
        if (level >= 2) { l.owned[1] = true; l.ammo[1] = 16; l.armor = 25; l.armorClass = 1; }
        if (level >= 3) { l.owned[2] = true; l.ammo[0] = 120; }
        if (level >= 4) { l.owned[0] = false; l.owned[2] = false; l.owned[3] = true; l.owned[4] = true; l.ammo[2] = 6; l.armor = 50; }
        l.weapon = level >= 2 ? 1 : 0;
        return l;
    }
}

public static class RunState
{
    public static Skill skill = Skill.Normal;
    public static Loadout carried;          // loadout at the start of the current level
    public static string lastLevel = "Level1";
    public static int totalKills, totalSecrets;
    public static float totalTime;

    public static void NewGame(int level = 1)
    {
        carried = Loadout.ForLevel(level);
        totalKills = 0; totalSecrets = 0; totalTime = 0;
    }

    private static float Pick(float easy, float normal, float hard, float brutal) =>
        skill == Skill.Easy ? easy : skill == Skill.Normal ? normal : skill == Skill.Hard ? hard : brutal;

    // Normal is the 100% baseline. Each step up is about 25% harder: enemies get +10% health,
    // deal +10% damage and attack a little faster. Enemy counts stay the same on every difficulty.
    public static float DifficultyPercent => Pick(75, 100, 125, 150);
    private static float Step => Pick(-1, 0, 1, 2);
    public static float EnemyHealth => .9f * (1 + .1f * Step);
    public static float EnemyDamage => .72f * (1 + .1f * Step);
    public static float EnemyCooldown => 1.2f * (1 - .04f * Step);
    public static float EnemySpeed => 1 + .03f * Step;
    public static float ProjectileSpeed => 1 + .04f * Step;
    public static float AmmoScale => Pick(1.5f, 1f, 1f, 1f);
    public static string SkillInfo => skill == Skill.Normal ? "NORMAL (100%): the standard challenge."
        : $"{SkillName} ({DifficultyPercent}%): enemies have {(Step > 0 ? "+" : "")}{Step * 10}% health and deal {(Step > 0 ? "+" : "")}{Step * 10}% damage" + (Step > 0 ? ", and attack faster." : ".");
    public static string SkillName => skill.ToString().ToUpperInvariant();
}
