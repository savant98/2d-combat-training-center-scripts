using UnityEngine;

// 각도 사격(AngleChargeShot·Thorn) 조준 계산을 한곳에 둔다(2026-12-21 Supervisor 적 검수 — Thorn 방향이 의도치 않게 바뀌던 허점 정리).
// 예전에는 탄이 Initialize 때마다 쏜 적의 Facing으로 방향을 다시 구했다. 그래서
//  ① 지그재그처럼 날아온 방향으로 Facing이 바뀐 패턴은 사격 회차마다 좌우가 뒤집혀 Player 반대쪽으로 날아갔고
//  ② 방사 사격이 바꾼 useOwnerFacing이 풀 개체에 남아 같은 Thorn 풀을 쓰는 다른 패턴의 방향까지 바뀌었다.
// 이제 패턴이 쏘기 전에 방향을 정해 AngleChargeShot.Aim으로 넘기고, 탄은 풀에서 나올 때마다 조준을 지운다.
public static class AngleShotAim
{
    /// <summary>
    /// 데이터의 '수직 기준 각도'를 기준 쪽(side, +1 오른쪽 / -1 왼쪽)에 맞춘 월드 방향으로 바꾼다.
    /// 예전 계산과 같다: 양수 각도는 기준 쪽의 반대로, 360 근처 값(예: 315 = -45)은 기준 쪽으로 기운다.
    /// </summary>
    public static Vector2 FromVertical(float angleFromVertical, int side)
    {
        float signedAngle = -angleFromVertical * (side >= 0 ? 1f : -1f);
        return ((Vector2)(Quaternion.Euler(0f, 0f, signedAngle) * Vector2.down)).normalized;
    }

    /// <summary>from에서 target 쪽(+1 / -1). 가로 차이가 deadZone 안이면 fallbackSide.</summary>
    public static int SideToward(Vector2 from, Vector2 target, int fallbackSide, float deadZone = .05f)
    {
        float dx = target.x - from.x;
        if (Mathf.Abs(dx) <= deadZone) return fallbackSide >= 0 ? 1 : -1;
        return dx > 0f ? 1 : -1;
    }
}
