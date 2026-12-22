using System.Collections.Generic;
using UnityEngine;

// 어둠과 관계없이 보이는 표시 층(2026-12-23 사용자: 구 로비·폐광에서 Player의 모든 기술과 적 쉴드 발광이 광원과 관계없이 보이게).
// URP Rendering Layer 1번(TagManager 이름 'AboveDarkness')을 켠 Renderer만 DarknessPass가 따로 한 번 더 그려, 화면 어둠이 깎은 만큼 되돌린다.
// 정렬 레이어·GameObject Layer는 바꾸지 않으므로 앞뒤 관계와 충돌은 그대로이고, 어둠이 없는 맵에서는 이 비트를 아무도 읽지 않는다.
// 켜는 방법은 세 가지다.
// - Prefab으로 만드는 기술 효과·탄·드론: Renderer의 Rendering Layer Mask에 저장해 둔다(tools/Unity/AboveDarknessSetup이 켜고, 빠진 것을 찾는다).
// - 코드로 만드는 Renderer: 만드는 자리에서 Include를 부른다.
// - Player 자식(무기·궤적·기술이 붙이는 외형): 어둠을 쓰는 동안 RefreshPlayer가 찾아 켠다.
// Player 몸(Circle·Hub)과 적 몸·지형은 지금처럼 빛을 받는다. 적 체력바 같은 World Space Canvas는 DarknessRenderer.ProtectCanvas를 쓴다.
public static class AboveDarkness
{
    public const int LayerIndex = 1;
    public const string LayerName = "AboveDarkness";
    public const uint Mask = 1u << LayerIndex;

    // 자식 수가 그대로인 채 바뀐 것도 놓치지 않게 다시 찾는 간격(프레임)
    private const int RescanFrames = 30;

    private static readonly List<Renderer> found = new();
    private static PlayerController player;
    private static Renderer bodyGear, bodyHub;
    private static int childCount;
    private static int nextScanFrame;

    public static bool Contains(Renderer renderer) => renderer != null && (renderer.renderingLayerMask & Mask) != 0;

    /// <summary>이 Renderer를 어둠 위에 보이게 한다. 이미 켜져 있으면 아무 일도 하지 않는다.</summary>
    public static void Include(Renderer renderer)
    {
        if (renderer != null && (renderer.renderingLayerMask & Mask) == 0)
            renderer.renderingLayerMask |= Mask;
    }

    /// <summary>다음에 그릴 때 Player 자식을 다시 찾게 한다(연출이 바꿔 둔 마스크를 되돌린 뒤 등).</summary>
    public static void RequestPlayerScan() => nextScanFrame = 0;

    // 어둠을 그리기 직전에 부른다(DarknessRenderer). Player가 바뀌었거나 자식 수가 달라졌거나 RescanFrames가 지났을 때만 찾는다.
    internal static void RefreshPlayer()
    {
        var manager = GameManager.Instance;
        var current = manager != null ? manager.Player : null;
        if (current == null)
            return;

        int count = current.transform.hierarchyCount;
        if (current == player && count == childCount && Time.frameCount < nextScanFrame)
            return;

        if (current != player)
        {
            player = current;
            var model = current.animator != null ? current.animator.transform : null;
            bodyGear = BodyPart(model, "Circle");
            bodyHub = BodyPart(model, "Hub");
        }

        childCount = count;
        nextScanFrame = Time.frameCount + RescanFrames;

        // 몸과, 몸 재질을 그대로 써서 그 자리에 다시 그리는 복제(라이플 기어)는 몸과 같은 색으로 남게 뺀다.
        Material gear = bodyGear != null ? bodyGear.sharedMaterial : null;
        Material hub = bodyHub != null ? bodyHub.sharedMaterial : null;
        current.GetComponentsInChildren(true, found);
        foreach (var renderer in found)
        {
            var material = renderer.sharedMaterial;
            if (material != null && (material == gear || material == hub))
                continue;

            Include(renderer);
        }

        found.Clear();
    }

    internal static void ResetStatics()
    {
        found.Clear();
        player = null;
        bodyGear = bodyHub = null;
        childCount = 0;
        nextScanFrame = 0;
    }

    private static Renderer BodyPart(Transform model, string name)
    {
        var part = model != null ? model.Find(name) : null;
        return part != null ? part.GetComponent<Renderer>() : null;
    }
}
