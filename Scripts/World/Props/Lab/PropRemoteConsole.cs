using System;
using UnityEngine;

/// <summary>
/// 9차(2026-12-03): 원격 콘솔이 연결된 서버 홀 장치 이름을 묻는 접점(선택 — DungeonManager가 구현). 콘솔은 DungeonFacilityHost.Current as IDungeonRemoteLinkSource로 찾는다.
/// </summary>
public interface IDungeonRemoteLinkSource
{
    /// <summary>이 콘솔이 조종할 서버 홀 장치 이름(층 포함 — "1층 게틀링"). 무기 콘솔이 아니거나 연결이 없으면 빈 문자열.</summary>
    string LinkedDeviceLabel(PropRemoteConsole console);
}

/// <summary>
/// 원격 방어 콘솔(연구소 3차, 2026-12-01 사용자 요청 — DESIGN_V3 §3.3). 방 곳곳에 놓여, 그 방을 제압한 뒤 상호작용(↑)하면
/// 게틀링·레이저포는 화면이 서버 홀로 바뀌고(Player는 그 자리) 서버 홀 방어 장치를 조종한다.
/// 방어막 즉시 재생성·서버 회복은 그 자리에서 바로 작동한다(콘솔마다 던전당 1회 — 방을 다시 세워도 던전이 기억, 무기 콘솔은 무한 — 4차).
/// 9차(2026-12-03 사용자 — '생성된 전체 방의 절반에만 원격 방어 시설', '원격 방어 시설도 시설마다 연결된 방어 체계가 달라야'): 무기 콘솔(게틀링·레이저포)은
/// 생성 때 서버 홀을 뺀 방의 절반에만 서고(DungeonGenerator.PlanRemoteConsoles — 고르지 않은 방의 무기 콘솔은 세우지 않는다), 콘솔마다 서버 홀 장치 한 대
/// ("1층 게틀링" — LinkedDeviceLabel)에 묶여 그 장치만 조종한다. 방어막 재생성·서버 회복 콘솔은 적을 죽이는 장치가 아니라 예외로 템플릿 자리에 늘 선다.
/// 배치 설정 consoleKind(값 = LabDefenseKind 정수 — 템플릿에 그대로 저장): 0 게틀링 원격 · 1 레이저포 원격 · 3 방어막 즉시 재생성 · 4 서버 회복.
/// 7차(2026-12-02 사용자 — 전격 수류탄 방어 시설 삭제): 값 2(옛 전격 수류탄 원격)는 삭제된 종류다. 선택지에서 뺐고(격자 Tool 드롭다운에서는 고를 수 없는
/// 구분선 — 3·4 값을 당기지 않으려고 자리만 남김), 저장값이 2인 옛 배치는 아이콘 없이 꺼진 화면의 쓸 수 없는 콘솔로 둔다(안내·상호작용 없음).
/// 자식: Visual/Base, Visual/Screen(상태 색), Visual/Icons/Gatling·Laser·Shield·Repair(종류 아이콘 — 하나만 켬), Visual/Lights, Interact.
/// </summary>
[DisallowMultipleComponent]
public sealed class PropRemoteConsole : MonoBehaviour, IDungeonPropSettings, IDungeonPropPart, IFacilityInteractTarget, IFacilityHighlightSource, IFacilityBusy
{
    /// <summary>
    /// 배치 설정 consoleKind의 선택지(순번 = 저장값 = LabDefenseKind 정수 0~4 — 격자 Tool 드롭다운이 순번을 값으로 저장한다).
    /// 7차: 값 2(삭제된 전격 수류탄 원격) 자리는 빈 문자열 — Unity 드롭다운은 빈 항목을 고를 수 없는 구분선으로 그린다(Layer·Tag 칸의 'Add …' 앞 구분선과 같은 방식).
    /// </summary>
    public static readonly string[] KindOptions = { "게틀링 원격", "레이저포 원격", "", "방어막 즉시 재생성", "서버 회복" };
    /// <summary>쓸 수 있는 콘솔 종류(값 순서 — 0·1·3·4). 종류를 돌 때는 KindOptions 대신 이것을 쓴다.</summary>
    public static readonly LabDefenseKind[] Kinds = { LabDefenseKind.Gatling, LabDefenseKind.LaserCannon, LabDefenseKind.ShieldRestore, LabDefenseKind.ServerRepair };
    // 종류 아이콘 자식 이름(Kinds와 같은 순서 — Visual/Icons/<이름>).
    private static readonly string[] IconNames = { "Gatling", "Laser", "Shield", "Repair" };
    private static WaveDeviceParameter KindParameter => new WaveDeviceParameter("consoleKind", "콘솔 종류",
        "게틀링·레이저포는 서버 홀 장치 한 대를 원격 조종(9차 — 생성 때 서버 홀을 뺀 방의 절반에만 서고 콘솔마다 연결 장치가 다르다), "
        + "방어막 재생성·서버 회복은 늘 서고 바로 작동(콘솔마다 던전당 1회).", KindOptions, 0f, true);

    [SerializeField, Tooltip("방어막 재생성·서버 회복이 작동할 때(LabShieldRestore·LabServerRepair — 비우면 호스트 기본)")] private FeedbackDataSO activateFeedback;
    [SerializeField, Tooltip("1회 콘솔이 소진될 때(LabConsoleSpent)")] private FeedbackDataSO spentFeedback;

    private LabDefenseKind kind = LabDefenseKind.Gatling;
    private Renderer[] screen, lights;
    private readonly GameObject[] icons = new GameObject[IconNames.Length];
    private float clock, flash;
    private bool cached, spentShown, warned;

    public LabDefenseKind Kind => kind;
    /// <summary>쓸 수 있는 종류인지(7차 — 저장값 2(삭제된 전격) 등 옛 배치는 false: 아이콘 없이 꺼진 화면, 안내·상호작용 없음).</summary>
    public bool Usable => IsUsableKind(kind);
    /// <summary>던전당 1회 종류인지(방어막·회복 — 4차부터 무기 콘솔은 무한히 쓴다).</summary>
    public bool OneShot => kind == LabDefenseKind.ShieldRestore || kind == LabDefenseKind.ServerRepair;
    public FeedbackDataSO ActivateFeedback => activateFeedback;
    /// <summary>무기 원격 콘솔(게틀링·레이저포)인지.</summary>
    public bool IsWeapon => kind == LabDefenseKind.Gatling || kind == LabDefenseKind.LaserCannon;
    /// <summary>9차: 이 콘솔이 조종할 서버 홀 장치 이름(층 포함 — "1층 게틀링"). 지원 콘솔이거나 연결이 없으면(던전 밖·격자 Tool 미리보기) 빈 문자열.</summary>
    public string LinkedDeviceLabel => IsWeapon && DungeonFacilityHost.Current is IDungeonRemoteLinkSource source ? source.LinkedDeviceLabel(this) ?? "" : "";
    /// <summary>9차: 콘솔 이름 — 무기 콘솔은 연결 장치 포함("1층 게틀링 원격"), 연결이 없거나 지원 콘솔이면 종류 이름(KindName).</summary>
    public string DisplayName
    {
        get
        {
            string linked = LinkedDeviceLabel;
            return linked.Length > 0 ? linked + " 원격" : KindName(kind);
        }
    }
    private static IDungeonRemoteHost Host => DungeonFacilityHost.Current as IDungeonRemoteHost;
    public bool FacilityReady => Usable && Host != null && Host.CanUseConsole(this);
    public bool FacilityBusy => false;

    public WaveDeviceParameter[] PropParameters => new[] { KindParameter };

    /// <summary>쓸 수 있는 콘솔 종류 값인지(0·1·3·4 — 값 2 삭제된 전격·범위 밖은 false).</summary>
    public static bool IsUsableKind(LabDefenseKind kind) => Array.IndexOf(Kinds, kind) >= 0;

    /// <summary>종류 이름(값 기준 — 쓸 수 없는 값이면 '삭제된 종류 n').</summary>
    public static string KindName(LabDefenseKind kind) => IsUsableKind(kind) ? KindOptions[(int)kind] : "삭제된 종류 " + (int)kind;

    /// <summary>배치 정보의 콘솔 종류(지도 배지용 — 실물 없이 배치 설정에서 읽는다). 저장값 그대로(0~4)라 옛 값 2도 그대로 온다 — IsUsableKind로 거른다.</summary>
    public static LabDefenseKind KindOf(WaveSpawnInfo info) => ReadKind(info != null ? info.deviceSettings : null);

    public void ApplyPropSettings(WaveDeviceSetting[] overrides)
    {
        kind = ReadKind(overrides);
        ShowIcon();
    }

    // 배치 설정 값(0~4 그대로 — 값을 당기거나 바꾸지 않는다. 값 2는 삭제된 종류로 남아 쓸 수 없는 콘솔이 된다).
    private static LabDefenseKind ReadKind(WaveDeviceSetting[] overrides)
        => (LabDefenseKind)Mathf.Clamp(Mathf.RoundToInt(LabPropSettings.Read(overrides, KindParameter)), 0, KindOptions.Length - 1);

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range) { range = default; return false; }

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        screen = LabPropSettings.Renderers(transform, "Visual/Screen");
        lights = LabPropSettings.Renderers(transform, "Visual/Lights");
        for (int i = 0; i < IconNames.Length; i++)
        {
            var t = LabPropSettings.Find(transform, "Visual/Icons/" + IconNames[i]);
            icons[i] = t != null ? t.gameObject : null;
        }
    }

    // 종류 아이콘 하나만 켠다(격자 Tool 미리보기에서도 — Edit Mode에서 설정을 적용할 때 불린다). 쓸 수 없는 종류면 모두 끈다.
    private void ShowIcon()
    {
        Cache();
        int slot = Array.IndexOf(Kinds, kind);
        for (int i = 0; i < icons.Length; i++)
            if (icons[i] != null && icons[i].activeSelf != (i == slot)) icons[i].SetActive(i == slot);
    }

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        ShowIcon();
        flash = 0f;
        spentShown = false;
        if (!Usable && !warned)
        {
            warned = true;
            Debug.LogWarning($"[PropRemoteConsole] {name}: 배치 설정 consoleKind {(int)kind}는 쓸 수 없는 종류입니다(7차에 전격 수류탄 원격 삭제 — 0·1·3·4만). 꺼진 콘솔로 둡니다.", this);
        }
        Apply();
    }

    public void OnPropReturning(DungeonProp prop) { }

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point)
        => Usable && Host != null && Host.CanUseConsole(this) && FacilityAccess.CanUse(player);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!Usable || Host == null || !FacilityAccess.CanUse(player) || !Host.TryUseConsole(this)) { point?.Reject(); return; }
        flash = 1f;
    }

    /// <summary>1회 콘솔이 방금 소진됐다(호스트가 부른다 — 소리·진동).</summary>
    public void PlaySpent()
    {
        flash = 1.2f;
        LabFeedback.Play(spentFeedback, transform.position);
    }

    private void Update()
    {
        if (!cached) return;
        clock += Time.deltaTime;
        if (flash > 0f) flash = Mathf.Max(0f, flash - Time.deltaTime * 2f);
        Apply();
    }

    private void Apply()
    {
        var host = Host;
        bool spent = host != null && host.ConsoleSpent(this);
        bool ready = Usable && host != null && host.CanUseConsole(this);
        if (spent != spentShown) spentShown = spent;
        var role = kind == LabDefenseKind.ServerRepair ? LabColors.Ready : LabColors.Function;
        // 소진한 1회 콘솔·쓸 수 없는 종류(7차 — 옛 값 2)는 화면·표시등을 끈다.
        if (spent || !Usable)
        {
            LabPropSettings.Tint(screen, LabColors.Off, .1f);
            LabPropSettings.Tint(lights, LabColors.Off, 0f);
            return;
        }
        float pulse = ready ? 1.1f + Mathf.Sin(clock * 3f) * .25f + flash * 1.5f : .35f;
        LabPropSettings.Tint(screen, ready ? role : Color.Lerp(LabColors.Off, role, .35f), pulse);
        LabPropSettings.Tint(lights, ready ? role : LabColors.Off, ready ? 1.2f + flash : .2f);
    }
}
