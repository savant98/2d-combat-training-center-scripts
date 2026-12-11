using System;
using UnityEngine;

/// <summary>
/// 폐광 회전 톱날(공용 RotatingSawCell의 폐광 Variant — MineRotatingSawCell) 하우징 덧층(폐광 3차 B5 — 아트 A안).
/// 받침·기어·팔·허브 자리 표시 Renderer는 Variant에서 꺼 두고 Sprite로 바꾼다. 이 컴포넌트는 팔 길이(WaveRotatingSaw.ArmLength — 배치 설정)에 맞춰
/// 팔 타일 Tiled size.x(= 길이 − 팔 시작)와 팔 끝 위치를 바꾸고, 팔 길이가 짧으면(&lt; 1.5) 받침 발광을 외곽 번짐 없는 그림으로 고른다.
/// 회전은 공용 톱날(Rotor·구동 기어)이 그대로 맡는다 — Scale 늘이기 없음.
/// </summary>
[DisallowMultipleComponent]
public sealed class MineSawSkin : MonoBehaviour
{
    [SerializeField] private WaveRotatingSaw saw;
    [SerializeField, Tooltip("팔 타일(팔마다 몸체·발광 — Tiled, 팔 시작에 피벗).")] private SpriteRenderer[] armTiles = Array.Empty<SpriteRenderer>();
    [SerializeField, Tooltip("팔 끝 조각(팔마다 — 팔 길이 자리로 옮긴다).")] private Transform[] armEnds = Array.Empty<Transform>();
    [SerializeField, Tooltip("팔 타일이 축에서 시작하는 거리(칸).")] private float armStart = .1f;
    [SerializeField] private SpriteRenderer mountEmit;
    [SerializeField] private Sprite mountEmitLong;
    [SerializeField] private Sprite mountEmitShort;
    [SerializeField, Tooltip("팔 길이가 이보다 짧으면 받침 발광을 짧은 팔 그림으로 고른다.")] private float shortBelow = 1.5f;

    private float shown = -1f;

    /// <summary>마지막으로 맞춘 팔 길이(검사용, 아직 없으면 −1).</summary>
    public float ShownLength => shown;

    private void OnEnable() => shown = -1f;

    private void LateUpdate()
    {
        if (saw == null) return;
        float length = saw.ArmLength;
        if (length > 0f && !Mathf.Approximately(length, shown)) Apply(length);
    }

    /// <summary>팔 길이에 맞춰 팔 타일 길이·팔 끝 위치·받침 발광 그림을 고른다(생성 도구·검사도 부른다).</summary>
    public void Apply(float length)
    {
        shown = length;
        foreach (var tile in armTiles)
            if (tile != null) tile.size = new Vector2(Mathf.Max(.01f, length - armStart), tile.size.y);
        foreach (var end in armEnds)
            if (end != null) end.localPosition = new Vector3(length, 0f, end.localPosition.z);
        if (mountEmit != null) mountEmit.sprite = length < shortBelow ? mountEmitShort : mountEmitLong;
    }
}
