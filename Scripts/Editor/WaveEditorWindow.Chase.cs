using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Wave 격자 Tool — 최종훈련 추격 설정(2026-12-08).
// 던전 설정의 '추격 규칙'(DungeonChaseRulesSO)을 고르고 그 자리에서 고친다(서버 방어 규칙과 같은 인라인 편집 방식 — 공유 에셋).
// 규칙을 연결하면 첫 클리어 방 수가 문턱에 닿을 때 파괴되지 않는 추적자가 방 단위로 Player를 쫓는다(잠긴 방은 문을 부수고 들어와 잠금을 푼다, 휴식 방은 안전).
public partial class WaveEditorWindow
{
    private SerializedObject dungeonChaseSerialized;
    [SerializeField] private bool dungeonChaseFoldout = true;

    private static readonly Dictionary<string, string> dungeonChaseLabels = new Dictionary<string, string>
    {
        { "pursuerPrefab", "추적자 Prefab" },
        { "activateAfterFirstClears", "활성화 첫 클리어 수" },
        { "spawnDistanceRooms", "출발 거리(방)" },
        { "activationAlertSeconds", "활성화 알림(초)" },
        { "roomTraverseSeconds", "방 하나 지나는 시간(초)" },
        { "berserkRoomTraverseSeconds", "광폭 — 방 하나 지나는 시간(초)" },
        { "followDelaySeconds", "뒤따라 들어오기까지(초)" },
        { "berserkFollowDelaySeconds", "광폭 — 뒤따라 들어오기까지(초)" },
        { "doorWarningSeconds", "출입구 경고(초)" },
        { "berserkDoorWarningSeconds", "광폭 — 출입구 경고(초)" },
        { "breachSeconds", "잠긴 문 두드리는 시간(초)" },
        { "berserkBreachSeconds", "광폭 — 잠긴 문 두드리는 시간(초)" },
        { "breachImpactInterval", "두드림 간격(초)" },
        { "restRoomsAreSafe", "휴식 방은 안전 구역" },
        { "safeRoomGiveUpSeconds", "안전 구역 앞 대기 포기(초)" },
        { "activationFeedback", "활성화 연출" },
        { "doorWarningFeedback", "출입구 경고 연출" },
        { "breachImpactFeedback", "두드림 연출" },
        { "breachBreakFeedback", "문 부숨 연출" },
        { "caughtFeedback", "붙잡힘 연출" },
        { "doorWarningPrefab", "출입구 경고등 Prefab" },
    };

    private void DungeonChaseGui(SerializedProperty settings)
    {
        var property = settings?.FindPropertyRelative("chase");
        if (property == null) return;
        EditorGUILayout.PropertyField(property, new GUIContent("추격 규칙",
            "최종훈련 추격. 연결하면 첫 클리어 방 수가 문턱에 닿을 때 파괴되지 않는 추적자가 깨어나 방 단위로 Player를 쫓습니다. " +
            "잠긴 방은 문을 부수고 들어와 잠금을 풀고(방은 미클리어), 휴식 방에는 들어오지 않습니다. 샘플 회수 목표면 운반 중인 샘플 수만큼 광폭해집니다. 비우면 추격 없음."));
        var rules = property.objectReferenceValue as DungeonChaseRulesSO;
        if (rules == null) return;
        if (dungeonChaseSerialized == null || dungeonChaseSerialized.targetObject != rules) dungeonChaseSerialized = new SerializedObject(rules);
        var serialized = dungeonChaseSerialized;
        serialized.Update();
        bool persistent = EditorUtility.IsPersistent(rules);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            dungeonChaseFoldout = EditorGUILayout.Foldout(dungeonChaseFoldout, new GUIContent($"추격 규칙 설정 · {rules.name}",
                "추격 규칙 SO의 값을 여기서 바로 고칩니다. 공유 에셋이므로 같은 SO를 쓰는 모든 Wave에 적용됩니다."), true);
            if (dungeonChaseFoldout)
            {
                var it = serialized.GetIterator();
                for (bool enter = true; it.NextVisible(enter); enter = false)
                {
                    if (it.propertyPath == "m_Script") continue;
                    string name = dungeonChaseLabels.TryGetValue(it.name, out var korean) ? korean : it.displayName;
                    EditorGUILayout.PropertyField(it, new GUIContent(name, it.tooltip), true);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(!persistent))
                        if (GUILayout.Button(new GUIContent("Project에서 선택", "추격 규칙 SO 에셋을 Project 창에서 보여 줍니다."), EditorStyles.miniButton, GUILayout.Width(96)))
                            EditorGUIUtility.PingObject(rules);
                    using (new EditorGUI.DisabledScope(!persistent || !EditorUtility.IsDirty(rules)))
                        if (GUILayout.Button(new GUIContent("규칙 저장", "이 추격 규칙 SO만 저장합니다."), EditorStyles.miniButton, GUILayout.Width(64)))
                            AssetDatabase.SaveAssetIfDirty(rules);
                }
            }
            if (serialized.ApplyModifiedProperties()) EditorUtility.SetDirty(rules);
        }
        foreach (var issue in ChaseIssues(rules)) EditorGUILayout.HelpBox(issue, MessageType.Warning);
        EditorGUILayout.LabelField(new GUIContent(
            $"추격: 첫 클리어 {rules.activateAfterFirstClears}방 뒤 활성화 · 방 하나 {rules.roomTraverseSeconds:0.#}초(광폭 {rules.berserkRoomTraverseSeconds:0.#}) · "
            + $"잠긴 문 {rules.breachSeconds:0.#}초(광폭 {rules.berserkBreachSeconds:0.#}) · 휴식 방 {(rules.restRoomsAreSafe ? "안전" : "추격")}",
            "광폭(운반 중인 샘플 1개 이상)이면 광폭 값을 씁니다. 추적자의 속도·잡기 피해·경직은 Enemy Tool의 추적자 패턴 데이터에서 고칩니다."), EditorStyles.wordWrappedMiniLabel);
    }

    // 추격 규칙의 간단한 검사(Tool 표시용).
    private static IEnumerable<string> ChaseIssues(DungeonChaseRulesSO rules)
    {
        if (rules.pursuerPrefab == null) { yield return "추적자 Prefab이 비어 있어 추적자가 나오지 않습니다."; yield break; }
        if (rules.pursuerPrefab.GetComponent<EnemyController>() == null) yield return $"'{rules.pursuerPrefab.name}'에 EnemyController가 없습니다(적 Prefab만 넣으세요).";
        if (rules.pursuerPrefab.GetComponentInChildren<IDungeonPursuer>(true) == null)
            yield return $"'{rules.pursuerPrefab.name}'에 IDungeonPursuer가 없어 광폭·경직·붙잡힘 알림 없이 일반 적처럼 쫓습니다.";
    }
}
