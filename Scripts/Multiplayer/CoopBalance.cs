using UnityEngine;

/// <summary>던전 생성 예산과 생명력에만 적용한다. 공격력과 기존 난이도 규칙은 유지한다.</summary>
public static class CoopBalance
{
    public static int Players { get; internal set; } = 1;
    static int Extra(int count) => Mathf.Clamp(count - 1, 0, CoopRoster.Capacity - 1);
    public static int Units(int units, int count) => Mathf.RoundToInt(units * (1f + .30f * Extra(count)));
    public static float Health(int count, bool boss) => 1f + (boss ? .85f : .35f) * Extra(count);
}
