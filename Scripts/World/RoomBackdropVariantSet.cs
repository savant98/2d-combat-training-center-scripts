using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 시차 배경 Prefab 안의 변형 묶음 중 하나만 켠다(던전 방 템플릿의 DungeonRoomTemplateSO.backdropVariant).
/// - 묶음은 Prefab에 미리 모두 들어 있고 SetActive로만 켜고 끈다. 방을 바꿀 때 새로 만들거나 할당하지 않는다.
/// - 같은 배경의 사본이 여럿이다(원본 배경, WaveRoomBackdrop 반복 모듈, 잡기 연출 대체 사본). 고른 번호는 정적 값 하나로 두고
///   켜져 있는 모든 사본에 같게 적용하며, 나중에 켜지는 사본은 OnEnable에서 같은 번호로 맞춘다.
/// - 깊이 밴드(LobbyBackdropDepth) 캡처 층과 Animator는 Prefab 루트·층 개체에 그대로 있고, 각 층 안의 변형 묶음만 바뀐다.
/// - 변형 번호 0(기본)과 범위 밖 번호는 defaultVariant를 켠다. 이 컴포넌트가 없는 배경(다른 테마)은 아무것도 바뀌지 않는다.
/// </summary>
[DisallowMultipleComponent]
public sealed class RoomBackdropVariantSet : MonoBehaviour
{
    [Serializable]
    public struct Variant
    {
        [Tooltip("변형 이름(표시·검사용).")]
        public string name;
        [Tooltip("이 변형에서만 켜는 자식 묶음(층마다 하나씩).")]
        public GameObject[] groups;
    }

    [Tooltip("변형 목록. 변형 번호 1이 첫 항목이다.")]
    [SerializeField] private Variant[] variants = Array.Empty<Variant>();
    [Tooltip("번호 0(기본)이나 범위 밖 번호일 때 켤 변형 번호(1부터).")]
    [SerializeField, Min(1)] private int defaultVariant = 1;

    // 켜져 있는 사본(OnEnable에 넣고 OnDisable에 뺀다). 개수는 반복 모듈 수 정도라 선형 탐색으로 충분하다.
    private static readonly List<RoomBackdropVariantSet> enabledSets = new();
    private static int selected;
    // 이 사본에 지금 켜 둔 변형의 배열 위치(-1 = 아직 맞추지 않음). 복제(Instantiate)된 사본은 -1에서 시작해 켜질 때 다시 맞춘다.
    private int appliedIndex = -1;

    /// <summary>지금 고른 변형 번호(0 = 기본).</summary>
    public static int Selected => selected;
    public int VariantCount => variants != null ? variants.Length : 0;
    /// <summary>이 사본에 켜 둔 변형 번호(1부터, 0 = 아직 맞추지 않음).</summary>
    public int AppliedVariant => appliedIndex + 1;
    public int DefaultVariant => defaultVariant;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        enabledSets.Clear();
        selected = 0;
    }

    /// <summary>변형 번호를 고르고 켜져 있는 모든 사본에 적용한다. 꺼져 있는 사본은 다시 켜질 때 맞춘다.</summary>
    public static void Select(int variant)
    {
        selected = Mathf.Max(0, variant);
        for (int i = 0; i < enabledSets.Count; i++) enabledSets[i].SetVariant(selected);
    }

    private void OnEnable()
    {
        if (!enabledSets.Contains(this)) enabledSets.Add(this);
        SetVariant(selected);
    }

    private void OnDisable() => enabledSets.Remove(this);

    /// <summary>이 사본에서 변형 번호 하나의 묶음만 켠다(0·범위 밖 = 기본 변형). 이미 켜 둔 변형이면 아무것도 하지 않는다.</summary>
    public void SetVariant(int variant)
    {
        int count = VariantCount;
        if (count == 0) return;
        int index = variant >= 1 && variant <= count ? variant - 1 : Mathf.Clamp(defaultVariant - 1, 0, count - 1);
        if (index == appliedIndex) return;
        appliedIndex = index;
        for (int i = 0; i < count; i++)
        {
            var groups = variants[i].groups;
            if (groups == null) continue;
            bool on = i == index;
            for (int g = 0; g < groups.Length; g++)
                if (groups[g] != null && groups[g].activeSelf != on) groups[g].SetActive(on);
        }
    }

    /// <summary>Editor 생성 도구가 변형 목록을 채운다(실행 중에는 쓰지 않는다).</summary>
    public void Define(Variant[] list, int fallback)
    {
        variants = list ?? Array.Empty<Variant>();
        defaultVariant = Mathf.Max(1, fallback);
        appliedIndex = -1;
    }

    /// <summary>변형 하나의 묶음 목록(검사용). 범위 밖이면 빈 배열.</summary>
    public GameObject[] GroupsOf(int variant)
        => variants != null && variant >= 1 && variant <= variants.Length && variants[variant - 1].groups != null
            ? variants[variant - 1].groups : Array.Empty<GameObject>();

    /// <summary>변형 하나의 이름(검사용). 범위 밖이면 빈 문자열.</summary>
    public string NameOf(int variant)
        => variants != null && variant >= 1 && variant <= variants.Length ? variants[variant - 1].name ?? "" : "";
}
