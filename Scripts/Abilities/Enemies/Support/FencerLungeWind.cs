using UnityEngine;

// 돌진 찌르기 바람 가르기 효과(표시 전용 — 판정은 FencerLungeAbility가 모터로 한다).
// 헤비 펜서 4차(2026-12-05 사용자 요청: 돌진할 때 큰 칼을 중심으로 공격 방향으로 바람을 가르는 효과와 그 판정).
// - streaks: 바람 판정 상자와 같은 자리·크기의 상자에서 공격 방향으로 길게 늘어난 바람 줄기를 뿜는다. 월드 공간이라 지나간 자리에
//   공기를 가른 선이 잠깐 남았다가 뒤로 흩어진다. 상자 넓이에 비례해 방출 수를 맞춘다.
// - bow: 칼끝에 붙어 다니며 칼끝에서 위·아래 뒤쪽으로 V자로 갈라지는 공기 선(로컬 공간)을 뿜는다.
// 패턴이 Begin → 돌진하는 동안 매 프레임 Follow(판정 상자·칼끝) → End를 부른다. 개체는 칼 회전을 따르지 않도록 몸 루트 바로 아래에 두고,
// Follow가 월드 자리·각도를 정한다(왼쪽을 볼 때는 각도가 180도 돌아 그대로 맞는다).
public sealed class FencerLungeWind : MonoBehaviour
{
    [SerializeField] private ParticleSystem streaks;
    [SerializeField] private ParticleSystem bow;
    [Tooltip("바람 판정 상자 넓이 1칸²당 초당 방출 수입니다.")]
    [SerializeField, Min(0f)] private float streakDensity = 9f;

    private bool emitting;

    public bool Playing { get; private set; }
    public ParticleSystem Streaks => streaks;
    public ParticleSystem Bow => bow;

    // 이전 돌진에 남은 입자를 지우고 기다린다. 첫 Follow가 자리를 맞춘 뒤에 방출을 시작한다(옛 자리에서 한 프레임 뿜지 않게).
    public void Begin()
    {
        Playing = true;
        emitting = false;
        Clear(streaks);
        Clear(bow);
    }

    /// <summary>바람 판정 상자(월드 중심·크기·각도)와 칼끝·칼 방향에 효과를 맞춘다.</summary>
    public void Follow(Vector2 center, Vector2 size, float angle, Vector2 tip, Vector2 direction)
    {
        if (!Playing) return;
        var rotation = Quaternion.Euler(0f, 0f, angle);
        if (streaks != null)
        {
            var t = streaks.transform;
            t.SetPositionAndRotation(new Vector3(center.x, center.y, t.position.z), rotation);
            var shape = streaks.shape;
            shape.scale = new Vector3(Mathf.Max(.1f, size.x), Mathf.Max(.1f, size.y), .05f);
            var emission = streaks.emission;
            emission.rateOverTimeMultiplier = streakDensity * size.x * size.y;
        }
        if (bow != null)
        {
            var t = bow.transform;
            t.SetPositionAndRotation(new Vector3(tip.x, tip.y, t.position.z), rotation);
        }
        if (!emitting)
        {
            emitting = true;
            if (streaks != null) streaks.Play(true);
            if (bow != null) bow.Play(true);
        }
    }

    public void End()
    {
        if (!Playing) return;
        Playing = false;
        emitting = false;
        if (streaks != null) streaks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (bow != null) bow.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    // Pool 반환·비활성화 때는 남은 입자까지 지운다.
    private void OnDisable()
    {
        Playing = false;
        emitting = false;
        Clear(streaks);
        Clear(bow);
    }

    private static void Clear(ParticleSystem system)
    {
        if (system != null) system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }
}
