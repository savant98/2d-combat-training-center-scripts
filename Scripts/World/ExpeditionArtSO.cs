using UnityEngine;

/// <summary>공용 발판과 추가 임무 연출이 같은 원본을 참조한다.</summary>
public sealed class ExpeditionArtSO : ScriptableObject
{
    public Transform checklist;
    public Sprite medal;
    public Sprite entryBase, entrySlide, entryIris;
    public Sprite returnBase, returnSlide, returnIris;
    public Sprite beam, aura, arrow;

    private static ExpeditionArtSO shared;
    public static ExpeditionArtSO Shared => shared != null ? shared :
        shared = Resources.Load<ExpeditionArtSO>("Training/ExpeditionArt");
}
