using UnityEngine;
using static UnityEngine.Mathf;
using static RailFxKit;
using Tint = RailFxCanvas.Tint;

// 레일건 실사풍 기본 사격 연출 한 발(본탄·충전 추가타 공용, 2026-12-20 사용자 확정안 "실사풍 · 불꽃 35%").
// 사격실 시안(tools/Art/RailgunPreview/styles/real.js)의 basicShot · muzzleGas · gunDetail(월드에 남는 부분) · dummyMarks · backLightA · wallMarks를
// 같은 식·같은 시드로 옮겼다. 기존 광선(RailgunLaserVisual)은 그대로 두고 그 아래위에 덧그린다. 판정과는 무관하다.
// - 좌표: 쏜 순간의 Player 위치(anchor)가 원점인 시안의 공격 국소 좌표(칸, y 아래 +, 쏘는 쪽이 +x). 왼쪽 사격은 좌우를 뒤집어 그린다.
// - 층: Back(캐릭터 뒤 — 바닥에 드리우는 빛) / Mid(광선 아래 — 관통 자국·충격 가스·배기 증기) / Front(광선 위 — 불꽃·파편·연기·벽 자국).
// - 바닥: 시안은 평평한 바닥 하나지만 인게임은 지형이 달라, 쏘는 순간 총구·중간·관통점·끝점 아래 바닥을 한 번씩 찾아 둔다(Plan.SampleFloors).
//   없으면(NaN) 불꽃이 튕기지 않고 떨어지고 바닥 빛도 그리지 않는다.
// - 벽: 시안은 정면의 수직 벽 하나지만 인게임은 바닥·천장·경사에도 막히므로 막힌 면의 법선에 맞춰 튀는 방향과 자국을 돌린다.
// - 시각만으로 그림이 정해진다(고정 시드). 시간은 부르는 쪽(풀 개체)이 Time.deltaTime으로 세므로 히트스톱 때 함께 멈춘다.
internal sealed class RailShotFx
{
    internal const float Duration = 1.42f;   // 쏜 뒤 가장 늦게 끝나는 것(과열 방울)까지(초)
    internal const int MaxHits = 6;
    private const float ShotLife = 1000f;    // 시안 life.shot(ms): 이 뒤로는 사격 덧그림을 그리지 않는다
    private const float FloorReach = 14f;    // 바닥을 찾는 깊이(칸)
    private const float GunScale = 1.3f;     // 레일건 모형 배율(모형 좌표(칸) → 모형 로컬)
    // 시안 조절값(확정): 디테일·광량·연기·아지랑이 100%, 불꽃·파편 35%
    private const float D = 1f, L = 1f, S = 1f, Z = 1f, N = .35f;

    /// <summary>쏘는 쪽(무기)이 채워 넘기는 한 발의 정보. 풀 개체마다 연출이 자기 사본을 갖는다.</summary>
    internal sealed class Plan
    {
        internal Vector2 anchor, muzzle, direction, wallNormal;
        internal float facing = 1f, length, heat;
        internal bool blocked, overheated;
        internal int index;                 // 0 = 본탄, 1부터 = 충전 추가타
        internal Transform gun;             // 레일건 모형(본탄만) — 과열 방울·배기 증기가 나오는 자리
        internal float floorMuzzle = float.NaN, floorMid = float.NaN, floorEnd = float.NaN;   // 월드 높이
        internal int hitCount;
        internal readonly Transform[] hitTargets = new Transform[MaxHits];
        internal readonly Vector2[] hitPoints = new Vector2[MaxHits];
        internal readonly float[] hitDistances = new float[MaxHits], hitHalves = new float[MaxHits], hitFloors = new float[MaxHits];

        /// <summary>anchor = 쏜 순간 Player 위치, muzzle·direction = 광선의 출발점과 방향(월드), index = 0 본탄 · 1부터 추가타.</summary>
        internal void Begin(Vector2 anchor, int ownerFacing, Vector2 muzzle, Vector2 direction, float length, bool blocked, Vector2 wallNormal, int index)
        {
            this.anchor = anchor;
            this.muzzle = muzzle;
            this.direction = direction.sqrMagnitude > 1e-8f ? direction.normalized : new Vector2(ownerFacing < 0 ? -1f : 1f, 0f);
            // 쏘는 쪽이 +x가 되게 뒤집는다(마우스로 등 뒤를 쏘면 보는 쪽과 다르다). 거의 수직이면 보는 쪽을 따른다.
            facing = Abs(this.direction.x) > .02f ? Sign(this.direction.x) : ownerFacing < 0 ? -1f : 1f;
            this.length = Max(0f, length);
            this.blocked = blocked;
            this.wallNormal = wallNormal;
            this.index = index;
            gun = null;
            heat = 0f;
            overheated = false;
            hitCount = 0;
            floorMuzzle = floorMid = floorEnd = float.NaN;
        }

        /// <summary>관통한 적 하나. point = 광선 위의 맞은 곳(월드), distance = 총구에서의 거리, half = 적의 가로 반폭(칸).</summary>
        internal void AddHit(Transform target, Vector2 point, float distance, float half)
        {
            if (hitCount >= MaxHits) return;
            int at = hitCount++;
            // 총구에서 가까운 순서로 둔다(시안의 hits와 같은 순서)
            for (; at > 0 && hitDistances[at - 1] > distance; at--)
            {
                hitTargets[at] = hitTargets[at - 1];
                hitPoints[at] = hitPoints[at - 1];
                hitDistances[at] = hitDistances[at - 1];
                hitHalves[at] = hitHalves[at - 1];
            }
            hitTargets[at] = target;
            hitPoints[at] = point;
            hitDistances[at] = distance;
            hitHalves[at] = half;
        }

        /// <summary>총구·중간·끝점·관통점 아래의 바닥을 모터로 찾는다(통과 발판 포함).</summary>
        internal void SampleFloors(RaycastMotor2D motor)
        {
            floorMuzzle = FloorBelow(motor, muzzle);
            floorMid = FloorBelow(motor, muzzle + direction * (length * .5f));
            floorEnd = FloorBelow(motor, muzzle + direction * Max(0f, length - .15f));   // 끝점은 벽 속이라 조금 물러나서 찾는다
            for (int i = 0; i < hitCount; i++) hitFloors[i] = FloorBelow(motor, hitPoints[i]);
        }

        private static float FloorBelow(RaycastMotor2D motor, Vector2 point)
        {
            if (motor == null) return float.NaN;
            RaycastHit2D hit = motor.RaycastEnvironment(point, Vector2.down, FloorReach);
            return hit.collider != null ? hit.point.y : float.NaN;
        }

        internal void Clear()
        {
            gun = null;
            for (int i = 0; i < MaxHits; i++) hitTargets[i] = null;
            hitCount = 0;
        }
    }

    private readonly Transform root;
    private readonly RailFxCanvas back, mid, front;
    private bool active;
    // 공격 국소 좌표로 바꿔 둔 값(시안의 s)
    private Vector2 anchor;
    private float m = 1f, sx, sy, dx = 1f, dy, theta, len, k = 1f, width = .72f, seed = 17f, heatAfter;
    private int index;
    private bool echo, wall, steepWall, over, flatFloor;
    private Vector2 wallN = Vector2.left;
    private float wallTurn, fMuzzle, fMid, fEnd, clipFloor;
    private int hitCount;
    private readonly Transform[] hitTarget = new Transform[MaxHits];
    private readonly Vector2[] hitOffset = new Vector2[MaxHits];                // 표적 위치 기준(월드) — 자국이 표적을 따라간다
    private readonly float[] hx = new float[MaxHits], hy = new float[MaxHits], hd = new float[MaxHits], hFace = new float[MaxHits], hFloor = new float[MaxHits];
    // 총에서 나오는 것(월드에 남는다): 쏘는 순간·방울이 맺히는 순간의 총 자세로 자리를 정한다
    private Transform gun;
    private readonly Vector2[] steamAt = new Vector2[2];
    private readonly float[] steamDir = new float[2];
    private readonly bool[] dripSet = new bool[3];
    private readonly Vector2[] dripAt = new Vector2[3];

    internal bool Active => active;

    internal RailShotFx(Transform host, Material material)
    {
        root = new GameObject("RailShotFx") { hideFlags = HideFlags.DontSave }.transform;
        root.SetParent(host, false);
        back = new RailFxCanvas(root, "Back", material, RailFxStage.Layer.Back);
        mid = new RailFxCanvas(root, "Mid", material, RailFxStage.Layer.Mid);
        front = new RailFxCanvas(root, "Front", material, RailFxStage.Layer.Front);
    }

    internal void Dispose()
    {
        back.Dispose();
        mid.Dispose();
        front.Dispose();
    }

    internal void Reset()
    {
        active = false;
        gun = null;
        for (int i = 0; i < MaxHits; i++) hitTarget[i] = null;
        hitCount = 0;
        back.Hide();
        mid.Hide();
        front.Hide();
    }

    internal void Begin(Plan p)
    {
        active = true;
        anchor = p.anchor;
        m = p.facing < 0f ? -1f : 1f;
        // 풀 개체는 광선 방향으로 돌아가 있다. 연출은 월드 축(중력 아래)으로 그리므로 뿌리를 쏜 자리에 똑바로 세운다.
        root.SetPositionAndRotation(anchor, Quaternion.identity);
        Vector2 muzzle = Local(p.muzzle);
        sx = muzzle.x;
        sy = muzzle.y;
        dx = p.direction.x * m;
        dy = -p.direction.y;
        theta = Atan2(dy, dx);
        len = p.length;
        index = p.index;
        echo = index > 0;
        k = echo ? .62f : 1f;
        width = echo ? .39f : .72f;         // 광선 최대 폭(시안 s.width = peakHalfWidth × 2 × 1.5)
        seed = 17f + index * 131f;
        over = p.overheated;
        heatAfter = p.heat;

        wall = p.blocked;
        var normal = new Vector2(p.wallNormal.x * m, -p.wallNormal.y);
        wallN = wall && normal.sqrMagnitude > 1e-6f ? normal.normalized : new Vector2(-dx, -dy);
        wallTurn = Repeat(Atan2(wallN.y, wallN.x), 2f * PI) - PI;   // 시안의 벽(법선이 -x)에서 돌아간 각
        steepWall = Abs(wallN.x) > .5f;

        fMuzzle = LocalFloor(p.floorMuzzle);
        fMid = LocalFloor(p.floorMid);
        fEnd = LocalFloor(p.floorEnd);
        flatFloor = Abs(fMuzzle - fMid) < .12f && Abs(fMid - fEnd) < .12f;   // NaN이 있으면 false
        clipFloor = Max(fMuzzle, Max(fMid, fEnd));
        if (float.IsNaN(fMuzzle) || float.IsNaN(fMid) || float.IsNaN(fEnd)) clipFloor = float.NaN;

        hitCount = Min(p.hitCount, MaxHits);
        float cos = Max(.5f, Cos(theta));
        for (int i = 0; i < hitCount; i++)
        {
            Transform target = p.hitTargets[i];
            hitTarget[i] = target;
            hitOffset[i] = target != null ? p.hitPoints[i] - (Vector2)target.position : Vector2.zero;
            Vector2 at = Local(p.hitPoints[i]);
            hx[i] = at.x;
            hy[i] = at.y;
            hd[i] = p.hitDistances[i];
            hFace[i] = Clamp(p.hitHalves[i], .2f, 1.6f) / cos;   // 시안 더미의 반폭 0.4칸 자리
            hFloor[i] = LocalFloor(p.hitFloors[i]);
            if (!float.IsNaN(clipFloor)) clipFloor = float.IsNaN(hFloor[i]) ? float.NaN : Max(clipFloor, hFloor[i]);
        }

        gun = p.gun;
        for (int j = 0; j < dripSet.Length; j++) dripSet[j] = false;
        for (int j = 0; j < 2; j++)
        {
            float side = j == 0 ? -1f : 1f;
            Vector2 vent = GunPoint(.55f, .24f * side), axis = GunPoint(.55f, 0f);
            steamAt[j] = vent;
            steamDir[j] = Atan2(vent.y - axis.y, vent.x - axis.x);   // 총열에서 바깥쪽
        }
        Draw(0f);
    }

    /// <summary>쏜 뒤 지난 시간(초)의 모습을 그린다.</summary>
    internal void Draw(float age)
    {
        if (!active) return;
        float ms = age * 1000f;

        back.Begin(m);
        BackLight(back, ms);
        back.End();

        mid.Begin(m, false);
        DummyMarks(mid, ms);
        MuzzleGas(mid, ms);
        if (!echo) GunWorld(mid, ms);
        mid.End();

        front.Begin(m);
        if (ms <= ShotLife)
        {
            front.Save();
            ClipField(front);
            front.Translate(sx, sy);
            front.Rotate(theta);
            BasicShot(front, ms);
            front.Restore();
        }
        WallMarks(front, ms);
        front.End();
    }

    // ---------- 좌표 ----------
    private Vector2 Local(Vector2 world) => new((world.x - anchor.x) * m, anchor.y - world.y);
    private float LocalFloor(float worldY) => float.IsNaN(worldY) ? float.NaN : anchor.y - worldY;

    // 총 좌표(원점 = 총 중심, +x = 총구, +y = 총열 아래쪽, 칸) → 공격 국소 좌표. 총이 꺼졌으면 쏜 순간의 사격축으로 대신한다.
    private Vector2 GunPoint(float lx, float ly)
    {
        if (gun != null && gun.gameObject.activeInHierarchy)
            return Local(gun.TransformPoint(new Vector3(lx / GunScale, -ly / GunScale, 0f)));
        float ox = sx - dx * 1.7f, oy = sy - dy * 1.7f;
        return new Vector2(ox + dx * lx - dy * ly, oy + dy * lx + dx * ly);
    }

    // 시안 clipField: 바닥선 아래와 벽 너머는 그리지 않는다.
    private void ClipField(RailFxCanvas c)
    {
        if (!float.IsNaN(clipFloor)) c.Clip(0f, -1f, clipFloor);
        ClipWall(c);
    }

    private void ClipWall(RailFxCanvas c)
    {
        if (!wall) return;
        float ex = sx + dx * len, ey = sy + dy * len;
        c.Clip(wallN.x, wallN.y, -(wallN.x * ex + wallN.y * ey));
    }

    // 사격축 위 d 지점 아래의 바닥까지 높이(시안 floorAt). floor = 그 지점에서 찾아 둔 바닥(국소 y).
    private float FloorAt(float floor, float d) => floor - (sy + dy * d);

    // ---------- 바닥에 드리우는 빛(시안 backLightA) ----------
    private void BackLight(RailFxCanvas c, float age)
    {
        if (age < 0f || age > 800f) return;
        float flash = Exp(-age / 48f) * k * L, warm = Smooth(0f, 40f, age) * Exp(-age / 240f) * k * L;
        Tint key = echo ? Tint.Rose : Tint.Blue;
        float reach = wall ? len : Min(len, 12f), ex = sx + dx * reach, ey = sy + dy * reach;
        c.FloorBand(fMuzzle, sx + .3f, sy, 1.3f, key, flash * .7f);
        // 사격선 전체의 띠는 바닥이 평평하게 이어질 때만(시안의 바닥) 그린다 — 낭떠러지·계단 위에 띠가 뜨지 않게
        if (flatFloor) c.FloorBand(fMid, (sx + ex) / 2f, (sy + ey) / 2f, Abs(ex - sx) / 2f, key, flash * .32f);
        for (int i = 0; i < hitCount; i++)
        {
            c.FloorBand(hFloor[i], hx[i], hy[i], 1f, key, flash * .5f);
            c.FloorBand(hFloor[i], hx[i], hy[i], .8f, Tint.Orange, warm * .5f);
        }
        if (wall) c.FloorBand(fEnd, ex, ey, .9f, Tint.Orange, warm * .55f);
    }

    // ---------- 관통 자국(시안 dummyMarks): 붉게 달아오른 구멍이 식고 그을음·실금이 잠깐 남는다 ----------
    private void DummyMarks(RailFxCanvas c, float ms)
    {
        if (ms < 0f) return;
        float size = echo ? .65f : 1f;
        for (int i = 0; i < hitCount; i++)
        {
            Transform target = hitTarget[i];
            if (target == null || !target.gameObject.activeInHierarchy) continue;   // 쓰러져 사라진 표적의 자국은 함께 지운다
            Vector2 at = Local((Vector2)target.position + hitOffset[i]);
            Mark(c, at.x, at.y, ms, size, i, hitOffset[i].x * m);
        }
        c.Lighter = false;
    }

    private void Mark(RailFxCanvas c, float lx, float ly, float t, float size, int index, float offset)
    {
        // 관통점이 표적 코어와 겹치므로 그을음·실금은 1.2초 안에 사라진다(표적을 더럽힌 채 두지 않는다)
        float clear = 1f - Smooth(500f, 1200f, t);
        c.Lighter = false;
        c.Dot(Tint.Soot, lx, ly, .24f * size, .28f * size, .32f * Smooth(0f, 70f, t) * clear * Min(1f, S + .3f) * k);
        if (size > .9f)
            for (int j = 0; j < 4; j++)
            {
                float a = H(index, j, offset * 10f) * TAU, length = (.08f + .12f * H(j, offset * 7f, 3)) * size;
                c.Line(lx + Cos(a) * .05f, ly + Sin(a) * .05f, lx + Cos(a) * length, ly + Sin(a) * length, .008f, 0x0b0d10,
                    .3f * D * Smooth(0f, 40f, t) * clear * k);
            }
        c.Lighter = true;
        c.Dot(Tint.Hot, lx, ly, .07f * size, .07f * size, Exp(-t / 70f) * .6f * L * k);
        c.Dot(Tint.Orange, lx, ly, .16f * size, .16f * size, Exp(-t / 300f) * .8f * L * k);
        c.Dot(Tint.Ember, lx, ly, .22f * size, .24f * size, Exp(-t / 700f) * .55f * L * k);
        // 녹은 금속 한 방울이 흘러내리며 식는다
        if (size > .9f && t < 700f)
        {
            float dt = Min(t, 420f) / 1000f, drop = .9f * dt * dt + .05f * dt;
            c.Line(lx, ly + .02f, lx + .004f, ly + .02f + drop, .016f, t < 250f ? ORANGE : EMBER, (1f - Smooth(300f, 700f, t)) * .7f * L * D);
            c.Dot(Tint.Orange, lx + .004f, ly + .02f + drop, .03f, .04f, (1f - Smooth(200f, 700f, t)) * .8f * L * D);
        }
    }

    // ---------- 총구 앞 충격 가스(시안 muzzleGas): 사격 직후 원뿔로 퍼지는 연기 ----------
    private void MuzzleGas(RailFxCanvas c, float age)
    {
        if (age <= 0f || age > 1100f) return;
        c.Save();
        ClipWall(c);
        float gas = 301f + index * 37f;
        c.Smokes(Emitter.Smoke(gas, echo ? 4 : 9, sx, sy, theta, .55f, 5f, 12f, 480f, 950f, 8f, .9f, .22f, 1.05f, .3f * S * k, SmokeLit, 18f), age, 1f);
        c.Smokes(Emitter.Smoke(gas + 1f, echo ? 3 : 7, sx, sy, theta, 1.5f, 3f, 8f, 600f, 1100f, 8f, .8f, .25f, 1.2f, .26f * S * k, SmokeSoot, 26f), age, 1f);
        // 화구가 식은 자리(축 1.2~1.5칸)에서 이어지는 조명받은 연기
        c.Smokes(Emitter.Smoke(gas + 2f, echo ? 2 : 5, sx + dx * 1.35f, sy + dy * 1.35f, theta, .9f, .6f, 1.6f, 700f, 1150f, 5f, 1.2f, .5f, 1.35f,
            .26f * S * k * (echo ? .4f : 1f), SmokeLit, 60f, .4f, .2f), age - 200f, 1f);
        c.Restore();
    }

    // ---------- 총에서 나와 월드에 남는 것(시안 gunDetail의 뒷부분): 과열 방울, 배기 증기 ----------
    private void GunWorld(RailFxCanvas c, float age)
    {
        if (age < 0f) return;
        // 과열: 레일 끝에서 녹은 방울이 바닥으로 떨어진다
        if (over)
            for (int j = 0; j < 3; j++)
            {
                float born = 60f + 170f * j + 60f * H(j, 31), t = age - born;
                if (t < 0f) continue;
                if (!dripSet[j])
                {
                    dripAt[j] = GunPoint(1.74f, .17f * (j % 2 != 0 ? -1f : 1f));
                    dripSet[j] = true;
                }
                var p = new Particle { life = 900f, x = dripAt[j].x, y = dripAt[j].y, vx = .3f + .4f * H(j, 34), vy = .4f, k = 2f, g = 9f, e = .08f };
                c.Spark(p, t, fMuzzle, .024f * N, L, 30f, .25f, 0f, H(j, 9, 33), H(j, 10, 33));
            }
        // 배기 증기: 레일 옆 배기구에서 짧게 분출한 뒤 떠오른다
        if (age < 1300f)
        {
            float strength = (.55f + .45f * heatAfter) * (over ? 1.4f : 1f);
            for (int j = 0; j < 2; j++)
                c.Smokes(Emitter.Smoke(520f + j, 5, steamAt[j].x, steamAt[j].y, steamDir[j], .7f, 1.5f, 3.5f, 550f, 1100f, 6f, 1.6f, .12f, .7f,
                    .2f * S * strength, SmokeLit, 120f), age, 1f);
        }
    }

    // ---------- 사격 덧그림(시안 basicShot). 좌표는 사격축(+x = 쏘는 방향, 원점 = 총구) ----------
    private void BasicShot(RailFxCanvas c, float age)
    {
        float w = width;
        float hot = over && !echo ? 1.4f : 1f, E = echo ? .4f : 1f;
        c.RoundCap = true;
        // 총구: 원본 흰 섬광(약 140ms) 안쪽의 백열 핵
        if (age < 90f)
        {
            float q = 1f - age / 90f;
            c.Dot(Tint.Hot, .42f * w, 0f, 1.05f * w + .25f, .3f * w + .06f, q * q * .5f * L * k * E);
        }
        // 전방 화구: 섬광이 걷히는 60~120ms에 앞으로 밀려나며 커지고, 220ms 뒤에는 연기(MuzzleGas)로 넘어간다
        if (age > 15f && age < 340f)
        {
            float u = UnitT((age - 15f) / 220f), env = Smooth(15f, 60f, age) * (1f - Smooth(150f, 320f, age));
            float cx = .55f + .9f * Ease(u), r = .55f + .85f * Ease(u);
            c.Dot(Tint.Ember, cx + .1f, 0f, r * 1.55f, r * 1.05f, env * .26f * L * k * E);
            c.Dot(Tint.Orange, cx, 0f, r * 1.2f, r * .78f, env * .42f * L * k * E);
            c.Dot(Tint.Hot, cx - .2f, 0f, r * .5f, r * .3f, env * (1f - u) * .35f * L * k * E);
            // 화구 덩어리: 축 위아래로 크게 부풀어 광선 폭 바깥에서 보인다
            c.Smokes(Emitter.Smoke(seed + 80f, echo ? 3 : 8, .45f, 0f, 0f, 1.8f, 4f, 10f, 200f, 340f, 8f, .6f, .4f, 1.35f, .5f * L * k * E, SmokeFire,
                40f, 0f, .3f, true), age - 15f, 1f);
        }
        // 압력파: 총구 앞쪽 호 하나(밝은 선 + 안쪽 어두운 선 한 쌍으로 굴절처럼), 150ms
        if (age < 150f)
        {
            float u = age / 150f, r = (echo ? .12f : .18f) + (echo ? .58f : .92f) * Ease(u), cx = .32f + .42f * Ease(u);
            float a = Pow(1f - u, 1.3f) * D * k;
            c.Ring(cx, 0f, r, .016f, 0xe9f1ff, a * .35f, 1f, -.9f, .9f);
            c.Lighter = false;
            c.Ring(cx, 0f, Max(.01f, r - .02f), .02f, 0x03070d, a * .18f, 1f, -.9f, .9f);
            c.Lighter = true;
        }
        {
            // 총구의 불꽃은 월드 방향(중력 아래)으로 그린다(시안 worldAt)
            c.Save();
            c.Rotate(-theta);
            float f = FloorAt(fMuzzle, 0f), cs = Cos(theta), sn = Sin(theta);
            // 전방 백열 분사: 공기 저항·중력이 약해 표적 너머까지 뻗는 긴 줄기(광선 폭 밖으로 퍼진다)
            c.Sparks(Emitter.Sparks(seed + 2f, 30f * hot * E, 0f, 0f, theta, .55f, 25f, 45f, 250f, 500f, 1.5f, 6f, 10f, .026f, f, 34f, 0f, .22f), age, N, L * k);
            // 레일 끝 측면 분출: 흰 핵 바깥(축 ±0.2칸)에서 위아래 바깥으로
            for (int side = -1; side <= 1; side += 2)
            {
                float ox = .05f, oy = .2f * side;
                c.Sparks(Emitter.Sparks(seed + 3f + (side > 0 ? 1f : 0f), 8f * hot * E, ox * cs - oy * sn, ox * sn + oy * cs, theta + side * 1.3f, .6f,
                    8f, 18f, 180f, 420f, 3f, 24f, 12f, .024f, f, 16f, 0f, .12f), age, N, L * k);
            }
            // 넓게 흩어지는 레일 증발 불꽃
            c.Sparks(Emitter.Sparks(seed, (echo ? 7f : 18f) * hot, 0f, 0f, theta, 1.3f, 6f, 22f, 260f, 680f, 3f, 24f, 24f, .03f, f, 18f), age, N,
                L * k * (echo ? .7f : 1f));
            c.Restore();
        }
        // 탄도: 중심광 둘레 열 아지랑이 2~3가닥, 원본 잔열 위로 주황 → 암적으로 식는 열선, 밀려나는 먼지
        if (age >= 10f && age < 700f)
        {
            float u = age / 700f, a = .24f * Pow(1f - u, 1.2f) * Smooth(10f, 80f, age) * Z * k, spread = w * (.42f + .32f * Ease(u)) + .12f * u;
            for (int j = 0; j < (echo ? 2 : 3); j++)
            {
                float side = j == 2 ? 1f : j != 0 ? -1f : 1f, off = side * spread * (j == 2 ? 1.5f : 1f);
                c.HazeBits(.25f, len - .3f, off, .08f + .1f * u, .02f + .035f * u, 5f + 1.3f * j, age * .016f * (1f + .3f * j) + j * 2.1f,
                    a * (j == 2 ? .75f : 1.15f), j == 2 ? 0xffe6c4u : 0xdce9ffu, .011f, seed + 60f + j);
            }
            c.Lighter = false;
            c.HazeBits(.25f, len - .3f, -spread * 1.2f, .1f, .025f + .03f * u, 4.4f, age * .014f + .7f, a * .45f * D, 0x03070d, .018f, seed + 66f);
            c.Lighter = true;
        }
        float near = hitCount > 0 ? hd[0] : len * .5f;
        if (age >= 110f && age < 950f)
        {
            float u = UnitT((age - 150f) / 700f);
            uint color = u < .33f ? ORANGE : u < .66f ? 0xe0642au : EMBER;
            float a = .36f * Smooth(110f, 220f, age) * (1f - Smooth(260f, 950f, age)) * L * k;
            c.Line(0f, 0f, len, 0f, .026f * (1f - .35f * u) * (echo ? .7f : 1f), color, a, .1f);
            c.Line(0f, 0f, len, 0f, .11f * (echo ? .7f : 1f), color, a * .12f, .1f);
            // 시안의 열선은 원본 잔광과 겹쳐 150~290ms에 붉게 달아오르고 둘레로 번진다. 인게임의 원본 잔광은 그보다 빨리 식으므로
            // 모자란 만큼을 붉은 발광 선(셰이더 번짐)으로 채운다. 세기는 시안과 인게임 촬영의 단면 밝기를 재서 맞췄다.
            float glow = Smooth(110f, 150f, age) * (1f - Smooth(190f, 270f, age)) * L * k;
            if (glow > .01f)
            {
                c.Neon = 1;
                c.Line(0f, 0f, len, 0f, .03f * (echo ? .7f : 1f), 0xff4a16, .3f * glow, .1f);
                c.Neon = 0;
            }
            // 식어 가며 떠오르는 백열 먼지(총구·관통점 근처에 모인다)
            int n = Nearest((echo ? 4f : 10f) * N);
            for (int j = 0; j < n; j++)
            {
                float x = H(seed + 5f, j, 6) < .65f ? near + (H(seed + 5f, j, 1) - .5f) * 2.4f : (.05f + .9f * H(seed + 5f, j, 1)) * len;
                float t = (age - 110f) / 1000f;
                float yy = (H(seed + 5f, j, 2) - .5f) * w * .5f - t * (.18f + .3f * H(seed + 5f, j, 3));
                float life = 500f + 400f * H(seed + 5f, j, 4), uu = (age - 110f) / life;
                if (uu >= 1f) continue;
                float size = .02f + .015f * H(seed + 5f, j, 5);
                c.Dot(Cooling(.2f + uu * .8f), x, yy, size, size, (1f - uu) * .8f * L * k);
            }
        }
        // 탄도 주변 먼지가 밀려난다: 관통점 ±1.2칸에 70%가 모이고 나머지는 축을 따라 드문드문
        if (age < 760f)
        {
            int n = Nearest((echo ? 6f : 12f) * N);
            for (int j = 0; j < n; j++)
            {
                float x = H(seed + 9f, j, 6) < .7f ? near + (H(seed + 9f, j, 1) - .5f) * 2.4f : (.04f + .92f * H(seed + 9f, j, 1)) * len;
                float y0 = (H(seed + 9f, j, 2) - .5f) * w * .7f;
                float speed = (1.2f + 3.4f * H(seed + 9f, j, 3)) * (y0 < 0f ? -1f : 1f), t = age / 1000f, drift = (1f - Exp(-7f * t)) / 7f;
                float y = y0 + speed * drift - t * t * .25f, lit = Exp(-age / 70f) * .6f + .16f * (1f - Smooth(260f, 760f, age));
                float size = .02f + .015f * H(seed + 9f, j, 4);
                c.Dot(H(seed + 9f, j, 7) < .6f ? Tint.Pale : Tint.Warm, x + t * .2f, y, size, size, lit * k * L * (.6f + .5f * H(seed + 9f, j, 5)));
            }
        }
        // 관통: 입사면 용융 비산 부채, 출사면 파편 원뿔, 떨어져 튕기는 금속 조각, 짧은 그을음 연기
        for (int n = 0; n < hitCount; n++)
        {
            float d = hd[n], face = hFace[n], hs = seed + 40f + n * 23f;
            float entry = Max(0f, d - face), exit = Min(len, d + face);
            if (age < 80f)
            {
                float q = 1f - age / 80f;
                for (int j = 0; j < 5; j++)
                {
                    float a = PI + (H(hs, j, 1) - .5f) * 2.2f, reach = (.35f + .6f * H(hs, j, 2)) * (echo ? .6f : 1f) * (.5f + .5f * Ease(age / 40f));
                    c.Line(entry, 0f, entry + Cos(a) * reach, Sin(a) * reach, .018f, 0xffd9a0, q * q * .8f * L * k);
                }
            }
            c.Save();
            c.Translate(entry, 0f);
            c.Rotate(-theta);
            c.Sparks(Emitter.Sparks(hs, echo ? 7f : 17f, 0f, 0f, theta + PI - .2f, 2.3f, 3f, 15f, 200f, 560f, 3.4f, 26f, 16f, .027f,
                FloorAt(hFloor[n], entry), 14f, .15f), age, N, L * k);
            c.Restore();
            c.Save();
            c.Translate(exit, 0f);
            c.Rotate(-theta);
            float f = FloorAt(hFloor[n], exit);
            c.Sparks(Emitter.Sparks(hs + 1f, echo ? 6f : 14f, 0f, 0f, theta, .85f, 7f, 22f, 180f, 480f, 3f, 24f, 10f, .024f, f, 15f, .2f), age, N, L * k);
            if (!echo)
                c.Fragments(Emitter.Sparks(hs + 2f, 4f, 0f, 0f, theta - .35f, 1.4f, 3f, 8f, 650f, 980f, 1.4f, 26f, 12f, 0f, f, 15f, 0f, 0f, .045f), age, N, L);
            c.Smokes(Emitter.Smoke(hs + 3f, echo ? 2 : 4, 0f, 0f, theta, 1.2f, 1.2f, 2.6f, 600f, 1000f, 6f, 1.4f, .2f, .8f, .3f * S * k, SmokeLit, 150f),
                age - 90f, 1f);
            c.Restore();
        }
        // 끝점(허공): 짧은 공기 압축 빛 한 번과 앞쪽 호 하나(작게, 120ms)
        float last = hitCount > 0 ? hd[hitCount - 1] : 0f;
        if (!wall && len - last > .3f && age < 120f)
        {
            float u = age / 120f;
            c.Dot(Tint.Pale, len, 0f, .35f, .35f, (1f - u) * .18f * D * k);
            c.Ring(len, 0f, (.1f + .4f * Ease(u)) * (echo ? .7f : 1f), .014f, 0xe9f1ff, Pow(1f - u, 1.4f) * .35f * D * k, 1f, -.9f, .9f);
        }
        // 벽: 튕겨 나오는 용융 비산, 벽을 타고 흘러내리는 불꽃, 벽면을 따라 오르는 그을음 연기
        if (wall)
        {
            c.Save();
            c.Translate(len - .03f, 0f);
            c.Rotate(-theta);
            float f = FloorAt(fEnd, len);
            c.Sparks(Emitter.Sparks(seed + 70f, echo ? 8f : 22f, 0f, 0f, PI - .3f + wallTurn, 2.5f, 4f, 17f, 220f, 600f, 3.4f, 26f, 18f, .028f, f, 14f, .15f),
                age, N, L * k);
            if (steepWall)
                c.Sparks(Emitter.Sparks(seed + 71f, echo ? 2f : 6f, 0f, 0f, PI / 2f + .25f, .4f, .3f, 1.5f, 400f, 800f, 2f, 5f, 120f, .022f, f, 30f, .3f),
                    age, N, L * k);
            c.Smokes(Emitter.Smoke(seed + 72f, echo ? 2 : 5, 0f, 0f, PI - .4f + wallTurn, 1f, .8f, 2f, 650f, 1050f, 5f, 1.8f, .2f, .95f, .32f * S * k, SmokeLit,
                120f), age - 60f, 1f);
            c.Restore();
        }
    }

    // 식어 가는 먼지의 색(시안 pick(['hot','warm','orange','ember'], u))
    private static Tint Cooling(float u)
    {
        int i = Min(3, Max(0, FloorToInt(u * 4f)));
        return i == 0 ? Tint.Hot : i == 1 ? Tint.Warm : i == 2 ? Tint.Orange : Tint.Ember;
    }

    // ---------- 막힌 면의 자국(시안 wallMarks): 그을음과 식어 가는 용융 자국, 흘러내리는 방울 ----------
    private void WallMarks(RailFxCanvas c, float t)
    {
        if (!wall || t < 0f) return;
        float ex = sx + dx * len, ey = sy + dy * len;
        float leave = 1f - Smooth((Duration - .35f) * 1000f, Duration * 1000f, t);   // 연출이 끝날 때 그을음이 뚝 끊기지 않게
        c.Save();
        c.Translate(ex, ey);
        c.Rotate(wallTurn);   // +x = 면 안쪽
        c.Lighter = false;
        c.Dot(Tint.Soot, .14f, 0f, .24f + .12f * k, .42f + .2f * k, .55f * Smooth(0f, 90f, t) * Min(1f, S + .3f) * k * leave);
        c.Lighter = true;
        float glow = Exp(-t / 260f);
        c.Dot(Tint.Hot, .04f, 0f, .07f, .12f, Exp(-t / 90f) * L * k);
        c.Dot(Tint.Orange, .08f, 0f, .16f, .26f, glow * .75f * L * k);
        c.Dot(Tint.Ember, .1f, 0f, .22f, .38f, Exp(-t / 700f) * .55f * L * k);
        c.Restore();
        // 방울은 세운 면에서만 면을 따라 아래로 흐른다
        if (D > 0f && k > .5f && steepWall)
        {
            float dt = Min(t, 600f) / 1000f, drop = .7f * dt * dt;
            var down = new Vector2(-wallN.y, wallN.x);
            if (down.y < 0f) down = -down;
            float x0 = ex - wallN.x * .03f + down.x * .03f, y0 = ey - wallN.y * .03f + down.y * .03f;
            c.Line(x0, y0, x0 + down.x * drop, y0 + down.y * drop, .016f, ORANGE, (1f - Smooth(250f, 800f, t)) * .6f * L * D);
        }
    }
}
