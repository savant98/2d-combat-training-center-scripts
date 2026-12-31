using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 추격전의 위험을 그린다: 구덩이와 톱날, 떨어지는 바위와 남은 조각, 무너지는 바닥, 곧 뚫릴 자리의 예고 띠.
/// 규칙의 지금 상태를 읽어 매 프레임 다시 그리기만 한다. 단위는 칸.
/// </summary>
public sealed class ChaseHazardView
{
    private const float Tau = Mathf.PI * 2f, BreachHalf = 2.1f, BreachLead = 0.9f, HotTime = 0.6f, GateTime = 0.32f, DoorTime = 0.35f;
    /// <summary>이보다 높은 데서 떨어지는 바위는 떨어질 길까지 보여 준다.</summary>
    private const float TallDrop = 7f;
    private const int RockCorners = 11, MaxSawTeeth = 32;

    /// <summary>지나갈 자리의 띠. vertical이면 세로로 선다. direction은 지나가는 쪽, calm이면 금 없이 띠만.</summary>
    private struct Band
    {
        public bool vertical, calm;
        public float center, from, to, half, time, life;
        public int direction;
    }

    /// <summary>벽·바닥 속을 지나가는 기척.</summary>
    private struct Spot
    {
        public Vector2 at;
        public float time, life;
    }

    private struct HotCell
    {
        public int x, y;
        public float at;
    }

    /// <summary>위로 말려 올라가며 열리는 셔터·문.</summary>
    private struct RisingGate
    {
        public ChaseRect area;
        public float at, duration;
    }

    private readonly DestroyerChaseSimulation sim;
    private readonly DestroyerChaseTheme[] rowThemes;
    private readonly List<Band> bands = new();
    private readonly List<Spot> spots = new();
    private readonly List<RisingGate> gates = new();
    private readonly Queue<HotCell> hot = new();
    private readonly Vector2[] corners = new Vector2[MaxSawTeeth * 2];
    private float clock;
    private Rect view;

    public ChaseHazardView(DestroyerChaseSimulation simulation, DestroyerChaseTheme[] themeByRow)
    {
        sim = simulation;
        rowThemes = themeByRow;
    }

    public void Clear()
    {
        bands.Clear();
        spots.Clear();
        gates.Clear();
        hot.Clear();
    }

    private DestroyerChaseTheme ThemeAt(float y) => rowThemes[Mathf.Clamp(Mathf.FloorToInt(y), 0, rowThemes.Length - 1)];

    // ------------------------------------------------------------------ 알림

    /// <summary>방금 부서진 칸은 잠깐 달아오른다.</summary>
    public void Heat(int x, int y) => hot.Enqueue(new HotCell { x = x, y = y, at = clock });

    public void Handle(in ChaseCue cue)
    {
        float x = (float)cue.x, y = (float)cue.y, width = (float)cue.width, height = (float)cue.height, life = (float)cue.duration;
        switch (cue.kind)
        {
            case ChaseCueKind.RamWarning:
                bands.Add(new Band { center = y, from = (float)cue.near, to = (float)cue.far, half = width * 0.5f, direction = -1, life = life, calm = true });
                break;
            case ChaseCueKind.SurgeWarning:
                bands.Add(new Band { vertical = true, center = x + width * 0.5f, from = y, to = y + height, half = width * 0.5f, direction = 1, life = life });
                break;
            case ChaseCueKind.DigWarning:
                bands.Add(new Band { vertical = true, center = x, from = y - 1f, to = y + 5f, half = width * 0.5f, direction = 1, life = life });
                break;
            case ChaseCueKind.Rumble:
                spots.Add(new Spot { at = new Vector2(x, y), life = 0.45f });
                break;
            case ChaseCueKind.WallWarning:
                spots.Add(new Spot { at = new Vector2(x, y), life = 0.9f });
                break;
            case ChaseCueKind.GateOpened:
                gates.Add(new RisingGate { area = cue.area, at = clock, duration = GateTime });
                break;
            case ChaseCueKind.IncidentDone:
                if (sim.Course.incidents[cue.index].kind == ChaseIncidentKind.Door) gates.Add(new RisingGate { area = cue.area, at = clock, duration = DoorTime });
                break;
        }
    }

    public void Update(float dt, Rect window)
    {
        clock += dt;
        view = window;
        for (int i = bands.Count - 1; i >= 0; i--)
        {
            Band band = bands[i];
            band.time += dt;
            bands[i] = band;
            if (band.time > band.life) bands.RemoveAt(i);
        }
        for (int i = spots.Count - 1; i >= 0; i--)
        {
            Spot spot = spots[i];
            spot.time += dt;
            spots[i] = spot;
            if (spot.time > spot.life) spots.RemoveAt(i);
        }
        for (int i = gates.Count - 1; i >= 0; i--)
            if (clock - gates[i].at >= gates[i].duration) gates.RemoveAt(i);
        while (hot.Count > 0 && clock - hot.Peek().at >= HotTime) hot.Dequeue();
    }

    private bool Seen(float x, float y, float width, float height) => x < view.xMax && x + width > view.xMin && y < view.yMax && y + height > view.yMin;

    // ------------------------------------------------------------------ 지형 뒤: 구덩이와 톱날

    public void DrawBehind(ChaseMeshBuilder mesh)
    {
        foreach (var pit in sim.Course.pits) DrawPit(mesh, pit);
        for (int i = 0; i < sim.Course.saws.Length; i++)
        {
            ChaseAnchor saw = sim.Course.saws[i];
            float r = (float)saw.radius;
            if (!sim.IsSawBroken(i) && Seen((float)saw.x - r, (float)saw.y - r, r * 2f, r * 2f)) DrawSaw(mesh, new Vector2((float)saw.x, (float)saw.y), r, clock * (i % 2 == 0 ? 10f : -10f));
        }
        foreach (var cell in hot)
        {
            if (!sim.Grid.IsEmpty(cell.x, cell.y)) continue;
            float left = 1f - (clock - cell.at) / HotTime;
            mesh.Box(cell.x, cell.y, 1, 1, new Color32(255, (byte)(62 + 40 * left), 30, (byte)(0.13f * left * 255f)));
        }
    }

    // 떨어지면 잡힌 것과 같은 자리: 위에서 서서히 짙어지는 붉은 어둠. 늘 열려 있는 구덩이 바닥에는 톱날이 돈다.
    private void DrawPit(ChaseMeshBuilder mesh, ChasePit pit)
    {
        float x = (float)pit.x, y = (float)pit.y, width = (float)pit.width, height = (float)pit.height;
        if (!Seen(x, y, width, height + 5f)) return;
        if (pit.ranged)
        {
            double from = sim.Track.Progress(pit.from), to = sim.Track.Progress(pit.to);
            float on = Mathf.Min(1f, (float)System.Math.Min((sim.Progress - from + 3) / 3, (to + 6 - sim.Progress) / 3));
            if (on <= 0f) return;
            float top = y + height + 4.2f, fade = Mathf.Min(7f, top - y);
            Color32 shade = ChaseMeshBuilder.Fade(DestroyerChasePalette.PitShade, 0.66f * on), clear = ChaseMeshBuilder.Fade(DestroyerChasePalette.PitShade, 0f);
            mesh.Gradient(x, top - fade, width, fade, shade, clear);
            if (top - fade > y) mesh.Box(x, y, width, top - fade - y, shade);
            return;
        }
        mesh.Gradient(x, y, width, 5.5f, ChaseMeshBuilder.Fade(DestroyerChasePalette.PitGlow, 0.5f), ChaseMeshBuilder.Fade(DestroyerChasePalette.PitGlow, 0f));
        int n = 0;
        for (float at = x + 1.3f; at < x + width; at += 2.55f, n++)
            if (at > view.xMin - 2f && at < view.xMax + 2f && sim.Grid.Blocks(Mathf.FloorToInt(at), Mathf.FloorToInt(y) - 1))
                DrawSaw(mesh, new Vector2(at, y + 0.55f), 1.45f, clock * (n % 2 == 0 ? 9f : -9f));
    }

    /// <summary>도는 톱날: 어두운 원판과 붉은 톱니 테두리.</summary>
    private void DrawSaw(ChaseMeshBuilder mesh, Vector2 at, float radius, float angle)
    {
        int teeth = Mathf.Min(MaxSawTeeth, Mathf.RoundToInt(9 + radius * 6));
        for (int k = 0; k < teeth; k++)
        {
            float tip = angle + k * Tau / teeth, root = angle + (k + 0.7f) * Tau / teeth;
            corners[k * 2] = at + new Vector2(Mathf.Cos(tip), Mathf.Sin(tip)) * radius;
            corners[k * 2 + 1] = at + new Vector2(Mathf.Cos(root), Mathf.Sin(root)) * (radius * 0.8f);
        }
        mesh.Polygon(at, corners, teeth * 2, DestroyerChasePalette.SawBody);
        mesh.Outline(corners, teeth * 2, 0.055f, DestroyerChasePalette.SawEdge);
        mesh.Arc(at, radius * 0.58f, radius * 0.58f, 0f, Tau, 0.035f, ChaseMeshBuilder.Fade(DestroyerChasePalette.SawEdge, 0.45f), false, 0f, 20);
        for (int k = 0; k < 4; k++)
        {
            float a = angle + k * Mathf.PI * 0.5f;
            mesh.Disc(at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius * 0.42f), radius * 0.07f, DestroyerChaseTheme.Rgb(0x0d0e11), ChaseMeshBuilder.Fill.Dot, false);
        }
        mesh.Disc(at, radius * 0.26f, DestroyerChaseTheme.Rgb(0x3a3f48), ChaseMeshBuilder.Fill.Dot, false);
        mesh.Disc(at, radius * 0.1f, DestroyerChasePalette.SawEdge, ChaseMeshBuilder.Fill.Dot, false);
    }

    // ------------------------------------------------------------------ 지형 앞: 떨어지고 무너지는 것

    public void DrawMoving(ChaseMeshBuilder mesh)
    {
        DrawPlug(mesh);
        DrawCrumbles(mesh);
        DrawIncidents(mesh);
        foreach (var gate in gates) DrawGate(mesh, gate);
        foreach (var rock in sim.Rocks)
            if (rock.IsPiece) DrawPiece(mesh, rock);
            else DrawRock(mesh, rock);
    }

    // 부서지고 남은 조각: 그 칸의 모습 그대로 살짝 기울며 떨어진다.
    private void DrawPiece(ChaseMeshBuilder mesh, ChaseFallingRock rock)
    {
        if (!Seen((float)rock.x, (float)rock.y, 1f, 1f)) return;
        bool platform = ChaseCell.Kind(rock.code) == ChaseCellKind.Platform;
        ChaseCellSkin skin = ChaseCell.Skin(rock.code);
        float fallen = (float)(rock.startY - rock.y), angle = (DestroyerChaseTerrain.Hash((float)rock.x, (float)rock.startY) - 0.5f) * Mathf.Min(1.4f, fallen * 0.32f), height = platform ? 0.2f : 1f;
        Color32 edge = skin == ChaseCellSkin.Plank ? DestroyerChasePalette.PlankEdge : skin == ChaseCellSkin.Glass ? DestroyerChasePalette.GlassEdge : ThemeAt((float)rock.startY).line;
        var at = new Vector2((float)rock.x + 0.5f, (float)rock.y + (platform ? 1f - height * 0.5f : 0.5f));
        mesh.Tile(at, 1f, height, angle, edge);
        mesh.Tile(at, 1f - 0.1f, height - 0.1f, angle, skin == ChaseCellSkin.Glass ? DestroyerChasePalette.GlassFill : DestroyerChasePalette.Object);
    }

    // 천장 바위: 예고 동안 붉은 테두리로 흔들리고, 떨어질 자리의 띠와 빛기둥이 차오른다.
    private void DrawRock(ChaseMeshBuilder mesh, ChaseFallingRock rock)
    {
        float x = (float)rock.x, y = (float)rock.y, ground = (float)rock.ground;
        if (!Seen(x, ground, rock.width, y + rock.height - ground)) return;
        bool warning = rock.IsWarning;
        float fill = warning ? (float)(rock.time / rock.delay) : 1f, shake = warning ? 0.05f * (0.4f + fill) : 0f, middle = x + rock.width * 0.5f;
        // 화면 밖 높은 데서 떨어질 때는 떨어질 길을 옅게 보여 준다.
        if (y - ground > TallDrop) mesh.Line(new Vector2(middle, ground), new Vector2(middle, y), rock.width, new Color32(255, 60, 40, (byte)(30 * fill)), false, ChaseMeshBuilder.Fill.Band);
        mesh.Gradient(x, ground, rock.width, 1.5f, new Color32(255, 60, 40, (byte)(66 * fill)), new Color32(255, 60, 40, 0));
        mesh.Box(middle - rock.width * 0.5f * fill, ground, rock.width * fill, 0.07f, new Color32(255, 70, 48, (byte)((0.35f + 0.5f * fill) * 255f)));

        x += Mathf.Sin(clock * 67f + x) * shake;
        y += Mathf.Abs(Mathf.Sin(clock * 53f)) * shake;
        Color32 edge = warning ? new Color32(255, 96, 64, (byte)((0.55f + 0.4f * Mathf.Sin(clock * 30f)) * 255f)) : DestroyerChasePalette.RubbleEdge;
        var center = new Vector2(x + rock.width * 0.5f, y + rock.height * 0.5f);
        int count = rock.pile ? 4 : RockCorners;
        for (int k = 0; k < count; k++)
        {
            float cos, sin, reach = 0.5f;
            if (rock.pile)
            {
                cos = k == 0 || k == 3 ? -1f : 1f;
                sin = k < 2 ? -1f : 1f;
            }
            else
            {
                // 모난 덩어리: 네모와 원 사이의 둘레를 조금씩 깎는다.
                float seed = (float)rock.x, a = (k + DestroyerChaseTerrain.Hash(k, seed * 7f) * 0.5f) / RockCorners * Tau;
                cos = Mathf.Cos(a);
                sin = Mathf.Sin(a);
                reach *= Mathf.Pow(cos * cos * cos * cos + sin * sin * sin * sin, -0.25f) * (0.88f + 0.14f * DestroyerChaseTerrain.Hash(k * 3, seed * 5f));
            }
            corners[k] = center + new Vector2(cos * rock.width, sin * rock.height) * reach;
        }
        mesh.Polygon(center, corners, count, DestroyerChasePalette.Rubble);
        mesh.Outline(corners, count, warning ? 0.08f : 0.06f, edge);
    }

    private void DrawGate(ChaseMeshBuilder mesh, in RisingGate gate)
    {
        float t = Mathf.Clamp01((clock - gate.at) / gate.duration), height = gate.area.height * (1f - t * t), bottom = gate.area.Top - height;
        Color32 line = ThemeAt(gate.area.y).line;
        mesh.Box(gate.area.x, bottom, gate.area.width, height, DestroyerChasePalette.Shutter);
        for (float y = gate.area.Top - 0.5f; y > bottom; y -= 1f) mesh.Box(gate.area.x, y, gate.area.width, 0.1f, ChaseMeshBuilder.Fade(line, 0.22f));
        mesh.Box(gate.area.x, bottom, gate.area.width, 0.08f, line);
    }

    // 밟아서 무너지기 시작한 바닥: 금이 번지며 떨린다.
    private void DrawCrumbles(ChaseMeshBuilder mesh)
    {
        for (int i = 0; i < sim.Course.crumbles.Length; i++)
        {
            double timer = sim.CrumbleTimer(i);
            if (!(timer > 0)) continue;
            ChaseCrumble crumble = sim.Course.crumbles[i];
            if (!Seen(crumble.area.x, crumble.area.y, crumble.area.width, crumble.area.height)) continue;
            float w = 1f - (float)(timer / crumble.delay);
            Color32 color = ChaseMeshBuilder.Fade(new Color32(255, 170, 100, 255), 0.4f + 0.5f * w);
            float shake = Mathf.Sin(clock * 70f + i) * 0.035f;
            for (int x = crumble.area.x; x < crumble.area.Right; x++)
            {
                mesh.Box(x + shake, crumble.area.Top - 0.07f, 1f, 0.07f, color);
                for (int n = 0; n < 2 + Mathf.RoundToInt(w * 4f); n++)
                {
                    var from = new Vector2(x + shake + 0.2f + 0.6f * DestroyerChaseTerrain.Hash(x, n), crumble.area.Top - 0.15f - 0.5f * DestroyerChaseTerrain.Hash(crumble.area.y, n));
                    var to = from + new Vector2((DestroyerChaseTerrain.Hash(n, x) - 0.5f) * 0.9f, -(DestroyerChaseTerrain.Hash(n, crumble.area.y + 3) - 0.3f) * 0.7f);
                    mesh.Line(from, to, 0.04f, color, false);
                }
            }
        }
    }

    // 곧 막히거나 꺼질 자리
    private void DrawIncidents(ChaseMeshBuilder mesh)
    {
        for (int i = 0; i < sim.Course.incidents.Length; i++)
        {
            ChaseIncident incident = sim.Course.incidents[i];
            if (!(sim.IncidentTimer(i) > 0) || incident.kind == ChaseIncidentKind.Door) continue;
            Color32 color = ChaseMeshBuilder.Fade(new Color32(255, 120, 70, 255), 0.35f + 0.5f * (0.5f + 0.5f * Mathf.Sin(clock * 26f)));
            Vector2 a = new(incident.area.x, incident.area.y), b = new(incident.area.Right, incident.area.y), c = new(incident.area.Right, incident.area.Top), d = new(incident.area.x, incident.area.Top);
            mesh.Dashes(a, b, 0.05f, 0.4f, 0.25f, 0f, color, false);
            mesh.Dashes(b, c, 0.05f, 0.4f, 0.25f, 0f, color, false);
            mesh.Dashes(c, d, 0.05f, 0.4f, 0.25f, 0f, color, false);
            mesh.Dashes(d, a, 0.05f, 0.4f, 0.25f, 0f, color, false);
        }
    }

    // 지금 구간에서 곧 무너질 천장: 달아오른 금
    private void DrawPlug(ChaseMeshBuilder mesh)
    {
        if (sim.Sequence == null || sim.Sequence.Index < 0 || sim.SequenceData(sim.Sequence.Index) is not ChaseCutoffData data) return;
        ChasePlug plug = sim.Course.FindPlug(data.plug);
        if (plug == null) return;
        Color32 color = ChaseMeshBuilder.Fade(new Color32(255, 150, 80, 255), 0.4f + 0.45f * (0.5f + 0.5f * Mathf.Sin(clock * 18f)));
        for (int y = plug.area.y; y < plug.area.Top; y++)
            for (int x = plug.area.x; x < plug.area.Right; x++)
                if (sim.Grid.Blocks(x, y) && Seen(x, y, 1f, 1f)) DestroyerChaseTerrain.Cracks(mesh, x, y, color);
    }

    // ------------------------------------------------------------------ 맨 앞: 뚫고 지나갈 자리의 예고

    public void DrawWarnings(ChaseMeshBuilder mesh)
    {
        if (sim.Sequence != null)
            foreach (var breach in sim.Sequence.Breaches)
                if (breach.state == ChaseBreach.State.Warned)
                    DrawBand(mesh, new Band
                    {
                        vertical = breach.axis == ChaseAxis.Horizontal, center = (float)breach.position, from = (float)breach.near, to = (float)breach.far, half = BreachHalf, direction = breach.direction,
                        time = (float)(sim.Time - breach.warnedAt), life = BreachLead,
                    });
        foreach (var band in bands) DrawBand(mesh, band);
        foreach (var spot in spots)
        {
            float a = Mathf.Clamp01(1f - spot.time / spot.life), b = 0.5f + 0.5f * Mathf.Sin(clock * 30f);
            mesh.Disc(spot.at, 2.6f, ChaseMeshBuilder.Fade(new Color32(255, 70, 40, 255), 0.45f * a * (0.5f + 0.5f * b)), ChaseMeshBuilder.Fill.Glow, true);
        }
    }

    private void DrawBand(ChaseMeshBuilder mesh, in Band band)
    {
        float t = Mathf.Clamp01(band.time / band.life), blink = 0.55f + 0.45f * Mathf.Sin(clock * Mathf.Lerp(12f, 34f, t)), span = band.to - band.from;
        Vector2 along = band.vertical ? Vector2.up : Vector2.right, across = band.vertical ? Vector2.right : Vector2.up;
        Vector2 low = across * band.center + along * band.from, high = across * band.center + along * band.to;
        mesh.Line(low, high, band.half * 2f, ChaseMeshBuilder.Fade(new Color32(255, 40, 30, 255), (0.12f + 0.22f * t) * (0.6f + 0.4f * blink)), false, ChaseMeshBuilder.Fill.Band);
        Color32 rail = ChaseMeshBuilder.Fade(new Color32(255, 80, 60, 255), 0.5f + 0.5f * blink);
        Vector2 edge = across * (band.half * 0.9f);
        mesh.Line(low - edge, high - edge, 0.06f, rail, false);
        mesh.Line(low + edge, high + edge, 0.06f, rail, false);

        int count = Mathf.Max(3, Mathf.RoundToInt(span / 5f));
        float angle = band.vertical ? band.direction * Mathf.PI * 0.5f : band.direction > 0 ? 0f : Mathf.PI, flow = count > 3 ? 1.1f : 2.2f;
        for (int k = 0; k < count; k++)
        {
            float f = Mathf.Repeat(clock * flow + k / (float)count, 1f);
            mesh.Chevron(Vector2.Lerp(band.direction > 0 ? low : high, band.direction > 0 ? high : low, f), angle, 1f, ChaseMeshBuilder.Fade(new Color32(255, 106, 80, 255), 0.75f * Mathf.Sin(f * Mathf.PI)));
        }
        if (band.calm) return;
        // 뚫고 들어올 쪽의 벽에 금이 번진다.
        Color32 crack = ChaseMeshBuilder.Fade(new Color32(255, (byte)(150 + 60 * blink), 110, 255), 0.4f + 0.6f * t);
        Vector2 entry = band.direction > 0 ? low : high, into = along * -band.direction;
        for (int k = 0; k < 7; k++)
        {
            float u = (DestroyerChaseTerrain.Hash(k, Mathf.Floor(band.center)) - 0.5f) * 3.6f, length = (0.5f + DestroyerChaseTerrain.Hash(k, 4)) * 1.3f * t;
            Vector2 a = entry + across * u, b = a + across * 0.2f + into * (length * 0.5f), c = a - across * 0.1f + into * length;
            mesh.Line(a, b, 0.05f, crack, false);
            mesh.Line(b, c, 0.05f, crack, false);
        }
    }
}
