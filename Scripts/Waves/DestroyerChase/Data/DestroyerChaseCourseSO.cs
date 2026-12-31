using UnityEngine;

/// <summary>
/// 추격전 코스 에셋. 지형·동선·특수 구간은 편집기 메뉴 Tools/Training/파괴자 추격전 코스 다시 만들기(DestroyerChaseCourseAuthoring)가 만든다.
/// 층별 배경·Prop을 정하기 전까지 지형은 검은 더미 블록으로 보인다.
/// </summary>
[CreateAssetMenu(menuName = "Training/Destroyer Chase Course", fileName = "DestroyerChaseCourse")]
public sealed class DestroyerChaseCourseSO : ScriptableObject
{
    public DestroyerChaseCourse course = new DestroyerChaseCourse();
}
