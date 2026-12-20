using UnityEngine;

// 조준 판정에 사용한 축·반경과 선택한 점만 표시한다. 좌우 반전은 월드 회전으로 처리한다.
[RequireComponent(typeof(SpriteRenderer))]
public sealed class RifleSight : MonoBehaviour
{
    private static readonly int Sector = Shader.PropertyToID("_Sector");
    private static readonly int Mark = Shader.PropertyToID("_Mark");
    private static readonly int Visor = Shader.PropertyToID("_Visor");
    private MaterialPropertyBlock properties;
    private SpriteRenderer view;

    // 연사 사이에 짧은 공백이 생겨도 조준선은 유지하고, 다시 쏠 때는 현재 밝기부터 이어 간다.
    private const float FadeInSeconds = .06f, HoldSeconds = .06f, FadeOutSeconds = .12f;
    private float opacity, idleTime;
    private bool fullCircle;
    private float halfAngle = RifleBullet.HalfAngle;   // 부채꼴 반각(도). 무기마다 다르다(라이플 20, 레일건 10)

    private Collider2D tracked;
    private float scanStart, lockStart;
    private const float LockSeconds = .14f, CircleFadeSeconds = .14f;

    private void OnDisable()
    {
        tracked = null;
        fullCircle = false;
        opacity = idleTime = 0f;
    }

    // 사격이 끝나면 마지막 조준경 모양을 유지한 채 사라진다.
    public void Show(Vector3 pivot, Vector2 axis, float range, Vector2? point, bool omni = false, Collider2D target = null,
        float sectorHalfAngle = RifleBullet.HalfAngle)
    {
        halfAngle = sectorHalfAngle;
        // 같은 적의 움직임과 기관총의 개별 발사에는 조준틀을 다시 열지 않는다.
        if (omni && !fullCircle) scanStart = Time.time;
        if (omni && target != tracked) lockStart = Time.time;
        tracked = omni ? target : null;
        fullCircle = omni;
        idleTime = 0f;
        opacity = Mathf.MoveTowards(opacity, 1f, Time.deltaTime / FadeInSeconds);
        Draw(pivot, axis, range, point);
    }

    public void FadeOut(Vector3 pivot, Vector2 axis, float range)
    {
        tracked = null;
        idleTime += Time.deltaTime;
        // 기관총은 발사 묶음 사이에도 사격 상태가 이어지므로 키를 놓은 시점부터 0.14초 동안 감쇠한다.
        if (fullCircle)
            opacity = Mathf.MoveTowards(opacity, 0f, Time.deltaTime / CircleFadeSeconds);
        else if (idleTime > HoldSeconds)
            opacity = Mathf.MoveTowards(opacity, 0f, Mathf.Min(Time.deltaTime, idleTime - HoldSeconds) / FadeOutSeconds);
        if (opacity <= 0f) gameObject.SetActive(false);
        else Draw(pivot, axis, range, null);
    }

    private void Draw(Vector3 pivot, Vector2 axis, float range, Vector2? point)
    {
        if (view == null) view = GetComponent<SpriteRenderer>();
        properties ??= new MaterialPropertyBlock();
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        // 사거리 경계에서 포착해도 바깥 괄호와 화살표가 잘리지 않게 여백을 둔다.
        float margin = fullCircle ? 1.4f : .55f;
        float angle = fullCircle ? Mathf.PI : halfAngle * Mathf.Deg2Rad;
        float width = (fullCircle ? 2f : 1f) * range + 2f * margin;
        float height = fullCircle ? width : 2f * (range * Mathf.Sin(angle) + margin);
        // 전방위 원은 월드에 고정해 마우스 이동이나 방향 전환 때 점선이 회전하지 않는다.
        if (fullCircle) axis = Vector2.right;
        transform.SetPositionAndRotation(fullCircle ? pivot : pivot + (Vector3)axis * (.5f * range),
            Quaternion.Euler(0f, 0f, PlayerController.AimAngle(axis)));
        transform.localScale = new Vector3(width, height, 1f);
        Vector2 offset = point.GetValueOrDefault() - (Vector2)pivot;
        properties.SetVector(Sector, new Vector4(width, height, range, angle));
        properties.SetVector(Mark, new Vector4(Vector2.Dot(offset, axis),
            Vector2.Dot(offset, Vector2.Perpendicular(axis)), point.HasValue ? 1f : 0f, fullCircle ? opacity : Mathf.SmoothStep(0f, 1f, opacity)));
        if (fullCircle)
        {
            float seconds = Time.time - scanStart;
            float scan = -seconds * Mathf.PI;
            float open = tracked != null ? 1f - Mathf.Clamp01((Time.time - lockStart) / LockSeconds) : 0f;
            properties.SetVector(Visor, new Vector4(open * open, Mathf.Cos(scan), Mathf.Sin(scan),
                .86f + .14f * Mathf.Cos(seconds * 6f)));
        }
        view.SetPropertyBlock(properties);
    }
}
