using System.Collections.Generic;
using System.Reflection;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

// FixedMotionPresentation이 Player 표시 위치를 계산한 뒤, CinemachineFollow의 Body 단계에서 몸 중심을 추적한다.
// 두 축의 감쇠는 고정한다. 두꺼운 바닥은 화면 비율로 여백을 두고, 방의 최종 경계는 Confiner2D가 정한다.
// 방의 줌은 추적 대상과 독립적이다. 컷씬·보스 등장에서는 위치만 원래 Cinemachine에 넘긴다.
[DisallowMultipleComponent]
[AddComponentMenu("Cinemachine/Procedural/Extensions/Player Camera Framing")]
public sealed class PlayerCameraFraming : CinemachineExtension
{
    /// <summary>프레이밍 상태(검증·디버그용 읽기 전용 값).</summary>
    public struct State
    {
        public int frame;
        public float weight;
        public bool lockedY;
        public float look, ortho;
        public Vector2 body, aim, target, framed, output;
    }

    private static readonly PropertyInfo ExtensionsProperty =
        typeof(CinemachineVirtualCameraBase).GetProperty("Extensions", BindingFlags.Instance | BindingFlags.NonPublic);
    private static State lastState;

    /// <summary>가장 최근에 Player를 프레이밍한 VCam의 상태.</summary>
    public static State Last => lastState;

    /// <summary>Play 중 비교용 켜기·끄기(저장하지 않는다). null이면 설정 에셋의 framingEnabled를 따른다.</summary>
    public static bool? RuntimeOverride { get; set; }

    /// <summary>
    /// 세로 고정 방에서는 화면 아랫변을 이 월드 높이에 두고 가로만 Player를 따라간다.
    /// 크레인에 매달려도 바닥의 보스가 화면에 남는다.
    /// DungeonManager가 방에 들어갈 때 켜고 나갈 때 끈다.
    /// </summary>
    public static float? LockedBottomY { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        RuntimeOverride = null;
        LockedBottomY = null;
        lastState = default;
    }

    private const int FloorDepthRows = 3;
    private Room room;
    private bool hasState, approachingFloor;
    private int lastFrame = -10;
    private float weight, lastLens;
    private float floorLift, floorVelocity;
    private Vector2 current, velocity, lastBody, aim, aimVelocity;
    private PlayerController aimOwner;
    private PlayerStarShotAim rifle;
    private PlayerRailgunAim railgun;
    private Vector2 lead, leadVelocity, leadGoal;
    private float holdLeft;
    private int lookSign;
    private float look, lookVelocity, lookHeld;

    // 방 밖의 이동 연출은 같은 기본값을 사용하되 출발·도착 방과의 보간은 각 이동 카메라가 담당한다.
    public static float LensFor(Room room, float fallback)
    {
        var settings = CameraFramingSO.Default;
        if (settings == null || !(RuntimeOverride ?? settings.framingEnabled)) return fallback;
        return Mathf.Max(.1f, settings.playerOrthographicSize + (room != null ? room.CameraZoomOffset : 0f));
    }

    /// <summary>VCam에 프레이밍 확장이 없으면 붙인다.</summary>
    public static void Ensure(CinemachineCamera camera)
    {
        if (camera == null || camera.TryGetComponent<PlayerCameraFraming>(out _)) return;
        camera.gameObject.AddComponent<PlayerCameraFraming>();
    }

    protected override void ConnectToVcam(bool connect)
    {
        base.ConnectToVcam(connect);
        // 방 안의 메뉴 전용 카메라는 패널 배치에 맞춘 원본 렌즈를 유지한다.
        room = connect && GetComponentInParent<IUIInputReceiver>(true) == null ? GetComponentInParent<Room>(true) : null;
        // Prefab에 먼저 붙은 확장(Confiner2D 등)보다 앞에서 위치를 정해야 경계 보정이 프레이밍 결과에 적용된다.
        if (connect && ComponentOwner != null && ExtensionsProperty?.GetValue(ComponentOwner) is List<CinemachineExtension> list && list.Remove(this))
            list.Insert(0, this);
    }

    public override void OnTargetObjectWarped(CinemachineVirtualCameraBase vcam, Transform target, Vector3 positionDelta)
    {
        base.OnTargetObjectWarped(vcam, target, positionDelta);
        if (!hasState) return;
        Vector2 d = positionDelta;
        if (LockedBottomY.HasValue) d.y = 0f;
        current += d;
        lastBody += (Vector2)positionDelta;
    }

    public override void ForceCameraPosition(CinemachineVirtualCameraBase vcam, Vector3 pos, Quaternion rot) => hasState = false;

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage == CinemachineCore.Stage.Body) Frame(vcam, ref state, deltaTime);
    }

    private void Frame(CinemachineVirtualCameraBase vcam, ref CameraState state, float deltaTime)
    {
        var settings = CameraFramingSO.Default;
        var camera = vcam as CinemachineCamera;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        Vector3 output = state.RawPosition;
        int frame = Time.frameCount;
        if (settings == null || camera == null || !state.Lens.Orthographic)
        {
            weight = 0f;
            hasState = false;
            return;
        }
        // Pioneer 전용 렌즈는 결투가 끝난 뒤 같은 방에서 재생되는 입구 붕괴 카메라까지 보존한다.
        var roomCamera = room != null && room.VirtualCamera != null ? room.VirtualCamera : camera;
        bool duel = roomCamera.TryGetComponent<BossDuelFraming>(out _);
        if (room != null && !duel)
        {
            // 지형 생성용 원본 Lens는 보존하고 Confiner가 경계를 계산하기 전에 출력 렌즈를 정한다.
            var lens = state.Lens;
            lens.OrthographicSize = LensFor(room, lens.OrthographicSize);
            state.Lens = lens;
            if (lastLens != lens.OrthographicSize && camera.TryGetComponent<CinemachineConfiner2D>(out var confiner))
                confiner.InvalidateLensCache();
            lastLens = lens.OrthographicSize;
        }
        if (player == null)
        {
            weight = 0f;
            hasState = false;
            return;
        }
        if (frame == lastFrame)
        {
            // 같은 프레임에 이 VCam 갱신이 또 오면 상태를 더 진행하지 않고 같은 위치만 다시 놓는다.
            if (weight > 0f) state.RawPosition = Place(output);
            return;
        }
        bool follows = (RuntimeOverride ?? settings.framingEnabled) && camera.Follow != null && FixedMotionPresentation.SourceOf(camera.Follow) == player.transform
            && camera.GetCinemachineComponent(CinemachineCore.Stage.Body) is CinemachineFollow;
        bool continuous = hasState && deltaTime >= 0f && frame == lastFrame + 1;
        lastFrame = frame;
        float dt = deltaTime >= 0f ? deltaTime : Time.deltaTime;
        float step = continuous ? dt / Mathf.Max(.01f, settings.blendTime) : 1f;
        weight = Mathf.MoveTowards(weight, follows ? 1f : 0f, step);

        FixedMotionBody.GetPresentationPose(player.transform, out var bodyPosition, out _);
        Vector2 body = bodyPosition;
        float ortho = state.Lens.OrthographicSize;
        float scale = ortho / Mathf.Max(.01f, settings.referenceOrthographicSize);
        float snap = settings.snapDistance * Mathf.Max(1f, scale);
        bool cut = !continuous || (body - lastBody).sqrMagnitude > snap * snap;
        lastBody = body;
        hasState = true;
        if (weight <= 0f)
        {
            current = output;
            velocity = aim = aimVelocity = Vector2.zero;
            ResetFireAim();
            approachingFloor = false;
            floorLift = floorVelocity = 0f;
            look = lookVelocity = lookHeld = 0f;
            lookSign = 0;
            return;
        }

        // 방의 FollowOffset은 시설·컷씬용 원본에만 남긴다. 일반 추적은 점프 높이·속도·착지와 관계없이 같은 기준을 쓴다.
        bool lockedY = LockedBottomY.HasValue;
        // 세로 고정과 Pioneer 결투가 우선이다. 발판 끝과 이륙 순간에는 보정량만 부드럽게 푼다.
        float lift = 0f;
        bool landing = !player.IsGrounded && player.Velocity.y < 0f;
        if (follows && !lockedY && !duel && (landing || player.IsGrounded && player.Velocity.y <= .5f))
        {
            // 바닥 판정은 월드 칸 수, 노출량은 화면 비율이다. 낙하 때는 바닥이 이 선에 닿는 순간부터
            // 같은 하한을 적용해 착지 직전에 화면이 바닥 속으로 내려갔다가 다시 올라오지 않게 한다.
            float centerHeight = ortho * (1f - 2f * settings.floorViewport);
            if (player.Motor.TryGetSolidFloor(FloorDepthRows, out float surfaceY, landing ? centerHeight : 0f))
                lift = Mathf.Max(0f, surfaceY + centerHeight - (landing ? body.y : player.transform.position.y));
        }
        // 착지한 첫 틱까지 하한을 이어서, 마지막 물리 틱의 낙하량이 카메라에 남지 않게 한다.
        bool touchDown = approachingFloor && player.IsGrounded;
        approachingFloor = landing && lift > 0f;
        if (cut || lockedY || duel || ((landing || touchDown) && lift > floorLift))
        {
            floorLift = lift;
            floorVelocity = 0f;
        }
        else if (dt > 0f)
            floorLift = Mathf.SmoothDamp(floorLift, lift, ref floorVelocity, .2f, Mathf.Infinity, dt);

        // 마우스 거리와 위쪽 한계는 바닥 보정 후의 구도로 계산한다. 이미 움직인 카메라가 다시 이동량을 키우지 않는다.
        bool input = follows && player.isActiveAndEnabled && player.CanReceiveInput && CanUseInput();
        bool firing = UpdateFireAim(player, settings, input && !duel, lockedY, ortho, dt, cut);
        UpdateLook(player, settings, input && !lockedY && !firing, scale, dt, cut);
        Vector2 target = body + aim;
        target.y = lockedY ? LockedBottomY.Value + ortho : target.y + floorLift + look;
        if (cut)
        {
            current = target;
            velocity = Vector2.zero;
        }
        else if (dt > 0f)
        {
            current.x = Mathf.SmoothDamp(current.x, target.x, ref velocity.x, settings.smoothTimeX, Mathf.Infinity, dt);
            current.y = Mathf.SmoothDamp(current.y, target.y, ref velocity.y, settings.smoothTimeY, Mathf.Infinity, dt);
        }
        // 내부 위치가 Confiner 상자의 실제 한계를 넘어가면 그 축은 멈춘다(경계 밖에서 되돌아오는 지연이 없게).
        // Confiner2D의 감속 거리·모서리 감쇠는 이 뒤 출력에만 그대로 적용된다(그 보정은 내부 상태에 섞지 않는다).
        HardLimit(camera, state.Lens);
        state.RawPosition = Place(output);
        lastState = new State
        {
            frame = frame, weight = weight, lockedY = lockedY, ortho = ortho, body = body,
            look = look, aim = aim + lead, target = target + lead, framed = state.RawPosition, output = output,
        };
    }

    private void ResetFireAim()
    {
        lead = leadVelocity = leadGoal = Vector2.zero;
        holdLeft = 0f;
    }

    // 평상시의 총신 회전과 사격을 구분한다. G3는 커서 대신 회전 속도가 적용된 광선의 실제 축을 따른다.
    private Vector2 FireDirection(PlayerController player, out bool beam)
    {
        beam = false;
        var attack = player.AbilityManager != null ? player.AbilityManager.AttackAbility : null;
        if (attack == null || !attack.isActiveAndEnabled || attack.IsStoringSkill) return default;
        if (aimOwner != player)
        {
            aimOwner = player;
            rifle = attack.GetComponent<PlayerStarShotAim>();
            railgun = RailgunWeaponSO.FindAim(player);
        }
        if (railgun != null && railgun.isActiveAndEnabled)
        {
            beam = attack.SelectedWeaponView is LaserWeaponSO && railgun.IsAiming
                && attack.AttackPhase is AbilityState.Windup or AbilityState.Execute;
            if (beam) return railgun.Direction;
            if (attack.IsRailgunPrimaryActive || !attack.IsActive) return railgun.Sector.FiringDirection;
        }
        return rifle != null && rifle.isActiveAndEnabled && (attack.IsStarShotActive || !attack.IsActive)
            ? rifle.Sector.FiringDirection : default;
    }

    private bool UpdateFireAim(PlayerController player, CameraFramingSO settings, bool input, bool lockedY, float ortho, float dt, bool cut)
    {
        if (cut || !input || settings.fireAimLead == Vector2.zero) ResetFireAim();
        if (!input || settings.fireAimLead == Vector2.zero) return false;

        Vector2 direction = FireDirection(player, out bool beam);
        bool firing = direction.sqrMagnitude > .0001f;
        if (firing)
        {
            float amount = 1f;
            if (!beam && settings.scaleFireAimByCursor && player.UsesMouseAim && Mouse.current != null && Camera.main is Camera view)
            {
                Vector2 cursor = view.ScreenToViewportPoint(Mouse.current.position.ReadValue());
                Vector2 offset = new((cursor.x - .5f) * view.aspect, cursor.y - .5f);
                float distance = (offset * (2f * ortho) + Vector2.up * floorLift).magnitude;
                amount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.6f, 7f, distance));
            }
            leadGoal = Vector2.Scale(direction, settings.fireAimLead) * (amount * ortho / Mathf.Max(.1f, settings.playerOrthographicSize));
            holdLeft = settings.fireAimHold;
        }
        else holdLeft = Mathf.Max(0f, holdLeft - dt);

        bool returning = !firing && holdLeft <= 0f;
        if (returning) leadGoal = default;
        // 사격실 표준 전환과 같은 임계 감쇠. 몸을 따라가는 감쇠와 분리해 두 번 보간하지 않는다.
        float time = (returning ? settings.fireAimReturn : settings.fireAimEnter) * .43f;
        if (time <= 0f) { lead = leadGoal; leadVelocity = default; }
        else if (dt > 0f)
        {
            lead.x = Mathf.SmoothDamp(lead.x, leadGoal.x, ref leadVelocity.x, time, Mathf.Infinity, dt);
            lead.y = Mathf.SmoothDamp(lead.y, leadGoal.y, ref leadVelocity.y, time, Mathf.Infinity, dt);
        }
        // 위를 겨눠도 몸 아래에 화면 높이의 12%를 남긴다. 세로 고정 방에서는 가로만 이동한다.
        float upper = Mathf.Max(0f, .76f * ortho - floorLift);
        if (lockedY || lead.y > upper)
        {
            lead.y = leadGoal.y = lockedY ? 0f : upper;
            leadVelocity.y = 0f;
        }
        if (returning && lead.sqrMagnitude < .00000025f && leadVelocity.sqrMagnitude < .0001f) ResetFireAim();
        return !returning;
    }

    // 사격 중에는 제자리 둘러보기와 별도 마우스 이동량을 중첩하지 않는다.
    private void UpdateLook(PlayerController player, CameraFramingSO settings, bool input, float scale, float dt, bool cut)
    {
        bool standing = input && player.IsGrounded && player.Velocity.sqrMagnitude < .25f;
        float y = standing && InputManager.Instance != null ? InputManager.Instance.Move.y : 0f;
        int sign = y > .5f ? 1 : y < -.5f ? -1 : 0;
        lookHeld = !cut && sign != 0 && sign == lookSign ? lookHeld + dt : 0f;
        lookSign = sign;
        float goal = sign != 0 && lookHeld >= settings.lookDelay ? (sign > 0 ? settings.lookUp : -settings.lookDown) * scale : 0f;
        Vector2 aimGoal = Vector2.zero;
        if (input && settings.mouseAimLead != Vector2.zero && player.UsesMouseAim && Mouse.current != null && Camera.main is Camera view)
        {
            Vector3 viewport = view.ScreenToViewportPoint(Mouse.current.position.ReadValue());
            aimGoal = new Vector2(Mathf.Clamp(viewport.x * 2f - 1f, -1f, 1f) * settings.mouseAimLead.x,
                                  Mathf.Clamp(viewport.y * 2f - 1f, -1f, 1f) * settings.mouseAimLead.y) * scale;
        }
        if (cut)
        {
            look = goal;
            lookVelocity = 0f;
            aim = aimGoal;
            aimVelocity = Vector2.zero;
        }
        else if (dt > 0f)
        {
            look = Mathf.SmoothDamp(look, goal, ref lookVelocity, standing ? settings.lookSmoothTime : settings.smoothTimeY, Mathf.Infinity, dt);
            aim = Vector2.SmoothDamp(aim, aimGoal, ref aimVelocity, .35f, Mathf.Infinity, dt);
        }
    }

    // VCam Confiner2D의 상자(BoxCollider2D) 안에서 화면이 머물 수 있는 중심 범위로 내부 위치를 자른다. 다각형·회전 범위는 Confiner2D가 출력에서 맡는다.
    private void HardLimit(CinemachineCamera camera, LensSettings lens)
    {
        if (!camera.TryGetComponent<CinemachineConfiner2D>(out var confiner) || !confiner.enabled || !(confiner.BoundingShape2D is BoxCollider2D box)) return;
        var frame = box.transform;
        if (Mathf.Abs(frame.eulerAngles.z) > .01f && Mathf.Abs(frame.eulerAngles.z - 360f) > .01f) return;
        Vector2 center = frame.TransformPoint(box.offset);
        Vector3 scale = frame.lossyScale;
        Vector2 half = new(Mathf.Abs(box.size.x * scale.x) * .5f, Mathf.Abs(box.size.y * scale.y) * .5f);
        float halfH = lens.OrthographicSize, halfW = halfH * lens.Aspect;
        float rangeX = Mathf.Max(0f, half.x - halfW), rangeY = Mathf.Max(0f, half.y - halfH);
        float x = Mathf.Clamp(current.x, center.x - rangeX, center.x + rangeX);
        float y = Mathf.Clamp(current.y, center.y - rangeY, center.y + rangeY);
        if (!Mathf.Approximately(x, current.x)) { current.x = x; velocity.x = 0f; }
        if (!Mathf.Approximately(y, current.y)) { current.y = y; velocity.y = 0f; }
    }

    private Vector3 Place(Vector3 output)
    {
        float w = weight >= 1f ? 1f : weight * weight * (3f - 2f * weight);
        return new Vector3(Mathf.Lerp(output.x, current.x + lead.x, w), Mathf.Lerp(output.y, current.y + lead.y, w), output.z);
    }

    private static bool CanUseInput()
    {
        var ui = UIManager.Instance;
        return ui == null || (!ui.BlocksGameplayInput && !ui.HasActiveInputUI);
    }
}
