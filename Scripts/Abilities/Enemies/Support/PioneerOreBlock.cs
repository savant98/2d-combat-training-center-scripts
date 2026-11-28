using UnityEngine;

// 파이오니어 드릴 찌르기의 광석 구조물(2026-11-29). 보스와 같은 발광 선화(Blender 렌더)로 그린 강철 틀 광석 덩어리다.
// - 예고: 떨어질 자리에 실루엣(얇은 발광 윤곽)이 깜빡인다.
// - 낙하: 위에서 빠르게 떨어져(가속) 바닥에 꽂힌다. 판정·파편은 패턴이 맡고 이 컴포넌트는 표시만 한다.
// 충돌체는 없다(지형이 아니다 — 보스 모터·Player 이동에 영향을 주지 않는다).
public sealed class PioneerOreBlock : MonoBehaviour
{
    [SerializeField] private Transform body;
    [SerializeField] private SpriteRenderer[] bodyRenderers;
    [SerializeField] private SpriteRenderer ghost;
    [Tooltip("구조물 크기(칸, 가로 x 세로). 바닥 가운데가 원점이다.")]
    [SerializeField] private Vector2 size = new(2f, 3.2f);
    [SerializeField, Min(0f)] private float ghostIntensity = 2.2f;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private MaterialPropertyBlock block;
    private float ghostAge;

    public Vector2 Size => size;
    public bool IsLanded { get; private set; }
    public bool IsVisible => gameObject.activeSelf && body != null && body.gameObject.activeSelf;
    public Vector2 FloorPoint => transform.position;

    private void Awake() => block = new MaterialPropertyBlock();

    /// <summary>떨어질 자리(바닥 가운데, 월드)에 예고 실루엣을 켠다.</summary>
    public void ShowGhost(Vector2 floorPoint)
    {
        transform.position = new Vector3(floorPoint.x, floorPoint.y, transform.position.z);
        gameObject.SetActive(true);
        IsLanded = false;
        ghostAge = 0f;
        if (body != null) body.gameObject.SetActive(false);
        if (ghost != null) ghost.enabled = true;
        SetGhost(0f);
    }

    /// <summary>예고 실루엣 깜빡임(패턴이 매 프레임 부른다).</summary>
    public void TickGhost(float dt)
    {
        ghostAge += dt;
        float pulse = .55f + .45f * Mathf.Abs(Mathf.Sin(ghostAge * 15f));
        SetGhost(ghostIntensity * Mathf.Clamp01(ghostAge / .12f) * pulse);
    }

    /// <summary>낙하 진행(0 = 위, 1 = 바닥). 가속하며 떨어진다.</summary>
    public void SetFall(float k, float dropHeight)
    {
        k = Mathf.Clamp01(k);
        if (body != null)
        {
            if (!body.gameObject.activeSelf) body.gameObject.SetActive(true);
            body.localPosition = new Vector3(0f, dropHeight * (1f - k * k), 0f);
        }
        SetGhost(ghostIntensity * (1f - k));
    }

    public void Land()
    {
        IsLanded = true;
        if (body != null) { body.gameObject.SetActive(true); body.localPosition = Vector3.zero; }
        if (ghost != null) ghost.enabled = false;
    }

    public void Hide()
    {
        IsLanded = false;
        gameObject.SetActive(false);
    }

    private void SetGhost(float value)
    {
        if (ghost == null) return;
        if (block == null) block = new MaterialPropertyBlock();
        ghost.enabled = value > .001f;
        if (!ghost.enabled) return;
        ghost.GetPropertyBlock(block);
        block.SetFloat(IntensityId, value);
        ghost.SetPropertyBlock(block);
    }
}
