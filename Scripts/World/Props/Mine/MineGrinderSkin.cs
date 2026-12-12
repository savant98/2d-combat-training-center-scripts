using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 분쇄기 바닥(PropMineGrinderFloor)의 폐광 하우징 덧층(폐광 3차 B5 — 아트 A안).
/// 빌린 공용 분쇄기 몸체(ChasingGrinderBody)의 설치 외곽(FixedCasing — Throat·Frame 6개) Renderer만 빌린 동안 끄고,
/// 참호 윗면 가운데(분쇄선)를 원점으로 끝 조각·실 빔 타일·보강판·뒤판 타일·칼라·안내 봉 Sprite를 폭에 맞춰 붙인다.
/// 몸체를 돌려주기 전(Detach)에 끈 Renderer를 원래대로 켠다 — 추격 분쇄기·분쇄 투입구가 같은 몸체를 그대로 다시 빌린다.
/// 공용 몸체의 메시·작동부(날·원판·드릴)는 건드리지 않는다. 길이는 Tiled size.x로만 맞춘다(Scale 늘이기 없음).
/// 3차 누락 보완 B2(2026-12-12 사용자 결정 — 폐광 물체의 흰 발광 전면 취소, 함정은 붉은 발광 유지): 빌린 동안 작동부의 흰 세부 재질(detailSource)만
/// 어두운 강철 세부 재질(detailDim)로 바꾸고, 돌려주기 전에 원래 재질로 되돌린다(붉은 날·드릴은 그대로).
/// </summary>
[DisallowMultipleComponent]
public sealed class MineGrinderSkin : MonoBehaviour
{
    [Serializable]
    public struct Part
    {
        public Sprite body;
        [Tooltip("발광 그림(비면 발광 Renderer를 두지 않는다).")] public Sprite emit;
        public int order;
    }

    /// <summary>발광은 몸체와 같은 정렬 순서에 두고 카메라 쪽으로 이만큼 당긴다(같은 순서끼리는 카메라 거리로 정렬 → 몸체 바로 위).</summary>
    public const float EmitLift = .001f;

    [SerializeField] private Part endLeft, endRight, sillTile, sillStiff, backTile, collarSaw, collarJoint, guideRod;
    [SerializeField] private Material bodyMaterial;
    [SerializeField] private Material emitMaterial;
    [SerializeField, Tooltip("공용 분쇄기 설치 외곽과 같은 정렬 층(앞 3~5 · 뒤 −6~−5, 안개 −1).")] private string sortingLayer = "Default";
    [SerializeField, Tooltip("실 빔 타일이 참호 끝에서 안쪽으로 들어와 시작하는 거리(칸) — 끝 조각이 0.0583칸 겹쳐 덮는다.")] private float sillInset = .6028f - .0583f;
    [SerializeField, Tooltip("안내 봉이 참호 양 끝에서 안쪽으로 들어오는 거리(칸).")] private float rodInset = .05f;
    [SerializeField, Tooltip("보강판·칼라 간격 = 폭 / n, n = clamp(round(폭 / 이 값), 2, 24) — 몸체 톱날 배치와 같다.")] private float sawPitch = 2.6f;
    [SerializeField, Tooltip("빌린 몸체 작동부에서 바꿀 흰 세부 재질(공용 MachineDetail). 비우면 바꾸지 않는다.")] private Material detailSource;
    [SerializeField, Tooltip("빌린 동안 흰 세부 대신 쓸 어두운 강철 세부 재질(빛 밖에서는 보이지 않음).")] private Material detailDim;

    private Transform root;
    private readonly List<SpriteRenderer> pool = new();
    private readonly List<(Renderer renderer, bool enabled)> hidden = new();
    private readonly List<Renderer> dimmed = new();
    private int poolCursor;

    /// <summary>덧층을 입힌 상태인지(검사용).</summary>
    public bool Attached { get; private set; }
    /// <summary>지금 보이는 Sprite 수(몸체 + 발광, 검사용).</summary>
    public int ShownCount => Attached ? poolCursor : 0;
    /// <summary>덧층 Sprite의 부모(없으면 null, 검사용).</summary>
    public Transform Root => root;

    /// <summary>빌린 몸체에 덧층을 입힌다. topCenter = 참호 윗면 가운데(이 Prop 기준 좌표), span = 폭(칸). 몸체 Fit·SetFixedMode 뒤에 부른다.</summary>
    public void Attach(ChasingGrinderBody body, Vector2 topCenter, float span)
    {
        Detach();
        if (body == null || span <= 0f) return;
        HideCasing(body);
        DimDetails(body);
        EnsureRoot();
        root.localPosition = topCenter;
        root.localRotation = Quaternion.identity;
        poolCursor = 0;
        float half = span * .5f;
        int n = Mathf.Clamp(Mathf.RoundToInt(span / sawPitch), 2, 24);
        float pitch = span / n;

        Place(backTile, -half, span);
        for (int i = 0; i < n; i++) Place(collarSaw, -half + pitch * (i + .5f));
        for (int j = 1; j < n; j++) Place(collarJoint, -half + pitch * j);
        Place(guideRod, -half + rodInset);
        Place(guideRod, half - rodInset);
        Place(sillTile, -half + sillInset, Mathf.Max(.01f, span - 2f * sillInset));
        Place(endLeft, -half);
        Place(endRight, half);
        for (int i = 0; i < n; i++) Place(sillStiff, -half + pitch * (i + .5f));
        for (int i = poolCursor; i < pool.Count; i++) pool[i].gameObject.SetActive(false);
        root.gameObject.SetActive(true);
        Attached = true;
    }

    /// <summary>덧층을 숨기고 몸체 설치 외곽 Renderer를 원래대로 켠다(몸체를 돌려주기 전에 부른다).</summary>
    public void Detach()
    {
        foreach (var (renderer, enabled) in hidden)
            if (renderer != null) renderer.enabled = enabled;
        hidden.Clear();
        foreach (var renderer in dimmed)
            if (renderer != null) renderer.sharedMaterial = detailSource;
        dimmed.Clear();
        if (root != null) root.gameObject.SetActive(false);
        Attached = false;
    }

    private void OnDisable() => Detach();

    private void HideCasing(ChasingGrinderBody body)
    {
        var casing = body.FixedCasing;
        if (casing == null) return;
        foreach (var renderer in casing.GetComponentsInChildren<Renderer>(true))
        {
            hidden.Add((renderer, renderer.enabled));
            renderer.enabled = false;
        }
    }

    // 설치 외곽(끈 Renderer)을 뺀 작동부에서 흰 세부 재질만 바꾼다. 한 Renderer에 재질 하나인 공용 몸체 메시라 sharedMaterial로 충분하다.
    private void DimDetails(ChasingGrinderBody body)
    {
        if (detailSource == null || detailDim == null) return;
        foreach (var renderer in body.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.sharedMaterial != detailSource) continue;
            dimmed.Add(renderer);
            renderer.sharedMaterial = detailDim;
        }
    }

    private void EnsureRoot()
    {
        if (root != null) return;
        var node = new GameObject("MineGrinderSkin") { layer = gameObject.layer };
        root = node.transform;
        root.SetParent(transform, false);
    }

    private void Place(Part part, float x, float tiledWidth = -1f)
    {
        if (part.body == null) return;
        Add(part.body, bodyMaterial, part.order, new Vector3(x, 0f, 0f), tiledWidth);
        if (part.emit != null) Add(part.emit, emitMaterial, part.order, new Vector3(x, 0f, -EmitLift), tiledWidth);
    }

    private void Add(Sprite sprite, Material material, int order, Vector3 at, float tiledWidth)
    {
        SpriteRenderer renderer;
        if (poolCursor < pool.Count) renderer = pool[poolCursor];
        else
        {
            var node = new GameObject("Part") { layer = gameObject.layer };
            node.transform.SetParent(root, false);
            renderer = node.AddComponent<SpriteRenderer>();
            pool.Add(renderer);
        }
        poolCursor++;
        renderer.gameObject.SetActive(true);
        renderer.sprite = sprite;
        renderer.sharedMaterial = material;
        renderer.sortingLayerName = sortingLayer;
        renderer.sortingOrder = order;
        renderer.transform.localPosition = at;
        if (tiledWidth > 0f)
        {
            renderer.drawMode = SpriteDrawMode.Tiled;
            renderer.tileMode = SpriteTileMode.Continuous;
            renderer.size = new Vector2(tiledWidth, sprite.rect.height / sprite.pixelsPerUnit);
        }
        else renderer.drawMode = SpriteDrawMode.Simple;
    }
}
