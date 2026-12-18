using Unity.Cinemachine;
using UnityEngine;

// 납도 차징과 발도 초반만 합성한다. 이동, 판정, Animator의 Transform은 그대로 둔다.
internal sealed class SwordGearChargeVisual : ISignalSource6D
{
    private readonly PlayerController player;
    private readonly Transform parent;
    private readonly SwordGearChargeRig playerRig;
    private SwordGearChargeRig rig;
    private SwordFinisherMotion finisher;
    private int direction, releaseFrame;
    private WeaponBaseSO skill;
    internal bool Linking => skill != null;
    private readonly SwordGearChargeCanvas canvas;
    private readonly SwordGearChargeEffects effects;
    private readonly SwordGearChargeTiming timing;
    private readonly SpriteRenderer dim;
    private Camera output;
    private Vector2 shake;

    internal bool Active { get; private set; }

    internal static SwordGearChargeVisual Create(Transform parent, PlayerController player,
        PlayerWeaponDataSO data, Shader shader)
    {
        if (shader == null || !shader.isSupported || player == null || player.model == null) return null;
        var model = player.model.transform;
        var gear = model.Find("Circle")?.GetComponent<SpriteRenderer>();
        var hub = model.Find("Hub")?.GetComponent<SpriteRenderer>();
        var core = model.Find("WeaponModel/Core")?.GetComponent<SpriteRenderer>();
        var sheath = model.Find("WeaponModel/SwordModel/Sheath")?.GetComponent<MeshFilter>();
        var hilt = model.Find("WeaponModel/SwordModel/Hilt")?.GetComponent<MeshFilter>();
        var blade = model.Find("WeaponModel/SwordRig/SwordMain")?.GetComponent<MeshFilter>();
        if (blade?.sharedMesh == null || gear?.sprite == null || hub?.sprite == null || core?.sprite == null ||
            sheath?.sharedMesh == null || hilt?.sharedMesh == null) return null;
        return new SwordGearChargeVisual(parent, player, data, shader, gear, hub, core, sheath, hilt, blade);
    }

    private SwordGearChargeVisual(Transform parent, PlayerController owner, PlayerWeaponDataSO data,
        Shader shader, SpriteRenderer gear, SpriteRenderer hub, SpriteRenderer core, MeshFilter sheath, MeshFilter hilt, MeshFilter blade)
    {
        player = owner;
        this.parent = parent;
        playerRig = new SwordGearChargeRig(gear, hub, core, sheath.GetComponent<Renderer>(),
            blade.GetComponent<MeshRenderer>(), hilt.GetComponent<Renderer>(),
            blade.transform.parent.Find("SwordOff")?.GetComponent<MeshRenderer>(),
            owner.model.transform.Find("SwordArc")?.GetComponent<Renderer>(),
            owner.model.transform.Find("SwordArcOff")?.GetComponent<Renderer>());
        timing = new SwordGearChargeTiming(data);
        canvas = new SwordGearChargeCanvas(parent, shader, gear, hub, core);
        effects = new SwordGearChargeEffects(canvas, sheath.sharedMesh, hilt.sharedMesh, blade.sharedMesh);
        dim = WeaponTraitEffects.MakeSprite("SwordChargeDim", parent, null, 29990);
        dim.sortingLayerName = "Default";
        dim.enabled = false;
    }

    internal void Begin()
    {
        timing.Reset();
        output = Camera.main;
        Active = true;
        rig = playerRig;
        rig.Mask();
    }

    internal void Advance(int stage, float progress, bool cap) =>
        timing.Advance(stage, progress, cap, Time.deltaTime);

    internal bool CanRecover => player != null && player.IsGrounded && !player.IsPerformingAttack
        && !player.AbilityManager.DashAbility.IsActive && !player.AbilityManager.HitAbility.IsActive
        && !player.AbilityManager.InteractAbility.IsActive && !player.Health.IsDead;

    // 추적섬멸은 대상 확정 시점에 원본을 별도로 가리므로 먼저 표시 권한을 돌려준다.
    internal void UsePursuit(SwordGearChargeRig actor, int facing)
    {
        rig.Restore();
        rig = actor;
        direction = facing;
        rig.Mask();
    }

    internal void StartLink(WeaponBaseSO weapon)
    {
        skill = weapon;
        releaseFrame = Time.frameCount;
    }

    internal bool ContinueLink(PlayerWeaponAbility ability, ref float age, float dt, float intensity)
    {
        if (!ability.IsPerformingGearSkill || ability.SelectedWeaponView != skill || !rig.Visible ||
            player.Health.IsDead || player.Health.IsDeathPending) return false;
        if (releaseFrame != Time.frameCount) age += dt;
        if (skill is SwordFinisherWeaponSO) return ContinueFinisher(ref age, intensity);
        if (age >= SwordGearChargeTiming.GlowDuration) return false;

        int facing = rig == playerRig ? player.Facing : direction;
        // 애니메이션의 몸체 중심을 차징의 발밑 기준으로 옮긴 뒤 보간한다.
        var space = Matrix4x4.TRS(Vector3.up * SwordGearChargeCanvas.CenterY, Quaternion.identity,
            new Vector3(facing, 1f, 1f)) * parent.worldToLocalMatrix;
        var pose = timing.Link(age, space, rig);
        // 자세가 일치하는 순간 원본을 먼저 복구하고 남은 시간만 손잡이 잔광을 따라간다.
        if (pose.blend >= 1f) rig.Restore();
        Present(pose, facing, false, intensity);
        return true;
    }

    internal void FinisherGrips(out Vector2 first, out Vector2 held)
    {
        finisher ??= new SwordFinisherMotion(player.model.transform, playerRig, skill.animationSet);
        // 첫 선이 절반 그려진 순간의 손잡이와 시전 직전 검집을 기준점으로 한 번만 계산한다.
        float middle = SwordFinisherSlash.First + SwordFinisherSlash.Beat * .445f;
        var draw = timing.Finisher(middle, 1f, finisher);
        Vector2 World(Vector2 grip) => parent.position + (Vector3)new Vector2(
            grip.x * player.Facing, grip.y - SwordGearChargeCanvas.CenterY);
        first = World(draw.guard);
        held = World(timing.Frame(0f).guard);
    }

    private bool ContinueFinisher(ref float age, float intensity)
    {
        var scene = SwordFinisherCinematic.For(player);
        if (scene == null || scene.Slash == null || !scene.Slash.IsRunning) return false;
        var slash = scene.Slash;
        age = slash.CastTime;
        if (slash.Clock >= SwordGearChargeTiming.GlowDuration) return false;
        dim.enabled = false;
        shake = Vector2.zero;
        if (slash.ActorOpacity <= 0f)
        {
            canvas.Hide();
            return true;
        }
        // 검흔 생성 중에는 본체가 가려진다. 마지막 발도부터는 원래 클립 시계로 돌아온다.
        float clipTime = slash.Clock < 0f ? age : SwordFinisherMotion.Strike + slash.Clock;
        var frame = timing.Finisher(clipTime, slash.ActorOpacity, finisher);
        // 클립이 같은 끝 자세에 합류한 뒤에는 원본만 보이고 검끝의 잔광만 남는다.
        if (clipTime >= 1f)
        {
            rig.Restore();
            frame.finisher = false;
        }
        effects.Draw(frame, player.IsGrounded);
        effects.Transfer(finisher, clipTime, frame);
        canvas.Present(slash.Facing, Vector2.zero, intensity);
        return true;
    }

    internal void Draw(float release, bool hasImpulse, float intensity) =>
        Present(timing.Frame(release), player.Facing, hasImpulse, intensity);

    private void Present(in SwordGearChargePose pose, int facing, bool hasImpulse, float intensity)
    {
        effects.Draw(pose, player.IsGrounded);
        // 시안은 배경을 30%, 캐릭터를 100% 흔든다. 카메라가 맡은 만큼 캐릭터에서 뺀다.
        shake = pose.shake;
        canvas.Present(facing, shake * (hasImpulse ? .7f : 1f), intensity);
        if (output == null || !output.orthographic) return;
        dim.enabled = true;
        dim.color = new Color(7f / 255f, 7f / 255f, 23f / 255f, .16f * pose.settle + .22f * pose.power);
        var origin = output.transform.position;
        dim.transform.position = new Vector3(origin.x, origin.y, 0f);
        dim.transform.localScale = new Vector3(output.aspect, 1f, 1f) * (output.orthographicSize * 2.5f);
    }

    float ISignalSource6D.SignalDuration => 0f;

    void ISignalSource6D.GetSignal(float time, out Vector3 offset, out Quaternion rotation)
    {
        offset = -.3f * shake;
        rotation = Quaternion.identity;
    }

    internal void Hide()
    {
        if (!Active) return;
        Active = false;
        shake = Vector2.zero;
        rig.Restore();
        rig = null;
        skill = null;
        if (dim != null) dim.enabled = false;
        canvas.Hide();
    }

    internal void Dispose()
    {
        Hide();
        canvas.Dispose();
    }
}
