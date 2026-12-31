using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 추격전 효과: 부서지는 지형의 파편과 먼지, 포효 고리, 길 표시, 보스 몸에서 나는 증기·불꽃.
/// 규칙이 알린 일(ChaseCue)과 부서진 칸을 받아 그리기만 하고, 판정에는 관여하지 않는다. 위험 표시는 ChaseHazardView가 맡는다.
/// </summary>
public sealed class DestroyerChaseEffects : MonoBehaviour
{
    private const float Tau = Mathf.PI * 2f, RingTime = 1.3f;
    /// <summary>화면 밖 이만큼까지는 효과를 낸다.</summary>
    private const float Margin = 3f;
    private const float DrillFrom = 4.6f, DrillTo = 6.3f;

    private static readonly byte WallCode = ChaseCell.Code(ChaseCellKind.Solid, ChaseCellSkin.Wall), MachineCode = ChaseCell.Code(ChaseCellKind.Solid, ChaseCellSkin.Machine);
    private static readonly Color32 SteamColor = new(176, 170, 168, 255);

    private struct BrokenCell
    {
        public int x, y;
        public byte code;
        public ChaseBreakCause cause;
    }

    private struct Ring
    {
        public Vector2 center;
        public float angle, time;
        public bool big;
    }

    private DestroyerChaseSimulation sim;
    private DestroyerChaseBossRig rig;
    private DestroyerChaseParticles particles;
    private ChaseHazardView hazards;
    private ChaseMeshBuilder behind, moving, front;
    private readonly List<BrokenCell> broken = new();
    private readonly List<Ring> rings = new();
    private float clock;
    private Rect view;
    private Vector2 player;

    public int ParticleCount => particles.Count;

    public void Configure(DestroyerChaseSimulation simulation, DestroyerChaseBossRig bossRig, DestroyerChaseTheme[] rowThemes, Material material)
    {
        sim = simulation;
        rig = bossRig;
        particles = new DestroyerChaseParticles(sim.Grid, rowThemes);
        hazards = new ChaseHazardView(sim, rowThemes);
        var bounds = ChaseMeshBuilder.RoomBounds(sim.Course);
        behind = new ChaseMeshBuilder("ChaseBehind", bounds, 1024);
        behind.CreateRenderer("Behind", transform, material, 0, DestroyerChaseSorting.Behind);
        moving = new ChaseMeshBuilder("ChaseMoving", bounds, 256);
        moving.CreateRenderer("Moving", transform, material, 0, DestroyerChaseSorting.Hazard);
        front = new ChaseMeshBuilder("ChaseFront", bounds, 1024);
        front.CreateRenderer("Front", transform, material, DestroyerChaseSorting.ParticleLayer, DestroyerChaseSorting.Front);
        sim.Grid.Broken += OnBroken;
    }

    private void OnDestroy()
    {
        if (sim != null) sim.Grid.Broken -= OnBroken;
        behind?.Dispose();
        moving?.Dispose();
        front?.Dispose();
    }

    public void Clear()
    {
        particles.Clear();
        hazards.Clear();
        broken.Clear();
        rings.Clear();
    }

    private void OnBroken(int x, int y, byte code, ChaseBreakCause cause) => broken.Add(new BrokenCell { x = x, y = y, code = code, cause = cause });

    private bool Seen(float x, float y) => x > view.xMin - Margin && x < view.xMax + Margin && y > view.yMin - Margin && y < view.yMax + Margin;

    // ------------------------------------------------------------------ 한 틱에 부서진 칸

    /// <summary>한 틱에 부서진 칸을 모아 파편을 낸다. 한꺼번에 많이 부서지면 칸마다 내는 수를 줄인다.</summary>
    public void FlushBroken()
    {
        if (broken.Count == 0) return;
        DestroyerChaseBoss boss = sim.Boss;
        float dense = broken.Count > 14 ? 0.35f : broken.Count > 6 ? 0.6f : 1f, c = Mathf.Cos((float)boss.HeadAngle), s = Mathf.Sin((float)boss.HeadAngle);
        foreach (var cell in broken)
        {
            if (cell.cause == ChaseBreakCause.Door) continue;
            hazards.Heat(cell.x, cell.y);
            float x = cell.x + 0.5f, y = cell.y + 0.5f;
            if (!Seen(x, y)) continue;
            float vx = 0f, vy = 0f;
            switch (cell.cause)
            {
                case ChaseBreakCause.Boss:
                    vx = c * (2f + particles.Random01() * 6f) + (x - (float)boss.x) * 0.5f;
                    vy = s * 4f + 3f + (y - (float)boss.y) * 0.8f;
                    break;
                case ChaseBreakCause.Laser:
                    vx = particles.Random11() * 3f;
                    vy = 4f * particles.Random01();
                    break;
                case ChaseBreakCause.Opened:
                    vx = (x - player.x) * 0.6f + particles.Random11() * 3f;
                    vy = 2f + particles.Random01() * 3f;
                    break;
            }
            for (int i = 0; i < 3; i++)
                if (particles.Random01() < dense) particles.Shard(x, y, cell.code, cell.cause, vx, vy);
            if (particles.Random01() < dense * 0.55f) particles.Dust(x, y, 1, 0.5f, 0.65f);
            if (cell.cause == ChaseBreakCause.Laser || (cell.cause == ChaseBreakCause.Boss && particles.Random01() < 0.16f)) particles.Sparks(x, y, 2, 9f);
        }
        broken.Clear();
    }

    // ------------------------------------------------------------------ 알림

    public void Handle(in ChaseCue cue)
    {
        hazards.Handle(cue);
        DestroyerChaseBoss boss = sim.Boss;
        DestroyerChaseParticles p = particles;
        float x = (float)cue.x, y = (float)cue.y, width = (float)cue.width, height = (float)cue.height;
        switch (cue.kind)
        {
            case ChaseCueKind.Roar:
                Roar(cue.big);
                break;
            case ChaseCueKind.Breach:
                Burst(cue);
                break;
            case ChaseCueKind.Ram:
                for (int i = 0; i < 18; i++) p.Dust((float)boss.x + 2f + p.Random11() * 2f, (float)boss.y - 2f + p.Random01() * 1.2f, 1, 0.8f, 0.9f, 0.8f);
                p.Sparks((float)boss.x, (float)boss.y - 2f, 14, 12f, 0f, 0.6f);
                break;
            case ChaseCueKind.Lunge:
                Leap(x, y, (float)cue.angle);
                break;
            case ChaseCueKind.Bite:
                p.Sparks(x, y, 8, 9f, (float)cue.angle, 0.8f);
                break;
            case ChaseCueKind.Emerged:
                for (int i = 0; i < 12; i++) p.Dust(x + p.Random11(), y + p.Random11(), 1, 1f, 0.8f);
                break;
            case ChaseCueKind.Rumble:
                if (p.Random01() < 0.8f) p.Dust(x + p.Random11(), y - 0.4f, 1, 0.4f, 0.8f, -1f);
                break;
            case ChaseCueKind.RockWarned:
                for (int i = 0; i < (cue.big ? 10 : 5); i++) p.Dust(x + p.Random01() * width, y, 1, 0.3f, 0.7f, -1f);
                break;
            case ChaseCueKind.RockShattered:
                for (int i = 0; i < 9; i++)
                    p.Shard(x + p.Random01() * width, y + p.Random01() * height, DestroyerChaseGrid.Rubble, ChaseBreakCause.Opened, p.Random11() * 6f, 2f + p.Random01() * 5f);
                for (int i = 0; i < 7; i++) p.Dust(x + p.Random01() * width, y + 0.2f, 1, 0.6f, 0.8f);
                break;
            case ChaseCueKind.RockPiled:
                Fill(new Rect(x, y, width, height), Mathf.Min(34, (int)(width * height * 0.5f)), 0.4f, 0.55f);
                for (int i = 0; i < 10; i++)
                {
                    p.Shard(x + p.Random01() * width, y + 0.3f, WallCode, ChaseBreakCause.Opened, p.Random11() * 7f, 3f + p.Random01() * 4f);
                    p.Dust(x + p.Random01() * width, y + 0.2f, 1, 0.6f, 0.9f);
                }
                break;
            case ChaseCueKind.PieceLoosened:
                if (Seen(x, y)) p.Dust(x, y - 0.4f, 1, 0.3f, 0.45f, -1f);
                break;
            case ChaseCueKind.PieceCrumbled:
                if (!Seen(x, y)) break;
                for (int i = 0; i < 3; i++) p.Shard(x, y + 0.2f, cue.code, ChaseBreakCause.Opened, p.Random11() * 3f, 1.5f + p.Random01() * 3f);
                p.Dust(x, y + 0.1f, 2, 0.4f, 0.6f);
                break;
            case ChaseCueKind.CrumbleStarted:
                for (int i = 0; i < 4; i++) p.Dust(cue.area.x + p.Random01() * cue.area.width, cue.area.y, 1, 0.3f, 0.6f, -1f);
                break;
            case ChaseCueKind.PlugOpened:
                Fill(Area(cue.area), 20, 0.8f, 0.8f);
                break;
            case ChaseCueKind.IncidentDone:
                if (sim.Course.incidents[cue.index].kind != ChaseIncidentKind.Door) Fill(Area(cue.area), 16, 0.7f, 0.9f);
                break;
            case ChaseCueKind.LeverPulled:
                p.Sparks(x, y + 1.2f, 6, 5f);
                break;
            case ChaseCueKind.GateOpened:
                for (int i = 0; i < 6; i++) p.Dust(cue.area.x + p.Random01() * cue.area.width, cue.area.y + 0.1f, 1, 0.5f, 0.7f);
                break;
            case ChaseCueKind.DeviceBroken:
                DeviceBroken(new Vector2(x, y));
                break;
        }
    }

    /// <summary>길에 놓인 장치가 부서진 자리.</summary>
    public void DeviceBroken(Vector2 at)
    {
        DestroyerChaseParticles p = particles;
        p.Sparks(at.x, at.y, 16, 12f);
        for (int i = 0; i < 8; i++)
            p.Shard(at.x + p.Random11() * 0.7f, at.y + p.Random11() * 0.7f, MachineCode, ChaseBreakCause.Laser, p.Random11() * 7f, 2f + p.Random01() * 5f);
        p.Dust(at.x, at.y, 4, 0.8f, 0.7f);
    }

    private static Rect Area(ChaseRect r) => new(r.x, r.y, r.width, r.height);

    private void Fill(Rect area, int amount, float spread, float alpha)
    {
        for (int i = 0; i < amount; i++)
            particles.Dust(area.x + particles.Random01() * area.width, area.y + particles.Random01() * area.height, 1, spread, alpha);
    }

    private void Roar(bool big)
    {
        float angle = (float)sim.Boss.HeadAngle, c = Mathf.Cos(angle), s = Mathf.Sin(angle), x = (float)sim.Boss.x + c * 5f, y = (float)sim.Boss.y + s * 5f;
        rings.Add(new Ring { center = new Vector2(x, y), angle = angle, big = big });
        for (int i = 0; i < 8; i++) particles.Dust(x + c * 2f, y + s * 2f, 1, 1.2f, 0.5f);
    }

    // 갈던 바위를 뚫고 튀어나온다.
    private void Leap(float x, float y, float angle)
    {
        if (!Seen(x, y)) return;
        DestroyerChaseParticles p = particles;
        float c = Mathf.Cos(angle), s = Mathf.Sin(angle), bx = x - c * 1.5f, by = y - s * 1.5f;
        for (int i = 0; i < 9; i++)
        {
            p.Dust(bx + p.Random11() * 1.6f, by + p.Random11() * 1.6f, 1, 0.5f, 0.8f);
            p.Shard(bx + p.Random11() * 1.4f, by + p.Random11() * 1.4f, WallCode, ChaseBreakCause.Boss, c * (6f + p.Random01() * 8f), s * 6f + 3f + p.Random01() * 3f);
        }
        p.Sparks(x, y, 14, 13f, angle, 0.9f);
    }

    // 벽·바닥을 꿰뚫고 나오는 자리
    private void Burst(in ChaseCue cue)
    {
        DestroyerChaseParticles p = particles;
        float along = (float)cue.position, entry = (float)(cue.direction > 0 ? cue.near : cue.far), x, y, angle;
        switch (cue.axis)
        {
            case ChaseAxis.Diagonal:
                (x, y, angle) = ((float)cue.x, (float)cue.y, (float)cue.angle);
                break;
            case ChaseAxis.Horizontal:
                (x, y, angle) = (along, entry, cue.direction * Mathf.PI * 0.5f);
                break;
            default:
                (x, y, angle) = (entry, along, cue.direction > 0 ? 0f : Mathf.PI);
                break;
        }
        float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
        for (int i = 0; i < 26; i++) p.Dust(x + p.Random11() * 2f, y + p.Random11() * 1.2f, 1, 0.9f, 0.9f, 1.4f);
        p.Sparks(x, y, 18, 15f, angle, 1.1f);
        for (int i = 0; i < 16; i++)
            p.Shard(x + p.Random11() * 1.8f, y + p.Random11() * 0.8f, WallCode, ChaseBreakCause.Boss, c * 9f + p.Random11() * 6f, s * 9f + p.Random11() * 5f + 2f);
    }

    /// <summary>Player가 맞거나 잡힌 자리.</summary>
    public void PlayerHit(Vector2 at, bool caught)
    {
        particles.Sparks(at.x, at.y, caught ? 26 : 12, caught ? 13f : 10f);
        if (caught) particles.Dust(at.x, at.y, 10, 1f, 0.8f);
    }

    // ------------------------------------------------------------------ 매 프레임

    /// <summary>window는 카메라에 보이는 범위, playerAt은 화면에 보이는 Player 자리(방 좌표).</summary>
    public void Present(float dt, Rect window, Vector2 playerAt, bool showGuide)
    {
        view = window;
        player = playerAt;
        clock += dt;
        if (dt > 0f)
        {
            Emit(dt);
            particles.Update(dt);
            for (int i = rings.Count - 1; i >= 0; i--)
            {
                Ring ring = rings[i];
                ring.time += dt;
                rings[i] = ring;
                if (ring.time > RingTime) rings.RemoveAt(i);
            }
        }
        hazards.Update(dt, window);

        var around = Rect.MinMaxRect(window.xMin - Margin, window.yMin - Margin, window.xMax + Margin, window.yMax + Margin);
        behind.Clear();
        hazards.DrawBehind(behind);
        if (showGuide) DrawGuide(around);
        particles.Draw(behind, false, around);
        behind.Upload();

        moving.Clear();
        hazards.DrawMoving(moving);
        moving.Upload();

        front.Clear();
        particles.Draw(front, true, around);
        DrawRings();
        hazards.DrawWarnings(front);
        front.Upload();
    }

    // 몸에서 계속 새는 증기, 벽을 긁는 먼지, 헛도는 드릴·톱날의 불꽃, 진동에 떨어지는 부스러기
    private void Emit(float dt)
    {
        DestroyerChaseParticles p = particles;
        ChaseBossPose pose = rig.Pose;
        ChaseBossLife life = rig.Life;
        if (p.Random01() < dt * (1.5f * life.Still + 2.5f * life.Howl + 6f * life.Rev + 4f * life.Strain)) Steam(pose);
        if (!pose.headHidden && pose.layers[0] == ChaseNodeLayer.Front)
        {
            if (life.Howl > 0.3f && p.Random01() < dt * 26f * life.Howl)
            {
                Vector2 at = pose.MouthAt(3.2f + p.Random01() * 1.6f);
                float a = pose.headAngle + p.Random11() * 0.75f, v = 9f + p.Random01() * 11f;
                p.Puff(at, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * v, 0.12f + p.Random01() * 0.14f, 1.3f, 0.2f, 0.45f + p.Random01() * 0.35f, 2f, 0.2f, p.ThemeAt(at.y).dust);
            }
            if (life.Charge > 0.15f && life.Fire < 0.2f && p.Random01() < dt * 34f * life.Charge)
            {
                Vector2 to = pose.MouthAt((float)DestroyerChaseBoss.BeamReach);
                float a = p.Random01() * Tau, d = 1.6f + p.Random01() * 2.2f;
                p.Gather(to + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d, to, 5.2f, 0.2f);
            }
            if (life.Strain > 0.12f) Grind(pose, life.Strain, dt);
        }
        Scrape(pose, (float)sim.Boss.speed > 2.5f ? 1f : 0.7f * life.Strain, dt);
        if (p.Random01() < dt * (2f + 20f * (float)sim.Shake)) DropCrumb();
        if (sim.Beam != null && sim.Beam.Firing && p.Random01() < dt * 26f) p.Dust((float)sim.Beam.EndX, (float)sim.Beam.EndY, 1, 0.4f, 0.7f, 1.2f);
        if (sim.Sequence == null) return;
        foreach (var breach in sim.Sequence.Breaches)
        {
            if (breach.state != ChaseBreach.State.Warned || p.Random01() >= dt * 34f) continue;
            bool across = breach.axis == ChaseAxis.Horizontal;
            float side = (float)breach.position + p.Random11() * 1.9f, entry = (float)(breach.direction > 0 ? breach.near + 0.15 : breach.far - 0.15);
            float x = across ? side : entry, y = across ? entry : side;
            p.Dust(x, y, 1, 0.25f, 0.8f, across && breach.direction > 0 ? 2.2f : -0.6f);
            if (p.Random01() < 0.5f) p.Sparks(x, y, 1, 7f);
        }
    }

    private void Steam(ChaseBossPose pose)
    {
        DestroyerChaseParticles p = particles;
        int i = (int)(p.Random01() * Mathf.Min(7, pose.segments));
        if (pose.layers[i] != ChaseNodeLayer.Front || !Seen(pose.x[i], pose.y[i])) return;
        float a = pose.angles[i] + (p.Random01() < 0.5f ? 1f : -1f) * (Mathf.PI / 2f + p.Random11() * 0.4f);
        var way = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        for (int k = 0; k < 3; k++)
            p.Puff(new Vector2(pose.x[i], pose.y[i]) + way * 1.1f, new Vector2(way.x * (2f + p.Random01() * 2.4f), way.y * (2f + p.Random01() * 2.4f) + 0.4f),
                0.16f + p.Random01() * 0.18f, 1.1f, 0.34f, 0.5f + p.Random01() * 0.5f, 2.6f, 1.6f, SteamColor);
    }

    // 느려진 동안: 헛도는 드릴 양옆과 등의 톱날에서 불꽃이 튄다.
    private void Grind(ChaseBossPose pose, float strain, float dt)
    {
        DestroyerChaseParticles p = particles;
        if (p.Random01() < dt * 38f * strain)
        {
            Vector2 at = pose.MouthAt(Mathf.Lerp(DrillFrom, DrillTo, p.Random01()));
            p.Sparks(at.x, at.y, 2, 11f, pose.headAngle + (p.Random01() < 0.5f ? 1f : -1f) * (Mathf.PI / 2f + 0.5f), 0.6f);
            if (p.Random01() < 0.45f) p.Dust(at.x, at.y, 1, 0.5f, 0.6f);
        }
        ChaseBodySegment[] segments = sim.Boss.Segments;
        for (int i = 0; i < segments.Length; i++)
        {
            if (!segments[i].saw || pose.layers[i] != ChaseNodeLayer.Front || p.Random01() >= dt * 9f * strain) continue;
            float angle = pose.angles[i], x = (pose.x[i] + pose.x[i + 1]) * 0.5f, y = (pose.y[i] + pose.y[i + 1]) * 0.5f, k = 2.1f * pose.flips[i];
            if (Seen(x, y)) p.Sparks(x - Mathf.Sin(angle) * k, y + Mathf.Cos(angle) * k, 3, 9f, angle + Mathf.PI, 0.7f);
        }
    }

    // 몸통이 벽을 긁는 먼지
    private void Scrape(ChaseBossPose pose, float amount, float dt)
    {
        if (amount <= 0f) return;
        DestroyerChaseParticles p = particles;
        for (int i = 0; i < pose.segments; i++)
        {
            if (pose.layers[i] != ChaseNodeLayer.Front || p.Random01() >= dt * 5f * amount || !Seen(pose.x[i], pose.y[i])) continue;
            float a = pose.angles[i] + (p.Random01() < 0.5f ? Mathf.PI / 2f : -Mathf.PI / 2f), x = pose.x[i] + Mathf.Cos(a) * 1.5f, y = pose.y[i] + Mathf.Sin(a) * 1.5f;
            p.Dust(x, y, 1, 0.3f, 0.55f);
            if (p.Random01() < 0.35f) p.Sparks(x, y, 2, 7f, a, 1.2f);
        }
    }

    private void DropCrumb()
    {
        float x = player.x + particles.Random11() * 12f;
        int column = Mathf.FloorToInt(x), from = Mathf.FloorToInt(player.y);
        for (int y = from; y < from + 8; y++)
        {
            if (!sim.Grid.Blocks(column, y)) continue;
            if (y <= player.y - 0.5f || sim.Grid.Blocks(column, y - 1)) return;
            particles.Dust(x, y - 0.1f, 1, 0.2f, 0.5f, -1f);
            if (particles.Random01() < 0.7f) particles.Crumb(x, y - 0.15f);
            return;
        }
    }

    // ------------------------------------------------------------------ 그리기

    // 갈 길을 가리키는 꺾쇠: 지금 구간부터 세 구간 앞까지. 아직 막힌 곳에는 표시하지 않는다.
    private void DrawGuide(Rect window)
    {
        ChaseSegment[] segments = sim.Track.Segments;
        int current = sim.Track.SegmentAt(sim.Progress).index, back = sim.Course.turnBackVertex;
        for (int i = current; i < segments.Length && i <= current + 3; i++)
        {
            // 되돌아 달리는 자리에서는 지금 갈 쪽만 보인다.
            if (sim.TurnedBack ? i < back : i >= back) continue;
            ChaseSegment s = segments[i];
            float length = (float)(s.end - s.start), angle = s.heading switch { ChaseHeading.Right => 0f, ChaseHeading.Left => Mathf.PI, ChaseHeading.Up => Mathf.PI / 2f, _ => -Mathf.PI / 2f };
            var way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            ChasePoint start = sim.Track.Route[i];
            var origin = new Vector2((float)start.x, (float)start.y + (Mathf.Abs(way.x) > 0.5f ? 0.55f : 0f));
            int count = Mathf.Max(1, Mathf.FloorToInt(length / 9f));
            for (int k = 0; k < count; k++)
            {
                Vector2 at = origin + way * Mathf.Min(length - 1f, 3.4f + k * 9f);
                if (!window.Contains(at) || sim.Grid.Blocks(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y))) continue;
                Color32 color = particles.ThemeAt(at.y).arrow;
                for (int q = 0; q < 3; q++)
                {
                    float phase = Mathf.Repeat(clock * 1.6f - q * 0.22f, 1f);
                    behind.Chevron(at + way * ((q - 1) * 0.5f), angle, 0.6f, ChaseMeshBuilder.Fade(color, 0.14f + 0.38f * Mathf.Max(0f, Mathf.Sin(phase * Mathf.PI))));
                }
            }
        }
    }

    // 화면 굴절이 소리의 물결을 맡으므로 고리는 옅게만 그린다.
    private void DrawRings()
    {
        foreach (var ring in rings)
            for (int k = 0; k < 4; k++)
            {
                float t = ring.time - k * 0.11f;
                if (t < 0f || t > 0.9f) continue;
                float a = 1f - t / 0.9f, radius = 1.2f + t * (ring.big ? 19f : 15f);
                front.Arc(ring.center, radius, radius, ring.angle - 0.95f, ring.angle + 0.95f, 0.26f * a + 0.04f,
                    ChaseMeshBuilder.Fade(new Color32(255, (byte)(120 + 25 * k), 80, 255), 0.126f * a * a), true, 0.35f);
            }
    }
}
