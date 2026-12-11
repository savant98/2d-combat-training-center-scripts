using System;
using UnityEngine;

/// <summary>
/// 폐광 최종 아트 Sprite 한 장(폐광 3차 B4). 상태별 그림(State 0..n−1)과 그 거울 짝(_M)을 들고, 부모가 거울 반전(행렬식 &lt; 0)이면
/// _M 그림 + flipX로 빛 방향(왼쪽 위)을 지킨다. 거울 짝이 비면 같은 그림 + flipX만 쓴다(하역 화면 글자처럼 거울에서도 뒤집히지 않아야 하는 그림).
/// 시설 코드는 State만 바꾼다(몸체·발광 그림을 통째로 교체 — 덧층 누적 없음). 이동·회전은 부모 노드가 맡는다(Scale 늘이기 없음).
/// </summary>
[DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
public sealed class MineArtSprite : MonoBehaviour
{
    [SerializeField, Tooltip("상태별 정방향 그림.")] private Sprite[] normal = Array.Empty<Sprite>();
    [SerializeField, Tooltip("상태별 거울 그림(_M — 피벗 x = 1 − 원본). 비면 정방향 그림 + flipX.")] private Sprite[] mirrored = Array.Empty<Sprite>();
    [SerializeField, Min(0)] private int state;

    private SpriteRenderer target;
    private bool applied;
    private bool shownMirror;

    /// <summary>지금 상태(0 ~ StateCount − 1). 바꾸면 바로 그림을 고른다.</summary>
    public int State
    {
        get => state;
        set
        {
            value = Mathf.Clamp(value, 0, Mathf.Max(0, normal.Length - 1));
            if (value == state && applied) return;
            state = value;
            Apply();
        }
    }

    public int StateCount => normal.Length;
    public SpriteRenderer Renderer => target != null ? target : target = GetComponent<SpriteRenderer>();

    /// <summary>부모까지 합친 거울 반전 여부(월드 행렬 2×2 행렬식 &lt; 0).</summary>
    public bool Mirrored
    {
        get
        {
            var m = transform.localToWorldMatrix;
            return m.m00 * m.m11 - m.m01 * m.m10 < 0f;
        }
    }

    /// <summary>상태 i의 그림(거울이면 _M 짝 — 없으면 정방향).</summary>
    public Sprite SpriteFor(int i, bool mirror)
    {
        if (normal.Length == 0) return null;
        i = Mathf.Clamp(i, 0, normal.Length - 1);
        return mirror && i < mirrored.Length && mirrored[i] != null ? mirrored[i] : normal[i];
    }

    private void OnEnable() => Apply();

    private void LateUpdate()
    {
        if (!applied || Mirrored != shownMirror) Apply();
    }

    /// <summary>지금 상태·거울에 맞게 그림과 flipX를 고른다(시설 코드·생성 도구·검사가 부른다).</summary>
    public void Apply()
    {
        var r = Renderer;
        if (r == null || normal.Length == 0) return;
        bool mirror = Mirrored;
        var sprite = SpriteFor(state, mirror);
        if (r.sprite != sprite) r.sprite = sprite;
        r.flipX = mirror;
        shownMirror = mirror;
        applied = true;
    }
}
