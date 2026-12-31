using UnityEngine;

public sealed partial class DungeonFieldTerminal
{
    // 각개전투 전용 화면도 공용 단말기의 배경·일시정지·입력·확인 상태를 그대로 사용한다.
    internal RectTransform LiftScreen => fitRect;

    internal void PresentLift(bool active)
    {
        if (terminalGroup == null) return;
        terminalGroup.alpha = active ? 0 : Mathf.Clamp01(progress*5);
        terminalGroup.blocksRaycasts = !active && isOpen && !isClosing && !transitioning;
    }
}
