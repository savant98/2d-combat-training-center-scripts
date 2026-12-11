using UnityEngine;

/// <summary>건너뛸 수 있는 연출(컷씬)이 내주는 읽기 전용 상태.</summary>
public interface ISkippableCinematic
{
    /// <summary>지금 건너뛰기를 받을 수 있는지.</summary>
    bool SkipAvailable { get; }
    /// <summary>건너뛰기 안내 낱말.</summary>
    string SkipLabel { get; }
}

/// <summary>
/// 지금 재생 중인 건너뛸 수 있는 연출 하나를 알려 주는 등록소(2026-12-10 폐광 3차 G1 — 형만 두고, 등록하는 연출은 뒤 단계에서 붙는다).
/// 연출이 시작할 때 Register, 끝날 때 Unregister한다. 마지막에 등록한 연출이 Current이고, 지금 등록된 연출이 아닌 개체의 Unregister는 무시한다.
/// UI는 Current만 읽는다(파괴된 Unity 개체는 없는 것으로 본다). 도메인 재로드 없이 Play에 들어가도 이전 값이 남지 않게 SubsystemRegistration에서 비운다.
/// </summary>
public static class CinematicSkip
{
    private static ISkippableCinematic current;

    /// <summary>지금 등록된 연출(없으면 null).</summary>
    public static ISkippableCinematic Current
    {
        get
        {
            if (current is UnityEngine.Object unityObject && unityObject == null) current = null;
            return current;
        }
    }

    /// <summary>owner를 지금 연출로 등록한다(null이면 무시).</summary>
    public static void Register(ISkippableCinematic owner)
    {
        if (owner == null) return;
        current = owner;
    }

    /// <summary>owner가 지금 등록된 연출이면 등록을 푼다.</summary>
    public static void Unregister(ISkippableCinematic owner)
    {
        if (owner != null && ReferenceEquals(current, owner)) current = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => current = null;
}
