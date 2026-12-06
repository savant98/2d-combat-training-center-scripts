using System;

public enum GameDifficulty
{
    ActiveDuty = 0,
    Reserve = 1,
}

public static class DifficultyRules
{
    public static GameDifficulty Normalize(GameDifficulty difficulty) =>
        difficulty == GameDifficulty.Reserve ? GameDifficulty.Reserve : GameDifficulty.ActiveDuty;

    public static float IncomingDamageMultiplier(GameDifficulty difficulty) =>
        difficulty == GameDifficulty.Reserve ? .7f : 1f;

    public static int HitLimit(int limit, Grade grade, GameDifficulty difficulty)
    {
        if (difficulty != GameDifficulty.Reserve || grade != Grade.Pass || limit < 0) return limit;
        // 피격은 정수 횟수이므로 30% 보너스의 소수점은 올림한다.
        return (int)Math.Min(int.MaxValue, limit + (3L * limit + 9) / 10);
    }

    public static float TimeLimit(float limit, Grade grade, GameDifficulty difficulty) =>
        difficulty == GameDifficulty.Reserve && grade == Grade.Pass && limit >= 0f ? (float)(limit * 13d / 10d) : limit;
}
