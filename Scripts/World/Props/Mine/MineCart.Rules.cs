using System;
using UnityEngine;

/// <summary>
/// 광차 규칙(폐광 3차 G3 — 설계 A3 3.1·3.2.2): 빈·적재 주행 프로필과 피해 정책.
/// - 주행 프로필: rules(MineCartRulesSO)의 empty/loaded. 비어 있으면 코드 안 기본값(MineCartRulesSO.Default — 같은 값)을 쓴다.
///   화물이 바뀌는 순간(SetCargo) 프로필을 바꾼다. 화물이 바뀌는 순간은 늘 정차 중(호퍼·단말기)이거나 Restore·폭발이다.
/// - 피해 정책(사용자 결정 D2): 빈 광차는 적 공격·함정 피해를 모두 받지 않는다. 모든 피해가 지나는 ServerHealth.TakeDamage가
///   피격 상자 무적(IsInvincible = 화물 없음)에서 걸러지고, ApplyServerDamage도 Vulnerable을 다시 확인한다(이중 방어).
///   충돌·추락·공중 분쇄 폭발(Explode)은 피해 경로가 아니라 빈 광차도 그대로 터진다.
/// - 빈 광차는 적 조준점을 끈다(MineCartAggro 후보에서 빠지고 EnemyTargeting.TargetOf가 Player로 돌아간다). 체력바도 숨긴다(D9).
/// - CargoChanged는 SetCargo 한 곳에서만, 화물 상태가 실제로 바뀔 때 알린다.
/// - 잔해 앞 정지(폐광 3차 G4 — 설계 A3 3.2.3, 사용자 결정 D5·D6): 앞 출입구 포트(MineRailDoorPort)가 열려 있지 않으면(잔해 막힘 Blocked·잠김)
///   정차(Parked) 대신 Barred로 선다. 새 상태 값은 만들지 않는다 — 줄 서기(held)처럼 Mode는 Running, 속도 0, 진행 방향 그대로.
///   서 있는 동안 충돌 검사를 하지 않고, 실은 광차는 그대로 공격받는다. 출입구가 열리면 barrierResumeDelay초 뒤 같은 방향으로 출발 속도로 나간다
///   (Depart의 방향 뒤집기를 거치지 않는다). 탑승자가 반대 방향키를 누르고 있으면(SteerInput — MineCartRide가 짧은 누름을 거른다) 곧바로 반대로 출발한다.
///   무인 광차도 같다. 연결되지 않은 벽(Sealed)은 지금처럼 정차한다. 순간이동·폭발·풀 반환은 알림 없이 푼다(방 기록 복원은 다시 달려 같은 판정으로 선다).
/// </summary>
public sealed partial class MineCart
{
    [Header("규칙(3차 — 빈·적재 주행 프로필)")]
    [SerializeField, Tooltip("광차 규칙(MineCartRules.asset — 빈·적재 주행 프로필·공통 주행 값). 비면 코드 안 기본값(같은 값)을 쓴다.")]
    private MineCartRulesSO rules;

    private MineCartDriveProfile profile;
    private MineCartDriveProfile fallbackEmpty, fallbackLoaded;

    /// <summary>광차 규칙 에셋(없으면 null — 코드 안 기본값으로 달린다).</summary>
    public MineCartRulesSO Rules => rules;

    /// <summary>
    /// 지금 화물 상태의 주행 프로필. 규칙 에셋이 가진 공유 인스턴스라 읽기 전용이다(값을 바꾸면 Play 중 에셋 메모리가 바뀌어
    /// Editor가 닫힐 때 MineCartRules.asset에 저장될 수 있다). 시험에서 값을 바꿔야 하면 Object.Instantiate한 규칙 사본을 rules에 넣는다.
    /// </summary>
    public MineCartDriveProfile Profile => profile ??= ProfileFor(HasCargo);

    /// <summary>화물 상태별 주행 프로필(규칙 에셋이 없으면 코드 안 기본값). Profile과 같이 공유 인스턴스 — 읽기 전용, 수정 금지.</summary>
    public MineCartDriveProfile ProfileFor(bool loaded)
    {
        if (rules != null) return rules.For(loaded);
        if (loaded) return fallbackLoaded ??= MineCartRulesSO.Default(true);
        return fallbackEmpty ??= MineCartRulesSO.Default(false);
    }

    /// <summary>적 공격·함정 피해와 적 조준의 대상인지(쓸 수 있고 화물을 실음 — 사용자 결정 D2).</summary>
    public bool Vulnerable => Usable && HasCargo;

    /// <summary>화물 상태가 바뀌었다(풀 재사용 OnPropSpawned·Place·Restore·FinishLoading·Unload·Explode가 SetCargo로 알린다).</summary>
    public event Action<MineCart> CargoChanged;

    private float SlopeAccel => rules != null ? rules.slopeAccel : MineCartRulesSO.DefaultSlopeAccel;
    private float OverspeedDrag => rules != null ? rules.overspeedDrag : MineCartRulesSO.DefaultOverspeedDrag;
    private float JunctionDrag => rules != null ? rules.junctionDrag : MineCartRulesSO.DefaultJunctionDrag;
    // 구르는 소리 정규화 기준만 빈 광차 순항으로 고정한다(의도 — 적재 광차는 최고 14에서도 세기 약 0.64 이하로 더 조용하게 들린다).
    // 바퀴 불꽃(가속·과속)은 지금 프로필의 순항·최고 기준이다.
    private float SoundCruise => Mathf.Max(1f, ProfileFor(false).cruiseSpeed);

    // 화물 변화는 이 한 곳으로 모은다(설계 3.11-3 순서: 대입 → 프로필 → 무적 → 외형 → 조준점 → 체력바 → 알림).
    private void SetCargo(bool loaded)
    {
        bool changed = HasCargo != loaded;
        HasCargo = loaded;
        ApplyCargoState();
        if (!changed) return;
        try { CargoChanged?.Invoke(this); }
        catch (Exception e) { Debug.LogException(e, this); }
    }

    // 화물 상태를 프로필·피격 상자 무적·적재물 외형·조준점·체력바에 반영한다(알림 없음 — 알림은 SetCargo가 한다).
    private void ApplyCargoState()
    {
        profile = ProfileFor(HasCargo);
        if (hurtbox != null) hurtbox.IsInvincible = !HasCargo;
        if (cargo != null) cargo.SetActive(HasCargo);
        if (view != null) view.SetLoad(HasCargo);   // 폐광 3차 G8: 광석 더미(광석차 load) — 꼭대기 Top도 적재 값으로
        if (aimPoint != null) aimPoint.gameObject.SetActive(Vulnerable);
        if (!HasCargo)
        {
            hitClock = -1f;
            if (healthBar != null) healthBar.SetActive(false);
        }
    }

    // ── 잔해 앞 정지(Barred — 폐광 3차 G4) ─────────────────────────────

    private bool barred;
    private float barrierClock;

    /// <summary>열려 있지 않은 출입구(잔해 막힘·잠김) 앞에 서 있는지(Mode는 Running·속도 0 — 출입구가 열리면 잠시 뒤 같은 방향으로 다시 달린다).</summary>
    public bool Barred => Mode == State.Running && barred;

    /// <summary>막혀 선 출입구 포트(Barred가 아니면 null).</summary>
    public IMineRailPortal BarrierPort { get; private set; }

    /// <summary>막힌 출입구 앞에 섰다(들어갈 때 한 번).</summary>
    public event Action<MineCart, IMineRailPortal> BarrierReached;

    /// <summary>막힌 출입구 앞에서 다시 출발했다(출입구가 열려 같은 방향으로, 또는 반대 방향키로 반대로 — 한 번).</summary>
    public event Action<MineCart> BarrierCleared;

    private float BarrierResumeDelay => rules != null ? rules.barrierResumeDelay : MineCartRulesSO.DefaultBarrierResumeDelay;   // 규칙 에셋이 비었으면 코드 기본값

    // 막힌 출입구 앞에 선다(RunOnRail이 정차 자리에 닿은 틱에 Park 대신 부른다). 진행 방향(cursor.Direction)은 그대로 둔다.
    private void EnterBarrier(IMineRailPortal port)
    {
        barred = true;
        BarrierPort = port;
        barrierClock = 0f;
        speed = 0f;
        held = false;
        Braking = false;
        sparkPulse = 1f;
        if (view != null) view.SetBeacons(false);
        Play(brakeFeedback, transform.position);
        try { BarrierReached?.Invoke(this, port); }
        catch (Exception e) { Debug.LogException(e, this); }
    }

    // Barred 유지(RunOnRail 맨 앞에서 매 물리 틱). 다시 출발했으면 true(이번 틱은 평소 주행으로 이어 간다), 아직 서 있으면 false.
    private bool HoldAtBarrier(float dt)
    {
        int steer = SteerInput;
        if (steer != 0 && steer == -SignOf(cursor.Heading))
        {
            // 반대 방향키(기존 방향 전환 결정 유지): 이미 서 있으므로 제동 없이 진행 부호를 뒤집어 출발 속도로 나간다.
            cursor.Direction = -cursor.Direction;
            speed = Profile.departSpeed;
            Reversals++;
            Play(reverseFeedback, transform.position);
            ResumeFromBarrier();
            return true;
        }
        var port = BarrierPort;
        if (port == null || port.PortalOpen)
        {
            // 열린 뒤 지연 시간을 센다(고정 틱 누적 오차는 1e-4초 안에서 맞춘다).
            barrierClock += dt;
            if (port == null || barrierClock + 1e-4f >= BarrierResumeDelay)
            {
                speed = Profile.departSpeed;   // 같은 방향 그대로(Depart의 방향 뒤집기를 거치지 않는다)
                ResumeFromBarrier();
                return true;
            }
        }
        else barrierClock = 0f;   // 다시 막히면 처음부터 센다
        speed = 0f;
        held = false;
        Braking = false;
        return false;
    }

    private void ResumeFromBarrier()
    {
        held = false;
        Braking = false;
        sparkPulse = 1f;
        if (view != null) view.SetBeacons(true);
        ClearBarrier(true);
    }

    // 막힘을 푼다. notify면 BarrierCleared를 알린다(다시 출발할 때만 — 순간이동·폭발·정차·공중·풀 반환은 알림 없이 푼다).
    private void ClearBarrier(bool notify)
    {
        bool was = barred;
        barred = false;
        BarrierPort = null;
        barrierClock = 0f;
        if (!was || !notify) return;
        try { BarrierCleared?.Invoke(this); }
        catch (Exception e) { Debug.LogException(e, this); }
    }
}
