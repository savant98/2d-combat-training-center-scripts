using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 실시간 난이도(4차 R17, 순수 C#). 첫 클리어 방 수를 훈련 한 판 동안 누적해 문턱(기본 0·2·4·6·8)으로 5단계를 정한다.
/// DungeonManager가 훈련 시작 때 만들고(규칙 SO의 문턱·배율), 방을 처음 클리어할 때 RecordFirstClear를 부르며, 재도전하면 Reset한다.
/// 단계가 바뀐 순간 ThreatChanged(이전, 새)를 올린다 — 단계 상승은 ROOM CLEAR 직후이고, 적 구성에는 다음 방부터 적용된다
/// (방에 들어오는 순간 그때의 단계로 구성을 짜므로). 무엇을 셀지(시작 방·적 없는 방·순찰 처치 제외)는 부르는 쪽이 정한다.
/// IDungeonThreatSource를 직접 구현하므로 DungeonManager는 위임만 하면 된다.
/// 폐광 3차 G5c(D22·D23): 측정 방식(Measure)이 HaulProgress면 방 클리어 수 대신 운송 진행 점수(RecordProgress — 적재·하역 키마다 1점)로 단계를 정한다.
/// ClearedRooms는 '측정 수'(Points)로 그대로 노출한다(기존 UI·연구소 SiegeFirstClears 호환 — RoomClears 측정이면 기존 값과 같다).
/// </summary>
public sealed class DungeonThreatTracker : IDungeonThreatSource, IDungeonThreatMeasureSource
{
    /// <summary>기본 문턱(첫 클리어 방 수).</summary>
    public static readonly int[] DefaultThresholds = { 0, 2, 4, 6, 8 };
    /// <summary>기본 단계 배율.</summary>
    public static readonly float[] DefaultMultipliers = { .7f, 1f, 1.3f, 1.65f, 2f };

    private const int LevelCount = 5;
    private readonly int[] thresholds = new int[LevelCount];
    private readonly float[] multipliers = new float[LevelCount];
    // 이미 센 방((층, 방 id)). 같은 방을 두 번 세지 않는다.
    private readonly HashSet<long> counted = new HashSet<long>();
    // 폐광 3차 G5c: 이미 센 운송 진행 키("{층}:{키}" — 'load:{i}'·'drop:{i}'). 같은 키를 두 번 세지 않는다.
    private readonly HashSet<string> progressKeys = new HashSet<string>();
    private int roomClears, progressPoints;

    public DungeonThreatTracker() : this(null, null) { }

    /// <summary>thresholds·multipliers가 null이거나 짧으면 기본값으로 채운다.</summary>
    public DungeonThreatTracker(IReadOnlyList<int> thresholds, IReadOnlyList<float> multipliers)
    {
        Configure(thresholds, multipliers);
    }

    /// <summary>규칙 SO의 문턱·배율로 만든다(rules가 null이면 기본값).</summary>
    public static DungeonThreatTracker FromRules(DungeonEncounterRulesSO rules)
        => new DungeonThreatTracker(rules != null ? rules.thresholds : null, rules != null ? rules.multipliers : null);

    /// <summary>이 던전(훈련)이 실시간 난이도를 쓰는지. DungeonManager가 Dynamic 던전 동안 true로 둔다.</summary>
    public bool HasThreat { get; set; }
    public DungeonThreatLevel ThreatLevel { get; private set; }
    /// <summary>단계를 정하는 측정 수(Points와 같다 — 기존 이름 유지). RoomClears 측정이면 첫 클리어 방 수, HaulProgress면 운송 진행 점수.</summary>
    public int ClearedRooms => Points;
    /// <summary>폐광 3차 G5c: 무엇으로 단계를 재는지(기본 RoomClears = 기존 동작).</summary>
    public DungeonThreatMeasure Measure { get; private set; } = DungeonThreatMeasure.RoomClears;
    /// <summary>지금 측정 방식의 점수(RoomClears → 첫 클리어 방 수, HaulProgress → 운송 진행 점수).</summary>
    public int Points => Measure == DungeonThreatMeasure.HaulProgress ? progressPoints : roomClears;
    /// <summary>측정 방식과 상관없이 센 첫 클리어 방 수·운송 진행 점수(검사용).</summary>
    public int RoomClears => roomClears;
    public int ProgressPoints => progressPoints;
    /// <summary>다음 단계 문턱(최고 단계면 -1).</summary>
    public int NextLevelAt
    {
        get
        {
            int next = (int)ThreatLevel + 1;
            return next < LevelCount ? thresholds[next] : -1;
        }
    }
    /// <summary>다음 단계까지 남은 첫 클리어 수(최고 단계면 0).</summary>
    public int RoomsToNextLevel => NextLevelAt < 0 ? 0 : Mathf.Max(0, NextLevelAt - ClearedRooms);
    public float DensityMultiplier => multipliers[(int)ThreatLevel];
    /// <summary>단계의 문턱·배율(검사·표시용).</summary>
    public int Threshold(DungeonThreatLevel level) => thresholds[Mathf.Clamp((int)level, 0, LevelCount - 1)];
    public float Multiplier(DungeonThreatLevel level) => multipliers[Mathf.Clamp((int)level, 0, LevelCount - 1)];

    public event Action<DungeonThreatLevel, DungeonThreatLevel> ThreatChanged;

    /// <summary>
    /// 문턱·배율을 바꾼다(지금 클리어 수로 단계를 다시 계산하고, 바뀌면 ThreatChanged). 문턱은 오름차순으로 맞추고 첫 값은 0 이상,
    /// 배율은 0 이상으로 자른다.
    /// </summary>
    public void Configure(IReadOnlyList<int> newThresholds, IReadOnlyList<float> newMultipliers)
    {
        int previous = 0;
        for (int i = 0; i < LevelCount; i++)
        {
            int value = newThresholds != null && i < newThresholds.Count ? newThresholds[i] : DefaultThresholds[i];
            if (i == 0) value = Mathf.Max(0, value);
            else value = Mathf.Max(previous, value);
            thresholds[i] = previous = value;
            float m = newMultipliers != null && i < newMultipliers.Count ? newMultipliers[i] : DefaultMultipliers[i];
            multipliers[i] = float.IsFinite(m) ? Mathf.Max(0f, m) : DefaultMultipliers[i];
        }
        UpdateLevel();
    }

    /// <summary>
    /// 문턱·배율과 함께 측정 방식을 바꾼다(폐광 3차 G5c — DungeonManager.BeginFloor가 규칙 SO의 threatMeasure를 넘긴다).
    /// 2인자 Configure는 측정 방식을 바꾸지 않는다. 지금 점수로 단계를 다시 계산하고, 바뀌면 ThreatChanged.
    /// startLevel은 점수 0에서 시작할 단계다(DungeonWaveSettings.startThreat). 그 단계까지의 문턱을 0으로 두므로 재도전(Reset) 뒤에도 같은 단계에서 시작하고,
    /// 그 위 단계의 문턱은 받은 값 그대로다. 기본 입문이면 문턱을 바꾸지 않는다.
    /// </summary>
    public void Configure(IReadOnlyList<int> newThresholds, IReadOnlyList<float> newMultipliers, DungeonThreatMeasure measure,
        DungeonThreatLevel startLevel = DungeonThreatLevel.Intro)
    {
        Measure = measure;
        if (startLevel > DungeonThreatLevel.Intro)
        {
            var raised = new int[LevelCount];
            for (int i = (int)startLevel + 1; i < LevelCount; i++)
                raised[i] = newThresholds != null && i < newThresholds.Count ? newThresholds[i] : DefaultThresholds[i];
            newThresholds = raised;
        }
        Configure(newThresholds, newMultipliers);
    }

    /// <summary>첫 클리어 방 수로 단계를 계산한다(문턱 이상인 가장 높은 단계, 첫 문턱 미만이면 입문).</summary>
    public static DungeonThreatLevel LevelFor(int clearedRooms, IReadOnlyList<int> levelThresholds)
    {
        int level = 0;
        if (levelThresholds != null)
            for (int i = 1; i < Mathf.Min(LevelCount, levelThresholds.Count); i++)
                if (clearedRooms >= levelThresholds[i]) level = i;
        return (DungeonThreatLevel)level;
    }

    /// <summary>
    /// 방 하나의 첫 클리어를 센다. 반환 = 이 방의 클리어 순번(0부터, DungeonRoomState.clearOrder에 적는다). 이미 센 방이면 -1(세지 않음).
    /// floor는 Wave 번호(방 id는 Wave마다 0부터라 함께 쓴다).
    /// </summary>
    public int RecordFirstClear(int floor, int roomId)
    {
        long key = ((long)floor << 32) | (uint)roomId;
        if (!counted.Add(key)) return -1;
        int order = roomClears;
        roomClears++;
        UpdateLevel();
        return order;
    }

    /// <summary>
    /// 폐광 3차 G5c(D22): 운송 진행 하나를 센다(key = 'load:{소환 번호}'·'drop:{소환 번호}' — 적재 + 하역 0~6점). (floor, key)가 이미 센 것이면 false(세지 않음).
    /// 측정 방식이 HaulProgress일 때만 단계가 바뀐다(RoomClears 측정이면 점수만 쌓인다). floor는 Wave 번호.
    /// </summary>
    public bool RecordProgress(int floor, string key)
    {
        if (string.IsNullOrEmpty(key) || !progressKeys.Add(floor + ":" + key)) return false;
        progressPoints++;
        UpdateLevel();
        return true;
    }

    /// <summary>운송 진행 키를 이미 셌는지(검사용).</summary>
    public bool WasProgressRecorded(int floor, string key) => !string.IsNullOrEmpty(key) && progressKeys.Contains(floor + ":" + key);

    /// <summary>이 방을 이미 셌는지.</summary>
    public bool WasCounted(int floor, int roomId) => counted.Contains(((long)floor << 32) | (uint)roomId);

    /// <summary>
    /// 처음(클리어 0·진행 0, 입문)으로 돌린다 — 재도전·훈련 시작. 측정 방식도 기본(RoomClears)으로 돌린다(새 실행의 동적 층 Configure가 다시 정한다 —
    /// 폐광 실행 뒤 동적 층이 없는 실행이 운송 진행 측정을 물려받지 않게). 단계가 바뀌면 ThreatChanged를 올린다(notify false면 조용히).
    /// </summary>
    public void Reset(bool notify = true)
    {
        counted.Clear();
        progressKeys.Clear();
        roomClears = progressPoints = 0;
        Measure = DungeonThreatMeasure.RoomClears;
        UpdateLevel(notify);
    }

    private void UpdateLevel(bool notify = true)
    {
        var previous = ThreatLevel;
        ThreatLevel = LevelFor(Points, thresholds);
        if (ThreatLevel == previous || !notify) return;
        var handler = ThreatChanged;
        if (handler == null) return;
        // 구독자 예외가 진행(클리어 처리)을 막지 않게 하나씩 잡는다.
        foreach (Action<DungeonThreatLevel, DungeonThreatLevel> one in handler.GetInvocationList())
        {
            try { one(previous, ThreatLevel); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }
}
