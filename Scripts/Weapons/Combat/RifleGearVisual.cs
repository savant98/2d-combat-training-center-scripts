using UnityEngine;
using static UnityEngine.Mathf;
using static RifleGearArt;

// 조준이 끝난 뒤, 장착한 총열과 가열 표시보다 먼저 그린다. 판정과 탄창 수는 무기 쪽에서만 바꾼다.
[DefaultExecutionOrder(125)]
public sealed class RifleGearVisual : MonoBehaviour
{
    private const float Seat = .27f, Ready = .62f;
    private static readonly float[] Locks = { .10f, .60f, 1.60f };
    private static readonly int[] Colors = { 0xffad36, 0xff7024, 0xff4821 };
    private static readonly float[] Bits = BuildBits();
    private PlayerController player;
    private PlayerWeaponAbility attack;
    private RifleGearArt art;
    private SoundHandle air;
    private float airGain, since, released, chargeEnd;
    private int stage, slot;
    private bool cap, linked, reloading, seated, drawing, joining;
    private Vector2 joinOffset, joinAxis;
    private WeaponBaseSO skill;
    private Pose entry;
    private struct Pose { public float x, y, a, turn, power, steam, press; }

    internal bool Charging => stage > 0 && !linked;
    public bool Posing { get; private set; }
    public bool Reloading => reloading && Posing;
    public int Stage => stage;
    public int ShownRounds { get; private set; }
    public float Angle { get; private set; }

    internal void Bind(PlayerController owner, PlayerWeaponAbility source, Shader shader, Texture2D parts)
    {
        player = owner; attack = source;
        art = new RifleGearArt(transform, owner.model.transform, parts, shader);
    }

    internal void Charge(int level, bool atCap)
    {
        if (level > 3) { Cancel(); return; }
        if (!Charging)
        {
            Cancel();
            slot = attack.CurrentSetIndex;
        }
        if (stage != level) since = Time.time - Locks[level - 1];
        stage = level;
        cap = atCap;
    }

    internal void Release(WeaponBaseSO weapon)
    {
        if (!Charging) return;
        chargeEnd = Max(Locks[stage - 1], Time.time - since);
        entry = Winding(chargeEnd, stage);
        linked = true;
        skill = weapon;
        released = Time.time;
    }

    internal void Reload(IncendiaryMountWeaponSO mount)
    {
        if (!linked || skill != mount)
        {
            Cancel();
            skill = mount;
            linked = true;
            slot = attack.CurrentSetIndex;
        }
        reloading = true;
        released = Time.time - .01f;
        air = SoundManager.Instance?.PlayLoop(mount.magazineAir, player.transform.position, player.transform);
        if (air?.IsValid == true) airGain = air.GetSource().volume;
    }

    internal void SeatMagazine(IncendiaryMountWeaponSO mount)
    {
        if (reloading && skill == mount)
        {
            seated = true;
            StopAir();
        }
    }

    // 장착 초반에만 총열 조립부가 차징을 마친 라이플 자세를 이어받는다.
    internal bool GetMountPose(out Vector2 position, out Vector2 axis)
    {
        position = joinOffset;
        axis = joinAxis;
        return joining && skill is MachineGunMountWeaponSO;
    }

    private void StopAir()
    {
        air?.Stop();
        air = null;
    }

    internal void Cancel()
    {
        StopAir();
        if (drawing) art.Hide();
        drawing = Posing = linked = reloading = seated = joining = false;
        ShownRounds = stage = 0;
        Angle = chargeEnd = 0;
        entry = default;
        skill = null;
    }

    private void OnDisable() => Cancel();
    private void OnDestroy() => art?.Dispose();

    private void LateUpdate()
    {
        if (art == null) return;
        bool loaded = attack.PrimaryOverrideWeapon is IncendiaryRifleWeaponSO
            && attack.PrimaryOverrideSetIndex == attack.CurrentSetIndex;
        if (player.Health != null && player.Health.IsDead || !art.Visible || attack.ActiveArmamentId != "Rifle"
            || (stage != 0 || linked) && attack.CurrentSetIndex != slot)
        {
            Cancel();
            return;
        }
        float after = Time.time - released;
        if (linked)
        {
            if (reloading && (seated ? !loaded : attack.SelectedWeaponView != skill || attack.AttackPhase == AbilityState.None))
            {
                Cancel();
                return;
            }
            if (air?.IsValid == true)
            {
                float age = air.GetSource().time;
                if (age >= .255f || after >= Seat) StopAir();
                else air.GetSource().volume = airGain * Clamp01((.255f - age) / .035f);
            }
            if (after >= (reloading ? 1.23f : .69f) || (reloading && after >= Ready && attack.IsStarShotActive)) Cancel();
        }
        if (!linked && !Charging && !loaded) { if (drawing) Cancel(); return; }

        joining = linked && !reloading && after < .13f && attack.SelectedWeaponView == skill && attack.IsActive;
        Posing = Charging || reloading && after < Ready || joining;
        int facing = (loaded && !Posing ? art.Gun.TransformVector(Vector3.right).x : player.Facing) < 0 ? -1 : 1;
        drawing = true;
        art.Begin(Posing, facing);
        ShownRounds = 0;
        if (stage > 0)
        {
            float t = linked ? chargeEnd : Time.time - since;
            Pose k = linked ? entry : Winding(t, cap ? stage : Min(3, stage + 1));
            float fade = linked ? S(.173f, 0, after) : 1;
            if (fade > 0) Background(t, k, fade);
            if (!linked) Wind(t, k);
            art.Space(0, 0, 0);
            Afterglow(t + (linked ? after : 0));
        }
        if (joining) Join(after, facing);
        else if (reloading && Posing) Load(after);
        else if (loaded && !Posing)
        {
            // 사격 중에는 탄창이 실제 총신의 반동과 마우스 조준을 따른다.
            var gun = art.Gun;
            Vector3 v = gun.TransformVector(Vector3.right), p = gun.position - transform.position;
            art.Space(p.x * facing, -p.y, -Atan2(v.y, Abs(v.x)));
            ShownRounds = attack.Traits.IncendiaryAmmo;
            art.Magazine(ShownRounds, .56f, .104f, 0, .96f, .81f);
            if (reloading && !attack.IsStarShotActive) Exhaust(after);
        }
        art.End();
    }

    private static float S(float a, float b, float t) => SmoothStep(0, 1, InverseLerp(a, b, t));

    // 웹 시안의 148개 표본을 그대로 재현한다. 다른 무기와 게임플레이의 난수에는 관여하지 않는다.
    private static float[] BuildBits()
    {
        uint n = 87723;
        float[] bits = new float[148 * 6];
        for (int i = 0; i < bits.Length; i++)
        {
            n = unchecked(n * 1664525u + 1013904223u);
            bits[i] = n * (1f / 4294967296f);
        }
        return bits;
    }

    private static Pose Winding(float t, int steps)
    {
        float pull = 0, kick = 0, turn = 0, steam = 0, squash = 0;
        for (int i = 0; i < steps; i++)
        {
            float dt = t - Locks[i], lead = i == 0 ? 0 : .115f;
            if (dt < -lead) break;
            pull += S(-lead, .083f, dt);
            if (dt < 0) continue;
            float f = (1 + .23f * i) * Exp(-14 * dt);
            kick += f * Sin(dt * 36);
            steam += f;
            squash += f * Cos(32 * dt);
            turn -= S(0, .144f, dt) * .71f + dt * (1.6f + .65f * i);
        }
        float power = Clamp01(pull / 3), vibe = power * power * Sin(t * 74);
        return new Pose
        {
            x = -pull * .087f - kick * .194f + .014f * vibe,
            y = .085f * power - .116f * kick,
            a = -Deg2Rad * (pull * 7.6f + kick * 9.3f + vibe * .54f),
            turn = turn,
            steam = steam,
            press = power * .8f + .26f * squash,
            power = power
        };
    }

    private void Eject(float age, float x, float y, float force, int count, int seed, float? axis = null)
    {
        if (age < 0 || age > .66f) return;
        for (int i = 0; i < count; i++)
        {
            int j = 6 * (seed + i);
            float t = age - .038f * Bits[j] * Bits[j], u = t / (.18f + .34f * Bits[j + 1]);
            if (u <= 0 || u >= 1) continue;
            float a = axis.HasValue ? axis.Value + (Bits[j + 2] - .5f) * 1.54f : 2 * PI * Bits[j + 2];
            float speed = (.42f + 1.17f * Bits[j + 3]) * force, t0 = Max(0, t - .026f * (1 - u));
            float d = speed * (1 - Exp(-10 * t)), prev = speed * (1 - Exp(-10 * t0));
            float px = x + d * Cos(a), py = y + d * Sin(a) + 3.6f * t * t;
            float ox = x + prev * Cos(a), oy = y + prev * Sin(a) + 3.6f * t0 * t0;
            float f = S(1, .22f, u), w = (.009f + .026f * Bits[j + 5]) * (1 - u * .6f);
            if (Bits[j + 4] > .6f) art.Glow(px, py, .11f, .08f, 0xff6511, .82f * f);
            art.Line(ox, oy, px, py, w * 1.8f, 0xff4c12, f * .42f);
            art.Line(ox, oy, px, py, w, u < .18f ? Hot : u < .49f ? Brass : Copper, f);
        }
    }

    private void Vent(float t, float x, float y, float velocity, int count, float opacity)
    {
        for (int i = 0; i < count; i++)
        {
            float age = t - i * .026f;
            if (age <= 0 || age > .64f) continue;
            int j = (71 + i) * 6;
            float f = age / .64f, k = .08f + f * (.37f + .37f * Bits[j]);
            art.Smoke(i, x + velocity * age * (1.3f - Bits[j + 1]) + .08f * Sin(4 * f + Bits[j + 2] * 9),
                y - age * (.55f + .7f * Bits[j + 3]), -1.5f + f * 2 * (Bits[j + 1] - .5f), k, opacity * .86f * Sin(f * PI));
        }
    }

    private void Pulse(float t, float x, float y, float power)
    {
        if (t < 0 || t > .295f) return;
        float p = 1 - Exp(-14 * t), f = S(.295f, .025f, t), r = (.23f + 1.37f * p) * power;
        art.Arc(x, y, r, .01f + .074f * (1 - p), Brass, .85f * f);
        art.Arc(x, y, r * .88f, .009f, Copper, .7f * f);
        art.Glow(x, y, 1.85f * power, 1.41f * power, 0xff510a, .54f * f);
        float k = S(.128f, .009f, t);
        art.Glow(x, y, 2.14f * power, .072f, Hot, k);
        art.Glow(x, y, .04f, .74f * power, Brass, k);
        art.Glow(x, y, .52f * power, .45f * power, Hot, k);
    }

    private void Background(float t, Pose k, float fade)
    {
        int color = Colors[stage - 1];
        art.Space(0, 0, 0, true);
        art.Glow(k.x, k.y, 1.68f + 1.4f * k.power, 1.45f + 1.03f * k.power, color, fade * (.16f + k.power * .19f));
        for (int i = 0; i < stage * 23; i++)
        {
            int j = i * 6;
            float p = Repeat(Bits[j + 1] + t * (.88f + Bits[j + 2] + k.power * .47f), 1);
            float a = Bits[j] * 2 * PI - .18f + .47f * p, dist = .27f + (.84f + k.power * 2.06f) * (1 - p * p);
            float tail = dist + .09f + .32f * Bits[j + 3] * p, y = Sin(a) * dist * .81f;
            if (y > .765f) continue;
            art.Line(Cos(a) * dist, y, Cos(a - .056f) * tail, Sin(a - .056f) * tail * .81f, .008f + .018f * Bits[j + 3],
                i % 5 == 0 ? Hot : color, fade * k.power * Sin(p * PI) * .91f);
        }
        for (int i = 0; i <= stage; i++)
        {
            float r = .91f + .13f * i + (1 - k.power) * .18f, a = k.turn * .72f + 2 * PI * i / (stage + 1);
            art.Arc(0, 0, r, .019f + .01f * k.power, color, fade * .79f, a, .69f);
            art.Arc(0, 0, r + .046f, .008f, Hot, fade * .65f, a, .47f);
        }
        Belt(t - Locks[stage - 1], k.x * .71f, color, fade);
        for (int i = 0; i < stage * 7; i++)
        {
            int j = 6 * (95 + i);
            float p = Repeat(t * (.88f + .61f * Bits[j + 3]) + Bits[j], 1);
            float x = (Bits[j + 1] - .56f) * 2.37f + .34f * p, y = .42f - 2.18f * p, a = Sin(p * PI) * fade;
            art.Glow(x, y, .053f + .072f * Bits[j + 2], .066f + .043f * Bits[j + 2], Copper, a * .7f);
            art.Line(x, y, x + .042f * p, y - .04f - .113f * Bits[j + 2], .011f + .017f * Bits[j + 3], Brass, a);
        }
    }

    private void Belt(float age, float x, int color, float fade)
    {
        int count = stage == 3 ? 13 : stage == 2 ? 7 : 3;
        float trail = stage == 3 ? 3.32f : stage == 2 ? 2.57f : 1.32f;
        float z = S(0, .14f, age), radius = 1.04f + .18f * stage + .19f * (1 - z);
        float start = 2.975f - Min(.16f, age) * 1.2f, flow = Repeat(age * (.89f + stage * .28f), 1);
        float alpha = fade * S(0, .048f, age);
        for (int i = -1; i <= 1; i += 2)
        {
            float r = radius + i * .13f;
            art.Arc(x, -.1f, r, .024f, 0xb85224, .56f * alpha, start, trail * z, 1.13f, .97f);
            art.Arc(x, -.1f, r - .026f, .011f, Brass, .78f * alpha, start, trail * z, 1.13f, .97f);
        }
        for (int i = 0; i < count; i++)
        {
            float u = (i + flow) / count, a = start + trail * u, expand = 1 - S(u * .109f, .18f + u * .094f, age);
            float sweep = radius + expand * .74f, px = 1.13f * sweep * Cos(a), py = .97f * sweep * Sin(a);
            float opacity = alpha * Min(1, Min((1 - u) * count + .04f, u * count + .06f));
            float len = (stage == 1 ? .33f : stage == 2 ? .39f : .47f) * (1 - .36f * expand);
            art.Round(x + px, -.1f + py, a + PI, len, opacity, stage * .32f);
            if (stage >= 2) art.Glow(x + .83f * px, -.1f + .83f * py, .16f, .13f, color, .48f * opacity);
        }
    }

    private void Wind(float t, Pose k)
    {
        float power = k.power, age = t - Locks[stage - 1];
        art.Body(k.x * .72f, .055f * k.press, k.turn, k.press, k.steam * .32f + power * .35f);
        art.Space(k.x, k.y, k.a);
        Angle = -k.a * Rad2Deg;
        if (stage == 2)
            art.Magazine(0, .56f, .115f, 0, .84f, .82f, S(0, .08f, age) * (cap ? 1 : S(1.6f, 1.51f, t)));
        art.Weapon(power, .4f + k.steam * .6f, k.turn * .73f, 1 + .16f * k.steam);
        if (age < .245f)
        {
            float feed = S(0, .16f, age);
            art.Round(-1.55f + 2.06f * feed, -.064f - .24f * (1 - feed), 0, .52f, Sin(feed * PI), 1);
            Pulse(age - .063f, 1.33f, -.018f, power * .48f + .19f);
        }
        if (stage > 1)
        {
            for (int i = 0; i < stage; i++)
            {
                float x = .7f + i * .21f, jet = power * (.5f + .19f * Sin(45 * t + i) + .22f * Sin(22 * t - i));
                art.Glow(x, -.154f, .085f, .47f * jet, 0xff671a, .66f);
                art.Line(x - .064f, -.096f, x - .033f, -.179f, .029f, Hot, .55f + .44f * jet);
            }
            Vent(.24f + Repeat(t * .72f, .4f), .81f, -.16f, -.31f, 8, .44f * power);
        }
        float intensity = .71f + .19f * Sin(38 * t) + .1f * Cos(25 * t);
        art.Glow(1.34f, -.007f, .25f + .38f * power, .18f + .24f * power, 0xff8524, power * intensity);
        art.Glow(1.34f, 0, .138f, .117f, Hot, .92f * power);
        if (stage == 3)
        {
            art.Glow(1.36f, 0, .86f, .036f, 0xfff0b5, intensity * .85f);
            Eject(Repeat(age, .356f), 1.29f, -.04f, .57f, 9, 79, -.84f);
        }
    }

    private void Afterglow(float t)
    {
        for (int i = 0; i < stage; i++)
        {
            float dt = t - Locks[i];
            if (dt < 0 || dt > .69f) continue;
            float scale = .67f + i * .267f;
            Pose k = Winding(Locks[i] + .038f, i + 1);
            float x = k.x + .49f * Cos(k.a), y = k.y + .49f * Sin(k.a);
            Pulse(dt, x, y, scale);
            Eject(dt, x, y, scale * 1.43f, 18 + i * 16, 17 * i);
            if (i == 0) continue;
            float f = S(.27f, .047f, dt), w = 1.6f + 4.1f * dt;
            art.Glow(-.1f, .73f, w, .135f, 0xff7828, f * .7f);
            for (int dir = -1; dir <= 1; dir += 2)
            {
                art.Glow(dir * w * .57f, .715f, .62f, .038f, Brass, f);
                Eject(dt, dir * .46f, .7f, .74f + i * .31f, 9, i * 23, dir < 0 ? -2.73f : -.41f);
            }
        }
    }

    private void Join(float t, int facing)
    {
        // 시안과 같이 최초 0.13초 동안만 직전 자세를 현재 Animator의 자세에 더한다.
        float blend = S(.13f, 0, t);
        Vector3 v = art.Gun.TransformVector(Vector3.right), p = art.Gun.position - transform.position;
        float a = entry.a * blend, x = p.x * facing, y = -p.y;
        float gx = entry.x * blend + x * Cos(a) - y * Sin(a), gy = entry.y * blend + x * Sin(a) + y * Cos(a);
        float angle = a - Atan2(v.y, v.x * facing);
        joinOffset = new Vector2(gx * facing, -gy);
        joinAxis = new Vector2(Cos(angle) * facing, -Sin(angle));
        Angle = -angle * Rad2Deg;
        art.Body(entry.x * blend, entry.y * blend, a - 1.1f * t - .55f * S(0, .34f, t), 0, 0);
        art.Space(gx, gy, angle);
        art.Weapon(0, 0, 0, 1 - .2f * S(.01f, .30f, t));
    }

    private void Load(float t)
    {
        float up = S(0, .175f, t) - S(.34f, Ready, t), push = S(.178f, .268f, t) - S(.268f, .36f, t);
        float slide = S(.272f, .344f, t) - S(.344f, .422f, t), settle = S(.377f, .448f, t) - S(.448f, .556f, t);
        float blend = stage == 0 ? 0 : S(.145f, 0, t);
        float gx = -.155f * up - .059f * push + .063f * settle + entry.x * blend;
        float gy = -.09f * up - .076f * push + .042f * settle + entry.y * blend;
        float press = .58f * up + .26f * push, turn = entry.turn - S(0, .54f, t) * PI * .5f;
        float age = t - Seat, shock = age < 0 ? 0 : S(.125f, .005f, age);
        Angle = 34 * up + 6 * push - 7 * settle - entry.a * Rad2Deg * blend;
        art.Body(gx * .73f, Max(-.03f, gy * .28f) + press * .045f, turn, press, shock);

        float dt = t - .092f;
        if (dt > 0)
        {
            float fall = Min(.183f, dt), bounce = Max(0, dt - .183f);
            float y = -.18f - .78f * fall + 25 * fall * fall + Min(0, -2.64f * bounce + 17 * bounce * bounce);
            art.Magazine(0, .42f - fall * 7.54f - .28f * (1 - Exp(-9 * bounce)), y,
                -.22f + fall * 10.27f + .29f * Sin(bounce * 20) * Exp(-11 * bounce), 1, 1, S(.52f, .31f, dt));
        }
        art.Space(gx, gy, -Angle * Deg2Rad);
        if (dt <= 0) art.Magazine(0, .56f, .115f, 0, .84f, .82f);
        float engage = S(.083f, .149f, t);
        if (engage > 0)
        {
            float gap = 1 - S(.18f, Seat, t), move = 1 - S(.083f, .215f, t);
            float x = .56f + 1.15f * move + .079f * gap, y = .104f + .552f * gap + .535f * move - .024f * (1 - S(Seat, .316f, t));
            art.Glow(x - .02f, y + .28f, .54f, .73f, Copper, engage * (.24f + .44f * gap));
            for (int i = -1; i <= 1; i++)
                art.Line(x + i * .11f, y + .36f, x + i * .11f + move * .92f, y + .36f + .74f * gap, .019f, i == 0 ? Hot : Brass, move * engage * .81f);
            art.Magazine(7, x, y, -.57f * move + .09f * gap, .96f + .23f * gap, .81f + .2f * gap, engage);
        }
        ShownRounds = seated ? attack.Traits.IncendiaryAmmo : 0;
        art.Weapon(Max(Clamp01(age / .35f), blend * .68f), shock, -S(0, Ready, t) * PI * .5f - 1.2f * push, 1 - .21f * up + .41f * shock);
        if (up > 0) art.Slide(slide, up);
        if (age >= 0 && age < .27f)
        {
            float x = .39f + .97f * S(.01f, .19f, age), amp = S(.27f, .104f, age);
            art.Round(x, -.02f, 0, .50f, amp, 1);
            art.Glow(x, -.005f, .62f, .067f, Brass, amp);
            art.Glow(x, 0, .38f, .25f, 0xff9a20, .86f * amp);
        }
        Exhaust(t);
    }

    private void Exhaust(float t)
    {
        float age = t - Seat;
        Pulse(age, .55f, .125f, .77f);
        Eject(age, .55f, .125f, .98f, 26, 45);
        float fired = t - .425f;
        Pulse(fired, 1.32f, -.02f, .43f);
        Eject(fired, 1.28f, -.027f, .62f, 13, 23, -.37f);
        Vent(fired, 1.36f, -.052f, .82f, 7, .74f);
        Vent(age, .56f, -.175f, -.71f, 6, .56f);
    }
}
