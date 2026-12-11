using System;
using UnityEngine;

/// <summary>
/// 구 로비 광차 호출 컷씬 설정(2026-12-11 폐광 3차 G6b — 사용자 결정 '도착·정박 뒤 직접 탑승', 10차 D47~D49).
/// 검은 띠 + 카메라가 갱도 입구로 → 전조등 켠 광차 도착·불꽃 제동·정박 → 카메라 복귀 뒤 조작 반환.
/// - 세이브당 첫 호출은 전체 판(full, 약 6.35초), 그 뒤는 짧은 판(shortCut, 약 4.4초 — 제동 장면은 같다). 둘 다 Esc·메뉴 취소로 건너뛴다.
/// - 에셋은 OldLobbySettingsSO.callCutscene이 가리킨다(정거장 Prefab에 직접 두지 않는다 — 생성 도구 재실행·배치 되돌림에서 사용자 값을 지키려고).
/// - 소리는 1차로 저장소의 기존 연결만 쓴다(새 녹음은 소리 단계에서 고른다). 공기 제동 풀림은 새 녹음 전까지 비워 둔다.
/// </summary>
[CreateAssetMenu(menuName = "Training/Old Lobby Mine Cart Call Cutscene", fileName = "MineCartCallCutscene")]
public sealed class MineCartCallCutsceneSO : ScriptableObject
{
    /// <summary>재생 방식. Background = 컷씬 없이 광차만 도착(조작 유지).</summary>
    public enum RepeatMode { Full, Short, Background }

    /// <summary>대기 거리 검사식의 여유(칸): 최소 대기 거리 = 방 카메라 상자 오른쪽 − 정박대 x + 반 차체 + 이 값.</summary>
    public const float HoldMargin = .5f;

    /// <summary>
    /// 한 판의 시간표. 합계 = blendIn + 표시등(lampInterval × (표시등 수 − 1) + signalSettle) + 도착 곡선 + dockHold + blendOut.
    /// </summary>
    [Serializable]
    public sealed class Timing
    {
        [Min(.01f), Tooltip("컷씬 카메라로 들어가는 블렌드(초, EaseInOut)")] public float blendIn = 1.2f;
        [Min(.01f), Tooltip("방 카메라로 돌아오는 블렌드(초, EaseInOut). 끝난 뒤 조작을 돌려준다")] public float blendOut = 1f;
        [Min(0f), Tooltip("표시등이 아래부터 켜지는 간격(초). 0이면 한꺼번에 켜고 릴레이 소리는 한 번")] public float lampInterval = .18f;
        [Min(0f), Tooltip("마지막 표시등 뒤 광차가 움직이기 시작할 때까지(초)")] public float signalSettle = .2f;
        [Min(.01f), Tooltip("갱도 대기 자리까지(칸, 정박대 오른쪽). 방 카메라 밖이어야 한다 — 최소 = 방 카메라 상자 오른쪽 − 정박대 x + 반 차체 + .5")] public float holdDistance = 22f;
        [Min(.1f), Tooltip("순항 속도(칸/초)")] public float cruiseSpeed = 10f;
        [Min(.01f), Tooltip("제동 거리(칸). 이 거리를 등감속해 정박대에서 정확히 멈춘다")] public float brakeDistance = 8f;
        [Min(0f), Tooltip("정지한 뒤 비추는 시간(초)")] public float dockHold = .6f;

        /// <summary>전체 판 기본값(합계 약 6.35초).</summary>
        public static Timing FullDefaults() => new Timing();

        /// <summary>짧은 판 기본값(합계 약 4.4초 — 제동 8칸·1.6초는 전체 판과 같다).</summary>
        public static Timing ShortDefaults() => new Timing
        {
            blendIn = .8f,
            blendOut = .8f,
            lampInterval = 0f,
            signalSettle = .15f,
            holdDistance = 15f,
            dockHold = .35f,
        };

        /// <summary>도착 곡선(대기 거리·순항·제동).</summary>
        public MineCartArrivalProfile Profile => new MineCartArrivalProfile(holdDistance, cruiseSpeed, brakeDistance);
        /// <summary>표시등 단계(초).</summary>
        public float SignalTime(int lampCount) => Mathf.Max(0f, lampInterval) * Mathf.Max(0, lampCount - 1) + Mathf.Max(0f, signalSettle);
        /// <summary>컷씬 시작에서 제동 시작까지(초) = 들어감 + 표시등 + (D − B)/v0.</summary>
        public float BrakeStartTime(int lampCount) => blendIn + SignalTime(lampCount) + Profile.BrakeStart;
        /// <summary>컷씬 시작에서 정박까지(초).</summary>
        public float DockTime(int lampCount) => blendIn + SignalTime(lampCount) + Profile.Duration;
        /// <summary>컷씬 시작에서 조작 반환까지(초).</summary>
        public float TotalTime(int lampCount) => DockTime(lampCount) + dockHold + blendOut;

        internal void Sanitize()
        {
            blendIn = Mathf.Max(.01f, blendIn);
            blendOut = Mathf.Max(.01f, blendOut);
            lampInterval = Mathf.Max(0f, lampInterval);
            signalSettle = Mathf.Max(0f, signalSettle);
            holdDistance = Mathf.Max(.01f, holdDistance);
            cruiseSpeed = Mathf.Max(.1f, cruiseSpeed);
            brakeDistance = Mathf.Clamp(brakeDistance, .01f, holdDistance);
            dockHold = Mathf.Max(0f, dockHold);
        }
    }

    [Header("재생")]
    [Tooltip("첫 관람 기록이 있을 때의 재생 방식(Background = 컷씬 없이 광차만 도착, 조작 유지)")]
    public RepeatMode repeatMode = RepeatMode.Short;
    [Tooltip("첫 관람 기록이 없을 때(세이브당 첫 호출)의 재생 방식")]
    public RepeatMode firstTimeMode = RepeatMode.Full;
    [Min(.5f), Tooltip("메뉴 닫힘·방 전환 끝·Player 착지를 기다리는 최대 시간(실제 초). 넘으면 컷씬 없이 정박으로 확정한다")]
    public float startTimeout = 10f;

    [Header("시간표")]
    [Tooltip("전체 판(세이브당 첫 호출)")] public Timing full = Timing.FullDefaults();
    [Tooltip("짧은 판(첫 관람 기록이 있는 세이브). Background도 이 대기 거리·순항·제동을 쓴다")] public Timing shortCut = Timing.ShortDefaults();

    [Header("카메라")]
    [Tooltip("화면 중심 = 정박대 + 이 값(방 카메라 상자로 가둔다)")] public Vector2 viewFromDock = new Vector2(-3.7f, 4f);
    [Min(0f), Tooltip("렌즈 크기. 0이면 방 카메라 렌즈를 그대로 쓴다")] public float viewLens;
    [Tooltip("컷씬 카메라 우선순위(Pioneer 붕괴 컷씬과 같은 60)")] public int cameraPriority = 60;

    [Header("검은 띠")]
    [Tooltip("건너뛰기 안내가 든 검은 띠(CinematicLetterboxSkip — 원본 CinematicLetterbox의 Variant). 비우면 던전 공용 띠(안내 없음)")]
    public CinematicLetterbox letterboxPrefab;
    [Min(.01f), Tooltip("끝날 때 띠가 걷히는 시간(초). 조작 반환과 함께 다 걷힌다")] public float letterboxOut = .35f;

    [Header("건너뛰기")]
    [Min(0f), Tooltip("컷씬 시작 뒤 이 시간부터 건너뛰기를 받는다(메뉴를 닫은 키가 새어 들어오지 않게)")] public float skipAfter = .35f;
    [Min(.01f), Tooltip("건너뛸 때 암전되는 시간(초)")] public float skipFadeOut = .15f;
    [Min(.01f), Tooltip("건너뛴 뒤 암전이 걷히는 시간(초). 띠도 같은 시간에 걷힌다")] public float skipFadeIn = .25f;
    [Tooltip("안내 낱말(키 표기 [Esc]는 안내 UI가 붙인다)")] public string skipLabel = "건너뛰기";

    [Header("진동")]
    [Min(0f), Tooltip("광차가 다가오는 동안의 약한 지속 흔들림(0 = 없음)")] public float rumbleShake = .04f;

    [Header("소리(1차: 저장소의 기존 연결 — 새 녹음은 소리 단계에서)")]
    [Tooltip("표시등 릴레이(표시등마다, 간격 0이면 한 번)")] public SoundOptions relaySound = new SoundOptions();
    [Tooltip("접근 구동음(반복 — 광차를 따라간다)")] public SoundOptions approachLoop = new SoundOptions();
    [Tooltip("레일 이음을 지날 때")] public SoundOptions railTick = new SoundOptions();
    [Min(0f), Tooltip("레일 이음 간격(칸) — 광차 이동 장치와 같은 값. 0이면 이음 소리를 내지 않는다")] public float railJoint = 6f;
    [Tooltip("제동 시작(1회 — 끽)")] public SoundOptions brakeSound = new SoundOptions();
    [Tooltip("정지 0.1초 뒤 공기 제동 풀림(새 녹음 전까지 비워 둔다)")] public SoundOptions airReleaseSound = new SoundOptions();
    [Tooltip("정지 충격(소리·카메라 흔들림 — 차체는 흔들지 않는다)")] public FeedbackDataSO stopFeedback;

    /// <summary>첫 관람 기록 여부에 맞는 재생 방식.</summary>
    public RepeatMode ModeFor(bool seen) => seen ? repeatMode : firstTimeMode;

    /// <summary>재생 방식의 시간표(Full = full, Short·Background = shortCut).</summary>
    public Timing TimingFor(RepeatMode mode) => mode == RepeatMode.Full ? full : shortCut;

    /// <summary>방 카메라 밖에서 출발하는 최소 대기 거리(칸) = 방 카메라 상자 오른쪽 − 정박대 x + 반 차체 + HoldMargin.</summary>
    public static float MinimumHoldDistance(float cameraBoxRight, float dockX, float carHalfLength) =>
        cameraBoxRight - dockX + Mathf.Max(0f, carHalfLength) + HoldMargin;

    private void OnValidate()
    {
        full ??= Timing.FullDefaults();
        shortCut ??= Timing.ShortDefaults();
        full.Sanitize();
        shortCut.Sanitize();
        startTimeout = Mathf.Max(.5f, startTimeout);
        viewLens = Mathf.Max(0f, viewLens);
        letterboxOut = Mathf.Max(.01f, letterboxOut);
        skipAfter = Mathf.Max(0f, skipAfter);
        skipFadeOut = Mathf.Max(.01f, skipFadeOut);
        skipFadeIn = Mathf.Max(.01f, skipFadeIn);
        rumbleShake = Mathf.Max(0f, rumbleShake);
        railJoint = Mathf.Max(0f, railJoint);
    }
}
