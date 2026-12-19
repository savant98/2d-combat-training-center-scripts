using System.Collections.Generic;
using UnityEngine;

// Animator의 반동 뒤 총신을 조준하고 같은 총구에서 탄과 섬광을 함께 내보낸다.
// 머신건(MachineGunWeaponSO, 2026-11-18 2차): 총신은 조준 방향에 둔 채 탄 방향만 흩뜨리고(탄착군), 섬광은 무기의 청록 섬광(muzzleFlash)을 쓴다.
// 작열탄(IncendiaryRifleWeaponSO, 2026-11-21): 레일건과 같은 총구 들림 반동이 보이도록 총신 기준을 조부모(Model)로 둔다(raisedFrame).
[DefaultExecutionOrder(120)]
public sealed class PlayerStarShotAim : MonoBehaviour
{
    private struct Request
    {
        public RangedWeaponSO weapon;
        public WeaponBaseSO.DamageInfo damage;
        public Vector2 direction;
    }
    private readonly List<Request> pending = new();
    private PlayerController owner;
    private PlayerWeaponAbility ability;
    private Transform gun, muzzle;
    private AnimationFeedbackReceiver receiver;
    private RifleSight sight;
    private Vector3 tip, muzzleRestPosition;
    private Quaternion gunRestRotation, muzzleRestRotation;
    private float gunScaleSign;
    private Vector2 displayedDirection;
    private const float AutoAimReturnDuration = .22f;
    private const float RifleAcquireDuration = .05f;
    private float rifleElevation, rifleCorrection;
    private bool rifleLocked, incendiaryFiring;
    private float recoilTail, recoilAge;
    private int recoilFacing;
    private int blockedRifleDirection;
    private bool aimed, autoAimApplied;
    private float autoAimReturnTime;
    private Vector2 lastAutoAim;
    private Vector3 lastAutoMuzzlePosition;
    private Quaternion lastAutoMuzzleRotation;
    private int nextMachineGunSound;
    private Vector3 gunPositionBeforeKick;
    private bool gunKicked;
    private float scatterStreakStart, lastScatterShot = float.NegativeInfinity;   // 머신건 연사를 이어 온 시간(흩어짐이 커지는 정도)
    // 핸드캐논 자동 조준(2026-11-26, 사용자 요청 "자동조준 시 핸드캐논도 자동조준"): 자동 조준으로 쏜 방향을 실행·회수 동안 유지한다.
    // 키보드 조작에서는 마우스 분기가 없어 저장하지 않으면 같은 프레임에 Restore가 총신을 되돌린다. 핸드캐논이 끝나면(또는 다음 준비가 시작되면) 지운다.
    private Vector2 cannonAim;
    private bool hasCannonAim;
    public Transform Muzzle => muzzle;
    public bool IsModelVisible => gun != null && gun.gameObject.activeInHierarchy;
    public Vector3 BarrelTip => gun != null ? gun.TransformPoint(tip) : transform.position;
    public Vector2 BarrelDirection => gun != null ? ((Vector2)gun.TransformVector(Vector3.right)).normalized : Vector2.right;

    public void Initialize(PlayerController player, PlayerWeaponAbility source)
    {
        owner = player; ability = source;
        gun = owner.model.transform.Find("WeaponModel/StarModel");
        muzzle = owner.model.transform.parent.Find("StarMuzzlePoint");
        receiver = owner.model.GetComponent<AnimationFeedbackReceiver>();
        if (gun == null || muzzle == null) return;
        gunRestRotation = gun.localRotation;
        gunScaleSign = Mathf.Sign(gun.localScale.x);
        muzzleRestPosition = muzzle.localPosition; muzzleRestRotation = muzzle.localRotation;
        tip = gun.InverseTransformPoint(muzzle.position);
    }
    public bool Queue(RangedWeaponSO weapon, WeaponBaseSO.DamageInfo damage, Vector2 direction)
    {
        if (gun == null || muzzle == null) return false;
        pending.Add(new Request { weapon = weapon, damage = damage, direction = direction });
        return true;
    }
    private void Apply(Vector2 direction, bool precise = false)
    {
        // 부모의 좌우 반전과 2.5도 반동까지 포함해 실제 총신 축을 맞춘다.
        // 작열탄은 발사 순간에 조준축과 총신을 맞추고, 다음 프레임부터 회수까지 총구 들림을 더한다.
        bool recoil = pending.Count == 0 && InIncendiaryRecoil;
        Transform reference = recoil && gun.parent.parent != null ? gun.parent.parent : gun.parent;
        int flip = precise && direction.x * owner.Facing < 0f ? -1 : 1;
        var scale = gun.localScale;
        scale.x = Mathf.Abs(scale.x) * gunScaleSign * flip;
        gun.localScale = scale;
        Vector3 local = reference.InverseTransformVector(direction * flip);
        gun.localRotation = Quaternion.Euler(0f, 0f, PlayerController.AimAngle(local));
        muzzle.SetPositionAndRotation(gun.TransformPoint(tip), Quaternion.Euler(0f, 0f, PlayerController.AimAngle(direction)));
        displayedDirection = direction;
        aimed = true;
    }
    public void AlignHandCannon(Vector2 direction)
    {
        if (IsModelVisible && muzzle != null) Apply(direction, true);
    }
    // hold = 자동 조준으로 정한 방향: 핸드캐논이 끝날 때까지 총신을 이 방향에 둔다. 마우스 조준(hold false)은 예전처럼 LateUpdate가 마우스를 따라간다.
    public void AlignHandCannon(Vector2 direction, bool hold)
    {
        if (hold)
        {
            cannonAim = direction;
            hasCannonAim = true;
        }
        AlignHandCannon(direction);
    }

    private bool ResolveFireAim(RangedWeaponSO weapon, RifleBullet bullet, Vector3 origin, bool firing,
        out Vector2 direction, out Collider2D target)
    {
        direction = default;
        target = null;
        int enemies = 1 << LayerMask.NameToLayer("Enemy");
        if (bullet == null || (!firing && ability.IsActive))
        {
            ResetRifleAim();
            HideSight();
            return firing && owner.TryGetRangedAim(origin,
                weapon.projectileSpeed * ((StarShot)weapon.projectilePrefab).LifeTime,
                enemies, weapon.platformLayer, PlayerAutoAim.ProbeRadius(weapon.projectilePrefab), out direction, out target);
        }

        bool mouse = owner.TryGetMouseAim(origin, out var axis);
        bool omni = weapon is MachineGunWeaponSO;
        // 기어 3의 전방위 보정은 기관총에만 적용한다. 저장된 옵션은 건드리지 않는다.
        bool assist = omni || OptionSettingsService.Instance?.Current?.rangedAutoAim == true;
        if (mouse) ResetRifleAim();

        // 보정 전 각도로만 부채꼴을 돌린다. 연사 중에는 표적이 사라진 프레임에 멈췄던 각도부터 이어 간다.
        float limit = bullet.KeyboardAimLimit;
        float speed = bullet.KeyboardAimSpeed;
        rifleElevation = Mathf.Clamp(rifleElevation, -limit, limit);
        int vertical = AimInput(owner.MoveInput.y);
        if (vertical != blockedRifleDirection) blockedRifleDirection = 0;
        float goal = blockedRifleDirection == 0 && (!omni || firing) ? vertical * limit : 0f;
        float next = Mathf.MoveTowards(rifleElevation, goal, speed * Time.deltaTime);
        // 전방위는 현재 각도와 무관하게 먼저 탐색한다. 표적을 처음 포착한 프레임에도 수동 각도를 밀지 않는다.
        bool hold = (omni || rifleLocked) && firing && assist;
        if (!mouse && !hold) rifleElevation = next;
        if (!mouse) axis = RifleAxis(rifleElevation);

        // 한 발의 생성 프레임이 아니라 준비·실행·회수 전체를 사격으로 본다.
        if (assist && firing)
        {
            bool Acquire(Vector2 forward, out Vector2 aim, out Collider2D enemy, out Vector2 hit)
                => PlayerAutoAim.TryFind(owner, origin,
                    new PlayerAutoAim.Sector(forward, omni ? 180f : RifleBullet.HalfAngle, bullet.AutoAimRange),
                    enemies, weapon.platformLayer, PlayerAutoAim.ProbeRadius(weapon.projectilePrefab), out aim, out enemy, out hit);

            bool locked = Acquire(axis, out direction, out target, out var point);
            if (hold && !locked && next != rifleElevation)
            {
                rifleElevation = next;
                axis = RifleAxis(rifleElevation);
                if (!omni) locked = Acquire(axis, out direction, out target, out point);
            }
            if (sight == null && bullet.SightPrefab != null) sight = Instantiate(bullet.SightPrefab, transform);
            if (sight != null) sight.Show(origin, axis, bullet.AutoAimRange, locked ? point : null, omni, target);
        }
        else if (!assist) HideSight();
        else if (sight != null && sight.gameObject.activeSelf)
            sight.FadeOut(origin, axis, bullet.AutoAimRange);

        rifleLocked = !mouse && target != null;
        // 뒤의 표적도 조준하므로 부채꼴에만 쓰는 보정각을 남기지 않는다.
        // 표적이 없을 때는 기본 라이플과 같은 수동 조준축으로 발사한다.
        if (omni)
        {
            rifleCorrection = 0f;
            if (target == null) direction = axis;
            return firing || (!mouse && rifleElevation != 0f);
        }
        if (rifleLocked)
        {
            // 스치며 잡은 표적 쪽으로 총신을 당긴다. 탄을 내보내는 프레임에는 반드시 조준점과 일치시킨다.
            float correction = Vector2.SignedAngle(axis, direction) * owner.Facing;
            rifleCorrection = rifleElevation != 0f && pending.Count == 0
                ? Mathf.MoveTowards(rifleCorrection, correction, RifleBullet.HalfAngle / RifleAcquireDuration * Time.deltaTime)
                : correction;
            if (rifleCorrection != correction) direction = RifleAxis(rifleElevation + rifleCorrection);
        }
        else if (target == null)
        {
            // 저속에서도 조준선이 움직이는 쪽으로 붙은 보정을 더 빨리 지우면 총신이 거꾸로 튄다.
            float returnSpeed = RifleBullet.HalfAngle / AutoAimReturnDuration;
            if ((goal - rifleElevation) * rifleCorrection > 0f) returnSpeed = Mathf.Min(returnSpeed, speed);
            rifleCorrection = assist ? Mathf.MoveTowards(rifleCorrection, 0f, returnSpeed * Time.deltaTime) : 0f;
            // 수직에 닿은 뒤 남은 보정으로 표적 없는 총신이 반대편으로 넘어가지 않게 한다.
            rifleCorrection = Mathf.Clamp(rifleCorrection, -90f - rifleElevation, 90f - rifleElevation);
            direction = rifleCorrection == 0f ? axis : RifleAxis(rifleElevation + rifleCorrection);
        }
        return firing || (!mouse && (rifleElevation != 0f || rifleCorrection != 0f));
    }

    private static int AimInput(float y) => y > .5f ? 1 : y < -.5f ? -1 : 0;

    private Vector2 RifleAxis(float angle)
    {
        if (angle == 90f) return Vector2.up;
        if (angle == -90f) return Vector2.down;
        float radians = angle * Mathf.Deg2Rad;
        return new Vector2(owner.Facing * Mathf.Cos(radians), Mathf.Sin(radians));
    }

    private void ResetRifleAim()
    {
        rifleElevation = rifleCorrection = 0f;
        rifleLocked = incendiaryFiring = false;
    }

    // 총열만 조준축을 따라 왕복한다. 총구를 같이 옮기고 다음 발의 원점과 조준각에는 변위를 남기지 않는다.
    private void ReleaseGunKick()
    {
        if (gunKicked && gun != null) gun.localPosition = gunPositionBeforeKick;
        gunKicked = false;
    }

    private void ApplyMachineGunKick()
    {
        if (!ability.IsMachineGunAttacking) return;
        float age = Time.time - lastScatterShot;
        // 기본 라이플처럼 발사 직후에는 수평 이동을 멈춘다. 대시·점프·중력·외력은 그대로 둔다.
        if (age < MachineGunWeaponSO.BraceTime && !owner.AbilityManager.DashAbility.IsActive)
            owner.Velocity.x = 0f;
        float back = MachineGunWeaponSO.KickBack(age);
        if (back <= 0f) return;
        gunPositionBeforeKick = gun.localPosition;
        gunKicked = true;
        gun.localPosition -= gun.parent.InverseTransformVector(displayedDirection * back);
        muzzle.position = gun.TransformPoint(tip);
    }

    private void LateUpdate()
    {
        ReleaseGunKick();
        var equipped = ability != null ? ability.EquippedStarShot : null;
        // 작열탄과 기관총은 같은 슬롯의 기본 라이플에 설정한 조준경·사거리·키보드 각도와 속도를 사용한다.
        // 탄도와 가림 검사는 현재 발사하는 탄의 실제 크기로 계산한다.
        var aimWeapon = equipped is IncendiaryRifleWeaponSO or MachineGunWeaponSO
            ? ability.GetWeaponSet(ability.CurrentSetIndex)?.normal as RangedWeaponSO : equipped;
        var bullet = aimWeapon != null ? aimWeapon.projectilePrefab as RifleBullet : null;
        bool blocked = bullet != null && (!owner.isActiveAndEnabled || !owner.CanReceiveInput);
        if (blocked || ability == null || !IsModelVisible || muzzle == null)
        {
            // 컷씬 중 MoveInput에는 마지막 값이 남는다. 잠금이 풀릴 때 누르고 있던 방향은 놓은 뒤부터 다시 받는다.
            if (blocked) blockedRifleDirection = AimInput(InputManager.Instance != null ? InputManager.Instance.Move.y : 0f);
            ResetRifleAim();
            HideSight();
            Restore();
            return;
        }
        var activeWeapon = ability.IsStarShotActive ? equipped : null;
        // 라이플은 반동으로 총신이 뒤로 밀려도 조준경과 표적 판정의 중심을 같은 자리에 둔다.
        Vector3 origin = bullet != null ? owner.transform.position : gun.position;
        // 작열탄은 매 발 준비를 다시 시작해 회수 후 한 프레임 쉰다. 누르고 있을 때만 그 사이의 표적 고정을 잇는다.
        bool betweenShots = incendiaryFiring && !ability.IsActive && equipped is IncendiaryRifleWeaponSO
            && ability.Traits.IncendiaryAmmo > 0 && InputManager.Held(Button.Attack);
        bool hasFireAim = ResolveFireAim(equipped, bullet, origin, activeWeapon != null || betweenShots,
            out var fireAim, out var target);
        incendiaryFiring = activeWeapon is IncendiaryRifleWeaponSO;

        var cannon = ability.ActiveHandCannon;
        if (cannon == null) hasCannonAim = false;   // 핸드캐논이 끝나면 저장한 방향을 지운다
        Vector2 aimOrigin = cannon != null ? cannon.AimOrigin(owner) : origin;
        bool tracksMouse = cannon != null || ((!ability.IsActive || activeWeapon != null) && equipped != null);
        Vector2 cannonDirection = default;
        bool cannonAssisted = cannon != null && TryGetCannonAim(cannon, aimOrigin, out cannonDirection);
        if (target != null)
        {
            Apply(fireAim, true);
            autoAimApplied = true;
            autoAimReturnTime = 0f;
            lastAutoAim = fireAim;
            lastAutoMuzzlePosition = muzzle.localPosition;
            lastAutoMuzzleRotation = muzzle.localRotation;
        }
        else if (cannonAssisted)
        {
            // 핸드캐논 자동 조준: 라이플 자동 조준과 같은 상태를 남겨, 핸드캐논이 끝나면 아래 ReturnFromAutoAim이 기본 자세로 보간한다.
            Apply(cannonDirection, true);
            autoAimApplied = true;
            autoAimReturnTime = 0f;
            lastAutoAim = cannonDirection;
            lastAutoMuzzlePosition = muzzle.localPosition;
            lastAutoMuzzleRotation = muzzle.localRotation;
        }
        else if (tracksMouse && owner.TryGetMouseAim(aimOrigin, out var mouseDirection))
        {
            autoAimApplied = false;
            Apply(PlayerController.SmoothAim(aimed ? displayedDirection : BarrelDirection, mouseDirection), true);
        }
        else if (bullet != null && hasFireAim)
        {
            autoAimApplied = false;
            Apply(fireAim, true);
        }
        else if (autoAimApplied && (activeWeapon != null || !ability.IsActive))
            ReturnFromAutoAim(activeWeapon != null);
        else if (activeWeapon != null)
            Apply(ability.PrimaryFireDirection);
        else
        {
            Restore();
            return;
        }
        if (!ability.IsStarShotActive || ability.AttackPhase != AbilityState.Execute)
        {
            pending.Clear();
            ApplyMachineGunKick();
            return;
        }
        foreach (var shot in pending)
        {
            Vector2 shotDirection = hasFireAim ? fireAim : shot.direction;
            if (!ability.UsePrimaryRound(shot.weapon)) continue;
            autoAimApplied = target != null;
            Apply(shotDirection, hasFireAim);
            var machineGun = shot.weapon as MachineGunWeaponSO;
            Vector2 fire = shotDirection;
            Quaternion rotation = muzzle.rotation;
            float power = hasFireAim ? shot.weapon.recoilPower * Mathf.Abs(shotDirection.x) : shot.weapon.recoilPower;
            if (machineGun != null)
            {
                // 총신(위에서 Apply)은 조준 방향 그대로, 탄만 흩뜨린다. 탄은 날아가는 방향으로 눕혀 길쭉한 탄두가 진행 방향을 향하게 한다.
                bool opening = Time.time - lastScatterShot > machineGun.spreadResetGap;
                if (opening) scatterStreakStart = Time.time;
                power = owner.IgnoreExternalForces ? 0f : machineGun.ShotRecoil(shotDirection.x, opening, owner.externalForce.x);
                lastScatterShot = Time.time;
                fire = machineGun.Scatter(shotDirection, Time.time - scatterStreakStart);
                rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(fire.y, fire.x) * Mathf.Rad2Deg);
            }
            int facing = hasFireAim && shotDirection.x != 0f ? (shotDirection.x > 0f ? 1 : -1) : owner.Facing;
            if (shot.weapon is IncendiaryRifleWeaponSO)
            {
                // 격발과 동시에 일부를 전달하고, 나머지는 총구가 들리는 동안 발사 당시의 방향으로 나눠 준다.
                recoilFacing = facing;
                recoilAge = 0f;
                recoilTail = power * .7f;
                power -= recoilTail;
            }
            owner.AddRecoil(power, facing);
            Vector3 spawn = muzzle.position;
            // 표적이 총구보다 가까우면 날아가는 판정은 총신 안쪽에서 시작하고 섬광은 총구에 둔다.
            if (target != null && Vector2.Dot((Vector2)(target.bounds.center - spawn), shotDirection) < 0f)
                spawn = new Vector3(gun.position.x, gun.position.y, spawn.z);
            var projectile = WorldEntityPool.Instance.Spawn(shot.weapon.projectilePrefab, spawn, rotation);
            if (projectile is not StarShot star) continue;
            star.SetFireDirection(fire);
            star.SetMuzzlePosition(muzzle.position, spawn);
            star.Initialize(owner, shot.damage, shot.weapon.projectileSpeed, shot.weapon.count, shot.weapon.platformLayer);
            var weapon = shot.weapon;
            star.OnHitEnemy += (player, point) => weapon.OnHitEnemy?.Invoke(player, point);
            if (machineGun != null && machineGun.muzzleFlash != null && FeedbackPlayer.Instance != null)
                FeedbackPlayer.Instance.Play(machineGun.muzzleFlash, muzzle);   // StarGunMuzzle 키와 같은 재생(총구 자리·회전 + 보정)
            else if (weapon is IncendiaryRifleWeaponSO)
                WeaponTraitFeedbackSO.Play(WeaponTraitCue.IncendiaryFire, muzzle.position, fire);
            else if (star is not RifleBullet && receiver != null)
                receiver.PlayAnimationFeedback("StarGunMuzzle");

            var shotSounds = machineGun?.shotSounds;
            if (shotSounds != null && shotSounds.Length > 0)
            {
                int index = nextMachineGunSound % shotSounds.Length;
                SoundManager.Instance?.PlaySound(shotSounds[index], muzzle.position);
                nextMachineGunSound = (index + 1) % shotSounds.Length;
            }
        }
        pending.Clear();
        ApplyMachineGunKick();
    }
    // 핸드캐논 자동 조준 방향. 쏘기 전 준비 단계에는 자동 조준 표적(시야 검사 없음 — 부채꼴 피해가 지형을 무시한다) 쪽,
    // 쏜 뒤(실행·회수)에는 자동 조준으로 쏜 방향(AlignHandCannon hold). 자동 조준이 꺼져 있거나 표적이 없거나 마우스로 쏜 경우는 false(아래 분기가 예전처럼 맡는다).
    private bool TryGetCannonAim(HandCannonWeaponSO cannon, Vector2 origin, out Vector2 direction)
    {
        direction = default;
        if (ability.AttackPhase == AbilityState.Windup)
        {
            hasCannonAim = false;   // 준비 중이면 남은 값은 앞선 핸드캐논의 방향이다
            return owner.TryGetRangedAim(origin, cannon.AutoAimRange, cannon.damageMask, 0, 0f, out direction, out var aimTarget)
                && aimTarget != null;
        }
        if (!hasCannonAim) return false;
        direction = cannonAim;
        return true;
    }
    private void ReturnFromAutoAim(bool attacking)
    {
        autoAimReturnTime += Time.deltaTime;
        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(autoAimReturnTime / AutoAimReturnDuration));
        if (t >= 1f)
        {
            autoAimApplied = false;
            if (attacking) Apply(ability.PrimaryFireDirection);
            else Restore();
            return;
        }

        Vector2 restDirection = attacking ? ability.PrimaryFireDirection
            : gun.parent.TransformVector(gunRestRotation * (Vector3.right * gunScaleSign));
        float angle = Mathf.LerpAngle(PlayerController.AimAngle(lastAutoAim), PlayerController.AimAngle(restDirection), t);
        Apply(Quaternion.Euler(0f, 0f, angle) * Vector3.right, true);
        if (!attacking)
        {
            muzzle.localPosition = Vector3.Lerp(lastAutoMuzzlePosition, muzzleRestPosition, t);
            muzzle.localRotation = Quaternion.Slerp(lastAutoMuzzleRotation, muzzleRestRotation, t);
        }
    }

    // 짧은 실행 단계가 끝나도 회수 초반까지 총구와 동일한 0.05초 동안 밀림을 전달한다.
    private bool InIncendiaryRecoil => ability.IsStarShotActive && ability.EquippedStarShot is IncendiaryRifleWeaponSO
        && ability.AttackPhase is AbilityState.Execute or AbilityState.Recover;

    private void FixedUpdate()
    {
        if (recoilTail == 0f) return;
        if (owner == null || !owner.CanReceiveInput || !InIncendiaryRecoil)
        {
            recoilTail = 0f;
            return;
        }

        const float rise = IncendiaryRifleWeaponSO.RecoilRiseTime;
        float before = Mathf.SmoothStep(0f, 1f, recoilAge / rise);
        recoilAge += Time.fixedDeltaTime;
        float after = Mathf.SmoothStep(0f, 1f, recoilAge / rise);
        owner.AddRecoil(recoilTail * (after - before), recoilFacing);
        if (recoilAge >= rise) recoilTail = 0f;
    }

    public void EndBurst()
    {
        recoilTail = 0f;
        pending.Clear();
        if (!autoAimApplied) Restore();
    }

    public void Restore()
    {
        ReleaseGunKick();
        recoilTail = 0f;
        pending.Clear();
        autoAimApplied = false;
        hasCannonAim = false;
        if (!aimed) return;
        if (gun != null)
        {
            gun.localRotation = gunRestRotation;
            var scale = gun.localScale;
            scale.x = Mathf.Abs(scale.x) * gunScaleSign;
            gun.localScale = scale;
        }
        if (muzzle != null) { muzzle.localPosition = muzzleRestPosition; muzzle.localRotation = muzzleRestRotation; }
        aimed = false;
    }
    private void HideSight()
    {
        if (sight != null && sight.gameObject.activeSelf) sight.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        ResetRifleAim();
        HideSight();
        Restore();
    }
}
