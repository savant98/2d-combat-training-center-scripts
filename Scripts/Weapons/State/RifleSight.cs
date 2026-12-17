using UnityEngine;

// 조준 판정에 사용한 축·반경과 선택한 점만 표시한다. 좌우 반전은 월드 회전으로 처리한다.
[RequireComponent(typeof(SpriteRenderer))]
public sealed class RifleSight : MonoBehaviour
{
    private static readonly int Sector = Shader.PropertyToID("_Sector");
    private static readonly int Mark = Shader.PropertyToID("_Mark");
    private MaterialPropertyBlock properties;
    private SpriteRenderer view;

    // 연사 사이에 짧은 공백이 생겨도 조준선은 유지하고, 다시 쏠 때는 현재 밝기부터 이어 간다.
    private const float FadeInSeconds = .06f, HoldSeconds = .06f, FadeOutSeconds = .12f;
    private float opacity, idleTime;

    private void OnDisable() => opacity = idleTime = 0f;

    public void Show(Vector3 pivot, Vector2 axis, float range, Vector2? point)
    {
        idleTime = 0f;
        opacity = Mathf.MoveTowards(opacity, 1f, Time.deltaTime / FadeInSeconds);
        Draw(pivot, axis, range, point);
    }

    public void FadeOut(Vector3 pivot, Vector2 axis, float range)
    {
        idleTime += Time.deltaTime;
        if (idleTime > HoldSeconds)
            opacity = Mathf.MoveTowards(opacity, 0f, Mathf.Min(Time.deltaTime, idleTime - HoldSeconds) / FadeOutSeconds);
        if (opacity <= 0f) gameObject.SetActive(false);
        else Draw(pivot, axis, range, null);
    }

    private void Draw(Vector3 pivot, Vector2 axis, float range, Vector2? point)
    {
        if (view == null) view = GetComponent<SpriteRenderer>();
        properties ??= new MaterialPropertyBlock();
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        const float margin = .55f;
        float angle = RifleBullet.HalfAngle * Mathf.Deg2Rad;
        float width = range + 2f * margin;
        float height = 2f * (range * Mathf.Sin(angle) + margin);
        transform.SetPositionAndRotation(pivot + (Vector3)axis * (.5f * range),
            Quaternion.Euler(0f, 0f, PlayerController.AimAngle(axis)));
        transform.localScale = new Vector3(width, height, 1f);
        Vector2 offset = point.GetValueOrDefault() - (Vector2)pivot;
        properties.SetVector(Sector, new Vector4(width, height, range, angle));
        properties.SetVector(Mark, new Vector4(Vector2.Dot(offset, axis),
            Vector2.Dot(offset, Vector2.Perpendicular(axis)), point.HasValue ? 1f : 0f, Mathf.SmoothStep(0f, 1f, opacity)));
        view.SetPropertyBlock(properties);
    }
}
