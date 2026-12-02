using System.Collections.Generic;
using UnityEngine;

// Fencer(펜서)의 공격 조합(콤보)을 개체마다 진행한다.
// - FencerEngagementRuleSO가 거리에 맞는 조합을 골라 첫 단계를 시작할 때 Begin으로 알려 준다(규칙 SO는 여러 개체가 공유하므로 진행 상태는 여기 둔다).
// - 각 단계 패턴이 정상으로 끝나면(OnStop, 정지가 아님) StepFinished를 부르고, 다음 단계를 쿨타임 무시 예약(AiBrain.ForceNextAbility)으로 바로 잇는다.
//   AiAbility는 OnStop에서 후속 예약을 해도 이번 종료를 한 번만 기록한다.
// - 정지(등장·사망·Pool 반환), 쓰러짐(사망 처리기가 바로 Pool로 돌려보내지 않는 Wave 종류 포함), 예상과 다른 패턴의 종료,
//   마지막 단계 종료 때 조합을 끝낸다. 그다음 선택은 규칙이 다시 정한다(보통 간 보기).
// - 시작한 단계 패턴 키를 최근 HistoryLimit개까지 기록한다(2026-12-03 10차). 규칙이 '마지막 2연타 뒤 돌진 찌르기 횟수'를 세어
//   근접 차례를 정할 때 쓴다. 조합이 끝나도 남기고, 전투를 벗어날 때(규칙의 ResetHistory)와 등장·Pool 반환 때만 지운다.
public sealed class FencerComboRunner : MonoBehaviour
{
    private const int HistoryLimit = 16;

    private AiBrain brain;
    private EnemyController controller;
    private string[] steps;
    private int next;
    private readonly List<string> history = new();

    /// <summary>진행 중인 조합 이름(없으면 null).</summary>
    public string CurrentCombo { get; private set; }
    /// <summary>마지막으로 시작한 조합 이름(같은 조합이 연달아 나오지 않게 규칙이 참고한다).</summary>
    public string LastCombo { get; private set; }
    public bool Active => steps != null;
    /// <summary>검증용: 조합을 시작한 횟수와 이번 조합에서 실행한 단계 수.</summary>
    public int StartedCount { get; private set; }
    public int StepsRun => steps != null ? next : 0;

    private void Awake()
    {
        brain = GetComponent<AiBrain>();
        controller = GetComponent<EnemyController>();
    }

    private bool IsDown => controller != null && controller.Health != null && controller.Health.currentHP <= 0f;
    private void OnEnable() { Clear(); ResetHistory(); }
    private void OnDisable() { Clear(); ResetHistory(); }

    /// <summary>조합을 시작한다. 첫 단계는 지금 시작되는 패턴이고, 다음 단계부터 이 컴포넌트가 잇는다.</summary>
    public void Begin(string comboName, string[] comboSteps)
    {
        if (comboSteps == null || comboSteps.Length == 0) { Clear(); return; }
        steps = comboSteps;
        next = 1;
        CurrentCombo = comboName;
        LastCombo = comboName;
        StartedCount++;
        Record(comboSteps[0]);
    }

    /// <summary>마지막 resetKey 단계 뒤에 key 단계를 시작한 횟수(예: 마지막 2연타 뒤 돌진 찌르기 횟수). 기록은 최근 HistoryLimit개까지다.</summary>
    public int CountSince(string key, string resetKey)
    {
        int count = 0;
        for (int i = history.Count - 1; i >= 0; i--)
        {
            if (history[i] == resetKey) break;
            if (history[i] == key) count++;
        }
        return count;
    }

    /// <summary>단계 기록을 지운다(전투를 벗어날 때 규칙이, 등장·Pool 반환 때 이 컴포넌트가 부른다).</summary>
    public void ResetHistory() => history.Clear();

    private void Record(string key)
    {
        history.Add(key);
        if (history.Count > HistoryLimit) history.RemoveAt(0);
    }

    /// <summary>Fencer 패턴이 끝날 때 부른다. paused면(정지·사망) 조합을 끝낸다.</summary>
    public void StepFinished(AiAbility ability, bool paused)
    {
        if (steps == null || ability == null) return;
        // 정지되었거나, 쓰러졌거나, 지금 끝난 패턴이 이번 단계가 아니면(다른 경로로 끼어든 패턴) 조합을 끝낸다.
        if (paused || IsDown || next - 1 >= steps.Length || steps[next - 1] != ability.AbilityKey || next >= steps.Length)
        {
            Clear();
            return;
        }
        if (brain == null) brain = GetComponent<AiBrain>();
        var nextAbility = brain != null ? brain.GetAbilityByKey(steps[next]) : null;
        next++;
        if (nextAbility == null || !nextAbility.isActiveAndEnabled) { Clear(); return; }
        Record(nextAbility.AbilityKey);
        brain.ForceNextAbility(nextAbility, true);
    }

    public void Clear()
    {
        steps = null;
        next = 0;
        CurrentCombo = null;
    }
}
