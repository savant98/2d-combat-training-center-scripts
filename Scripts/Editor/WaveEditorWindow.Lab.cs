using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Wave 격자 Tool — 연구소 서버 방어 설정(2026-11-30).
// 던전 설정의 '서버 방어 규칙'(DungeonSiegeRulesSO)을 고르고 그 자리에서 고친다(적 생성 규칙과 같은 인라인 편집 방식 — 공유 에셋).
// 규칙을 연결하면 그 던전은 상시 서버 홀 방식이 된다: 시작 방(서버 코어가 있는 템플릿)은 원점에 계속 세워 두고 다른 방은 원격 오프셋에 세운다.
public partial class WaveEditorWindow
{
    private SerializedObject dungeonSiegeSerialized;
    [SerializeField] private bool dungeonSiegeFoldout = true;

    private static readonly Dictionary<string, string> dungeonSiegeLabels = new Dictionary<string, string>
    {
        { "startAfterClears", "습격 시작 클리어 수" },
        { "firstRaidDelay", "첫 예고까지(초)" },
        { "warningTime", "예고 시간(초)" },
        { "raidIntervals", "단계별 습격 간격(초)" },
        { "raidUnits", "단계별 습격대 크기(단위)" },
        { "maxAliveUnits", "동시 생존 안전 상한(단위)" },
        { "spawnSpacing", "묶음 최소 간격(초)" },
        { "spreadUntilNextWarning", "습격 기간에 나눠 생성" },
        { "lastSpawnLead", "다음 습격까지 여유(1배 기준, 초)" },
        { "spawnRateMultiplier", "습격 중 생성 속도 배율" },
        { "rosterFromEncounter", "적 테이블 = 던전 동적 구성 규칙" },
        { "roster", "서버실 습격 적 목록" },
        { "guaranteedRaider", "보장 습격 적" },
        { "guaranteedFromTier", "보장 시작 단계(3 = 상급)" },
        { "guaranteedCount", "습격마다 보장 수" },
        { "shieldMax", "서버 쉴드" },
        { "shieldRegenDelay", "쉴드 재생 대기(초)" },
        { "shieldRegenRate", "쉴드 재생(초당)" },
        { "healthMax", "서버 본체 체력" },
        { "criticalRatio", "위험 경보 비율" },
        { "remoteRoomOffset", "원격 방 오프셋(칸)" },
        { "reduceAwayLoad", "홀 밖 연산 절감" },
    };

    private void DungeonServerDefenseGui(SerializedProperty settings)
    {
        var property = settings?.FindPropertyRelative("serverDefense");
        if (property == null) return;
        EditorGUILayout.PropertyField(property, new GUIContent("서버 방어 규칙",
            "연구소 서버 방어(상시 서버 홀·주기 습격). 연결하면 시작 방(서버 코어가 있는 템플릿)을 원점에 계속 세워 두고 다른 방은 원격 오프셋에 세우며, " +
            "첫 클리어 방 수가 문턱에 닿으면 서버 홀 주기 습격이 시작됩니다. 서버 본체가 파괴되면 훈련 실패입니다. 비우면 서버 방어 없음."));
        var rules = property.objectReferenceValue as DungeonSiegeRulesSO;
        if (rules == null) return;
        if (dungeonSiegeSerialized == null || dungeonSiegeSerialized.targetObject != rules) dungeonSiegeSerialized = new SerializedObject(rules);
        var serialized = dungeonSiegeSerialized;
        serialized.Update();
        bool persistent = EditorUtility.IsPersistent(rules);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            dungeonSiegeFoldout = EditorGUILayout.Foldout(dungeonSiegeFoldout, new GUIContent($"서버 방어 규칙 설정 · {rules.name}",
                "서버 방어 규칙 SO의 값을 여기서 바로 고칩니다. 공유 에셋이므로 같은 SO를 쓰는 모든 Wave에 적용됩니다."), true);
            if (dungeonSiegeFoldout)
            {
                var it = serialized.GetIterator();
                for (bool enter = true; it.NextVisible(enter); enter = false)
                {
                    if (it.propertyPath == "m_Script") continue;
                    string name = dungeonSiegeLabels.TryGetValue(it.name, out var korean) ? korean : it.displayName;
                    EditorGUILayout.PropertyField(it, new GUIContent(name, it.tooltip), true);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(!persistent))
                        if (GUILayout.Button(new GUIContent("Project에서 선택", "서버 방어 규칙 SO 에셋을 Project 창에서 보여 줍니다."), EditorStyles.miniButton, GUILayout.Width(96)))
                            EditorGUIUtility.PingObject(rules);
                    using (new EditorGUI.DisabledScope(!persistent || !EditorUtility.IsDirty(rules)))
                        if (GUILayout.Button(new GUIContent("규칙 저장", "이 서버 방어 규칙 SO만 저장합니다."), EditorStyles.miniButton, GUILayout.Width(64)))
                            AssetDatabase.SaveAssetIfDirty(rules);
                }
            }
            if (serialized.ApplyModifiedProperties()) EditorUtility.SetDirty(rules);
        }
        foreach (var issue in SiegeIssues(rules)) EditorGUILayout.HelpBox(issue, MessageType.Warning);
        EditorGUILayout.LabelField(new GUIContent(
            $"습격: 첫 클리어 {rules.startAfterClears}방 뒤 {rules.firstRaidDelay:0}초 → 예고 {rules.warningTime:0}초 · 간격 {string.Join("/", rules.raidIntervals ?? Array.Empty<float>())}초 · 습격 중 생성 {rules.spawnRateMultiplier:0.##}배 · 서버 쉴드 {rules.shieldMax:0} + 본체 {rules.healthMax:0}",
            "난이도 단계(입문~특급)별 값입니다. 습격 간격은 습격 시작 시각 기준이고, 이전 습격대가 남아 있어도 다음 습격대는 같은 크기로 나옵니다"
            + $"(생성 속도 1배 기준 마지막 묶음은 다음 습격 {rules.lastSpawnLead:0}초 전, 동시 생존 안전 상한을 넘으면 생성만 미룸)."), EditorStyles.wordWrappedMiniLabel);
    }

    // 서버 방어 규칙의 간단한 검사(Tool 표시용).
    private static IEnumerable<string> SiegeIssues(DungeonSiegeRulesSO rules)
    {
        if (rules.guaranteedCount > 0 && (rules.guaranteedRaider == null || rules.guaranteedRaider.prefab == null))
            yield return "보장 습격 적 Prefab이 비어 있어 상급 이상 습격에 보장 적이 나오지 않습니다.";
        // 적 테이블을 던전 동적 구성 규칙에서 가져오면 습격 적 목록은 규칙이 없을 때만 쓴다.
        if (rules.rosterFromEncounter) yield break;
        if (rules.roster == null || rules.roster.Length == 0) { yield return "습격 적 목록이 비어 있어 습격대가 나오지 않습니다."; yield break; }
        foreach (var raider in rules.roster)
        {
            if (raider == null || raider.prefab == null) { yield return "습격 적 목록에 Prefab이 빈 항목이 있습니다."; continue; }
            if (raider.prefab.GetComponent<EnemyController>() == null) yield return $"'{raider.prefab.name}'에 EnemyController가 없습니다(적 Prefab만 넣으세요).";
        }
        if (rules.remoteRoomOffset == Vector2Int.zero) yield return "원격 방 오프셋이 (0, 0)이면 서버 홀과 다른 방이 같은 자리에 겹칩니다.";
    }
}
