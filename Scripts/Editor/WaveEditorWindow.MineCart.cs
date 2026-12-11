using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// 폐광 3차 G10(2026-12-11 — Wave 오브젝트 제작 완료 기준, 설계 A3-7): 광차 규칙(MineCartRulesSO — 빈·적재 주행 프로필·공통 주행·들이받기·충돌 탐침)을
// Wave 격자 Tool 안에서 바로 고치고 저장한다. 규칙 에셋은 광차 Prefab(도크의 CartPrefab)의 MineCart.Rules다 — 공유 에셋이라 모든 광차에 적용된다.
// 목표 패널(목표가 MineCargoObjectiveSO 계열 — 운송 목표)과 폐광 시설(도크·적재 호퍼·하역 단말기) 상세 패널에서 그린다.
// 목표 SO·적 생성 규칙 SO처럼 SerializedObject로 그리므로 Undo가 기록되고, [규칙 저장]은 이 에셋만 저장한다(SaveAssetIfDirty).
public partial class WaveEditorWindow
{
    private SerializedObject mineCartRulesSerialized;
    [SerializeField] private bool mineCartRulesFoldout;

    private static readonly Dictionary<string, string> mineCartRuleLabels = new()
    {
        { "empty", "빈 광차 주행" }, { "loaded", "적재 광차 주행" },
        { "cruiseSpeed", "순항 속도 (칸/초)" }, { "topSpeed", "최고 속도 (칸/초)" }, { "accelTime", "순항까지 가속 (초)" }, { "departSpeed", "출발 속도 (칸/초)" },
        { "minRunSpeed", "오르막 최저 속도 (칸/초)" }, { "brakeDecel", "정차 감속 (칸/초²)" }, { "reverseBrake", "방향 전환 제동 (칸/초²)" }, { "arriveSpeed", "정차 도착 속도 (칸/초)" },
        { "slopeAccel", "경사 가속 (칸/초²)" }, { "overspeedDrag", "과속 감쇠 (초당 비율)" }, { "junctionDrag", "갈림길 감속 비율" },
        { "ramMinSpeed", "들이받기 최저 속도" }, { "ramDamagePerSpeed", "들이받기 피해 (속도당)" }, { "ramPushPerSpeed", "들이받기 밀침 (속도당)" }, { "ramPushMax", "들이받기 밀침 상한" },
        { "ramLift", "들이받기 띄움" }, { "ramShieldPushScale", "쉴드 적 밀침 배율" }, { "ramCooldown", "같은 적 재피해 간격 (초)" }, { "ramDrag", "들이받을 때 잃는 속도 비율" },
        { "barrierResumeDelay", "잔해 치운 뒤 재출발 (초)" }, { "crashProbeInset", "충돌 탐침 안쪽 여유" }, { "crashProbeBottom", "충돌 탐침 아래 높이" },
    };

    /// <summary>
    /// 광차 규칙 에셋: preferredDock(광차를 내는 도크 Prefab — 목표의 dockPrefab 등)의 CartPrefab → 없으면 카탈로그 광차 도크 Prefab의 CartPrefab → MineCart.Rules.
    /// 찾지 못하면 null(광차는 코드 안 기본값으로 달린다).
    /// </summary>
    public static MineCartRulesSO MineCartRulesAsset(GameObject preferredDock = null)
    {
        foreach (var dockObject in new[] { preferredDock, AssetDatabase.LoadAssetAtPath<GameObject>(DungeonTemplateValidation.MineDockPrefabPath) })
        {
            if (dockObject == null || !dockObject.TryGetComponent(out PropMineCartDock dock) || dock.CartPrefab == null) continue;
            var cart = dock.CartPrefab.GetComponentInChildren<MineCart>(true);
            if (cart != null && cart.Rules != null) return cart.Rules;
        }
        return null;
    }

    /// <summary>계산 정보 줄: 빈·적재 순항·최고 속도, 순항에서 정차까지 제동 거리, 끊긴 레일 포물선 대표 속도(템플릿 검사 M1이 쓰는 빈 광차 값).</summary>
    public static string MineCartRulesLine(MineCartRulesSO rules)
    {
        if (rules == null) return "";
        var empty = rules.For(false);
        var loaded = rules.For(true);
        static float Stop(MineCartDriveProfile p) => p.brakeDecel > 0f ? p.cruiseSpeed * p.cruiseSpeed / (2f * p.brakeDecel) : 0f;
        Vector2 flightEmpty = rules.FlightSpeeds(false), flightLoaded = rules.FlightSpeeds(true);
        return $"빈 광차 순항 {empty.cruiseSpeed:0.#}·최고 {empty.topSpeed:0.#}칸/초(제동 거리 {Stop(empty):0.#}칸) · 적재 광차 순항 {loaded.cruiseSpeed:0.#}·최고 {loaded.topSpeed:0.#}칸/초(제동 거리 {Stop(loaded):0.#}칸)"
            + $" · 끊긴 레일 포물선 빈 {flightEmpty.x:0.#}·{flightEmpty.y:0.#} / 적재 {flightLoaded.x:0.#}·{flightLoaded.y:0.#}칸/초";
    }

    // 광차 규칙 SO를 인라인으로 그린다(목표 SO 인라인 편집과 같은 방식 — 공유 에셋).
    private void DrawMineCartRules(GameObject preferredDock = null)
    {
        var rules = MineCartRulesAsset(preferredDock);
        if (rules == null)
        {
            EditorGUILayout.HelpBox("광차 규칙 에셋을 찾지 못했습니다(광차 도크 Prefab → 광차 Prefab → MineCart 규칙 칸이 비어 있음). 광차는 코드 안 기본값으로 달립니다.", MessageType.Warning);
            return;
        }
        if (mineCartRulesSerialized == null || mineCartRulesSerialized.targetObject != rules) mineCartRulesSerialized = new SerializedObject(rules);
        var serialized = mineCartRulesSerialized;
        serialized.Update();
        bool persistent = EditorUtility.IsPersistent(rules);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            mineCartRulesFoldout = EditorGUILayout.Foldout(mineCartRulesFoldout, new GUIContent($"광차 규칙 · {rules.name}",
                "광차 규칙 SO(빈·적재 주행 프로필·공통 주행·들이받기·충돌 탐침)를 여기서 바로 고칩니다. 공유 에셋이므로 모든 광차에 적용됩니다."), true);
            EditorGUILayout.LabelField(MineCartRulesLine(rules), EditorStyles.wordWrappedMiniLabel);
            if (mineCartRulesFoldout)
            {
                var property = serialized.GetIterator();
                for (bool enter = true; property.NextVisible(enter); enter = false)
                {
                    if (property.propertyPath == "m_Script") continue;
                    DrawMineCartRuleProperty(property);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(!persistent))
                        if (GUILayout.Button(new GUIContent("Project에서 선택", "광차 규칙 SO 에셋을 Project 창에서 보여 줍니다."), EditorStyles.miniButton, GUILayout.Width(96)))
                            EditorGUIUtility.PingObject(rules);
                    using (new EditorGUI.DisabledScope(!persistent || !EditorUtility.IsDirty(rules)))
                        if (GUILayout.Button(new GUIContent("규칙 저장", "이 광차 규칙 SO 에셋만 저장합니다(다른 에셋은 저장하지 않음)."), EditorStyles.miniButton, GUILayout.Width(64)))
                        {
                            serialized.ApplyModifiedProperties();
                            AssetDatabase.SaveAssetIfDirty(rules);
                        }
                }
            }
        }
        serialized.ApplyModifiedProperties();
    }

    // 주행 프로필(빈·적재)은 하위 칸을 한글 이름으로 펼쳐 그리고, 나머지는 한 줄씩 그린다.
    private static void DrawMineCartRuleProperty(SerializedProperty property)
    {
        string Label(SerializedProperty p) => mineCartRuleLabels.TryGetValue(p.name, out var korean) ? korean : p.displayName;
        if (property.propertyType != SerializedPropertyType.Generic || !property.hasVisibleChildren)
        {
            EditorGUILayout.PropertyField(property, new GUIContent(Label(property), property.tooltip), true);
            return;
        }
        property.isExpanded = EditorGUILayout.Foldout(property.isExpanded, new GUIContent(Label(property), property.tooltip), true);
        if (!property.isExpanded) return;
        using (new EditorGUI.IndentLevelScope())
        {
            var child = property.Copy();
            var end = property.GetEndProperty();
            for (bool enter = true; child.NextVisible(enter) && !SerializedProperty.EqualContents(child, end); enter = false)
                EditorGUILayout.PropertyField(child, new GUIContent(Label(child), child.tooltip), true);
        }
    }
}
