using UnityEngine;

/// <summary>
/// The rules of the player level: how much XP a level needs and what the player gets for reaching it.
/// Only numbers and formulas live here (no UI, no saving), so the balancing can be changed in ONE place.
/// Analogy: like a small "GameRules" object in Kotlin, with pure functions that are easy to test.
/// </summary>
public static class LevelSystem
{
    // XP needed to get from level L to L+1:  Base + Linear * (L - 1) + Quadratic * (L - 1)^2
    // The quadratic part makes it steeper than linear: every level costs a bit more than the one before.
    //   Level 1: 100 XP,  2: 130,  3: 160,  5: 250,  10: 570,  20: 1660,  50: 8530
    private const int BaseXp = 100;      // level 1 -> 2 (as requested: level 1 needs 100 XP)
    private const int LinearXp = 25;
    private const int QuadraticXp = 3;
    private const int RoundTo = 5;       // numbers like 340 look better than 337

    /// <summary>XP for finishing a quest, if the place in places.json has no own "xp" value.</summary>
    public const int DefaultQuestXp = 200;

    // Reward for reaching a new level
    private const int GoldPerLevel = 50;  // gold = 50 * new level
    private const int GemsBase = 1;       // gems = 1 + new level / 3  (level 2: 1, level 5: 2, level 10: 4)
    private const int LevelsPerExtraGem = 3;

    /// <summary>XP the player needs to collect on <paramref name="level"/> to reach the next one.</summary>
    public static int XpForNextLevel(int level)
    {
        int steps = Mathf.Max(0, level - 1);
        int xp = BaseXp + LinearXp * steps + QuadraticXp * steps * steps;
        return Mathf.Max(RoundTo, Mathf.RoundToInt(xp / (float)RoundTo) * RoundTo);
    }

    /// <summary>Gold the player gets for reaching <paramref name="newLevel"/>.</summary>
    public static int GoldReward(int newLevel)
    {
        return GoldPerLevel * Mathf.Max(1, newLevel);
    }

    /// <summary>Gems the player gets for reaching <paramref name="newLevel"/>.</summary>
    public static int GemReward(int newLevel)
    {
        return GemsBase + Mathf.Max(1, newLevel) / LevelsPerExtraGem;
    }
}

/// <summary>What happened when XP was added: how many levels were gained and what was paid out for them.</summary>
public struct XpResult
{
    public int levelsGained;
    public int gold;
    public int gems;
}
