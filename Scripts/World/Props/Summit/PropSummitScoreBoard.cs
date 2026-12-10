using System;
using UnityEngine;

// 최종훈련(Summit) 훈련 기록 전광판 4×2(장식 — 충돌 없음). 실제 값만 보인다:
// - 층 경과 시간 mm:ss(SummitFloorClock — 99:59에서 멈춤, 층이 없으면 '--:--'),
// - 운반 중인 샘플 수(DungeonManager.CarriedSamples — 캡슐 3칸, 3 이상이면 3칸 모두).
// 가짜 기록·순위는 두지 않는다. 숫자는 7분할 발광 조각(꺼진 조각은 그림에 흐리게 있다)을 켜고 끈다. 게임 상태는 읽기만 한다.
[DisallowMultipleComponent]
public sealed class PropSummitScoreBoard : MonoBehaviour, IDungeonPropPart
{
    // 7분할 조각 a~g(위·오른쪽 위·오른쪽 아래·아래·왼쪽 아래·왼쪽 위·가운데)가 켜지는 숫자 0~9.
    private static readonly byte[] Digits = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };
    private const int Segments = 7, DigitCount = 4;

    [SerializeField, Tooltip("숫자 4칸 × 조각 7(a~g) = 28개 — 칸 순서(분 십·분 일·초 십·초 일), 칸 안은 a~g 순서.")] private Renderer[] segments = Array.Empty<Renderer>();
    [SerializeField, Tooltip("분·초 사이 콜론(1초마다 깜박인다).")] private Renderer[] colon = Array.Empty<Renderer>();
    [SerializeField, Tooltip("운반 샘플 캡슐 칸(왼쪽부터).")] private Renderer[] capsules = Array.Empty<Renderer>();
    [SerializeField, Min(.05f), Tooltip("값을 다시 읽는 간격(초).")] private float refresh = .2f;

    private float wait;
    private int shownSeconds = int.MinValue, shownSamples = -1;
    private bool shownColon = true;

    public void OnPropSpawned(DungeonProp prop)
    {
        shownSeconds = int.MinValue;
        shownSamples = -1;
        wait = 0f;
        Refresh();
    }

    public void OnPropReturning(DungeonProp prop) { }

    private void OnEnable()
    {
        shownSeconds = int.MinValue;
        shownSamples = -1;
        Refresh();
    }

    private void Update()
    {
        wait -= Time.deltaTime;
        if (wait > 0f) return;
        wait = refresh;
        Refresh();
    }

    private void Refresh()
    {
        float elapsed = SummitFloorClock.Elapsed;
        int seconds = elapsed < 0f ? -1 : Mathf.Min(99 * 60 + 59, Mathf.FloorToInt(elapsed));
        if (seconds != shownSeconds)
        {
            shownSeconds = seconds;
            ShowTime(seconds);
        }
        bool colonOn = seconds < 0 || Mathf.Repeat(elapsed, 1f) < .5f;
        if (colonOn != shownColon)
        {
            shownColon = colonOn;
            foreach (var r in colon) if (r != null) r.enabled = colonOn;
        }
        int samples = Mathf.Clamp(SummitFloorClock.CarriedSamples, 0, capsules.Length);
        if (samples != shownSamples)
        {
            shownSamples = samples;
            for (int i = 0; i < capsules.Length; i++) if (capsules[i] != null) capsules[i].enabled = i < samples;
        }
    }

    // seconds < 0이면 '--:--'(가운데 조각만).
    private void ShowTime(int seconds)
    {
        int minutes = seconds < 0 ? 0 : seconds / 60, rest = seconds < 0 ? 0 : seconds % 60;
        for (int d = 0; d < DigitCount; d++)
        {
            // 칸 순서: 분 십·분 일·초 십·초 일(값이 바뀔 때마다 배열을 만들지 않게 칸마다 바로 계산한다).
            int value = d switch { 0 => minutes / 10, 1 => minutes % 10, 2 => rest / 10, _ => rest % 10 };
            int mask = seconds < 0 ? 1 << 6 : Digits[value];
            for (int s = 0; s < Segments; s++)
            {
                int index = d * Segments + s;
                if (index < segments.Length && segments[index] != null) segments[index].enabled = (mask & (1 << s)) != 0;
            }
        }
    }
}
