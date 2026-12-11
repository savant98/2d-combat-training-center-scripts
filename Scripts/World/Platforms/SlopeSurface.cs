using UnityEngine;

/// <summary>
/// 경사면·레일 표식. 켜져 있는 동안 RaycastMotor2D가 경사 탐사 광선(레일 걷기·레일 착지·내리막 붙기·앞 바닥 이어 보기)을 쏘도록 개수를 센다.
/// 표식이 하나도 없는 장면에서는 그 광선을 쏘지 않는다(평지 이동은 기존과 같다).
/// - 통과 발판 층(TransparentPlatform)에 있으면 레일로, 아니면 고체 경사로 센다.
/// - 레일: 걷는 면 EdgeCollider2D 조각들을 둔 Edge GameObject에 하나 붙인다(한 레일의 조각은 모두 같은 GameObject).
/// - 고체 경사(PolygonCollider2D 등, Platform 층)를 만들 때도 붙여야 내리막 붙기·공중 착지의 가장 가까운 바닥 고르기·능선 보정이 켜진다.
///   붙이지 않아도 오르기는 맞은 면의 법선으로 정해져 동작한다.
/// - ExecuteAlways가 아니므로 Edit Mode에서는 세지 않는다. 풀로 돌아가 꺼지면 개수가 준다.
/// </summary>
[DisallowMultipleComponent]
public sealed class SlopeSurface : MonoBehaviour
{
    private bool counted, center;

    private void OnEnable()
    {
        center = gameObject.layer == OneWayPlatform.SurfaceLayer;
        RaycastMotor2D.AddSlopeSurface(center, 1);
        counted = true;
    }

    private void OnDisable()
    {
        if (!counted) return;
        RaycastMotor2D.AddSlopeSurface(center, -1);
        counted = false;
    }
}
