using UnityEngine;

/// <summary>
/// 몸 일부를 지형 속에 숨기는 적 부품(땅파기 Mask — DrillerRig·BurrowWheelRig).
/// 몸 밖에 따로 그리는 표시(엘리트 오오라 등)는 기준점이 숨은 쪽에 있는 동안 끈다
/// (2026-12-20: 땅속을 지나는 엘리트 굴착 휠·Driller의 오오라가 지형 위에 그대로 보이던 문제).
/// </summary>
public interface IEnemyConcealment
{
    /// <summary>월드 점 point가 지금 지형 속(Mask가 가리는 쪽)에 있는지. 숨기는 중이 아니면 false.</summary>
    bool Conceals(Vector2 point);
}
