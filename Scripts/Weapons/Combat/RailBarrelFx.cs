using UnityEngine;
using static UnityEngine.Mathf;
using static RailFxKit;
using Tint = RailFxCanvas.Tint;

// 레일건 총열에 붙는 실사풍 덧그림(2026-12-20 사용자 확정안). 사격실 시안(tools/Art/RailgunPreview/styles/real.js) gunDetail의 총 좌표 부분:
// 달아오른 레일의 백열 하이라이트, 레일 사이 열 아지랑이, 사격 직후의 작은 아크. 기존 발열 표시(RailgunBarrelVisual의 덧그림) 위에 더한다.
// - 레일건 모형의 자식이라 총의 위치·회전·반동·좌우 반전·화면 보간을 그대로 따라간다(가운데 층에 그려진다 — 총 위, 사격 섬광·불꽃 아래). 좌표는 모형 좌표(칸, +x = 총구, 시안처럼 +y = 총열 아래쪽).
// - 시안에서는 공격 인스턴스가 살아 있는 동안(약 3초)만 그려진다. 여기서는 마지막 공격 뒤 Linger 동안 그리고 끝에서 옅어진다.
// - 총에서 떨어져 월드에 남는 것(과열 방울·배기 증기)은 RailShotFx가 맡는다.
// - 파괴 광선(시안 gunDetail의 광선 부분): 광선이 꺼지기 시작하면 과열 게이지와 무관하게 총열에 잔열이 남아 0.9초에 걸쳐 식고, 0.3초 동안 작은 아크가 인다
//   (BeamEnded — RailBeamFx가 알린다). 배기 증기는 RailBeamFx가 맡는다.
internal sealed class RailBarrelFx
{
    private const float GunScale = 1.3f;                  // 레일건 모형 배율(Player.prefab RailgunModel)
    private const float Linger = 3.08f, LingerFade = .4f;  // 마지막 공격 뒤 그리는 시간과 끝의 옅어짐(초)
    private const float Trigger = 120f;                   // 시안의 사격 시각(ms) — 깜박임 무늬의 위상을 시안과 맞춘다
    private const float BeamStop = 3500f;                 // 시안에서 파괴 광선이 꺼지는 시각(ms, 준비 0.5초 + 광선 3초)
    private const float BeamHeat = .85f, BeamCool = 900f, BeamArc = 300f;   // 광선 잔열(세기 · 식는 시간 ms)과 아크가 이는 시간(ms)
    private const float D = 1f, L = 1f, Z = 1f;

    private readonly RailFxCanvas canvas;
    private float lastAttack = float.NegativeInfinity;   // 마지막 공격 시각(Time.time — 히트스톱 때 함께 멈춘다)
    private bool basic, over, beam;
    private float beamEnd = float.NegativeInfinity;      // 파괴 광선이 꺼지기 시작한 시각

    internal RailBarrelFx(Transform gun, Material material)
    {
        canvas = new RailFxCanvas(gun, "RailBarrelFx", material, RailFxStage.Layer.Mid);
        canvas.Transform.localScale = new Vector3(1f / GunScale, 1f / GunScale, 1f);
    }

    internal void Dispose()
    {
        canvas.Dispose();
        if (canvas.Transform != null) Object.Destroy(canvas.Transform.gameObject);
    }

    internal void Hide() => canvas.Hide();

    /// <summary>기본 사격을 쏜 순간. overheated = 이 사격으로 과열 잠금이 걸렸다(레일 끝이 백열로 남고 아크가 길게 인다).</summary>
    internal void Shot(bool overheated)
    {
        lastAttack = Time.time;
        basic = true;
        over = overheated;
        beam = false;
    }

    /// <summary>기술(자동추적 발사·파괴 광선)을 쓴 순간: 발열 하이라이트를 잇되 사격 직후의 아크는 없다.</summary>
    internal void Touch()
    {
        lastAttack = Time.time;
        basic = false;
        over = false;
        beam = false;
    }

    /// <summary>파괴 광선이 꺼지기 시작한 순간: 총열에 잔열이 남고 잠깐 작은 아크가 인다.</summary>
    internal void BeamEnded()
    {
        lastAttack = beamEnd = Time.time;
        basic = false;
        over = false;
        beam = true;
    }

    /// <summary>heat = 지금 과열 게이지(잠금 중 1). 총이 보이지 않으면 visible = false.</summary>
    internal void Draw(float heat, bool visible)
    {
        float since = Time.time - lastAttack;
        if (!visible || since >= Linger)
        {
            canvas.Hide();
            return;
        }
        float ms = (beam ? BeamStop : Trigger) + since * 1000f, age = since * 1000f;
        float leave = 1f - Smooth(Linger - LingerFade, Linger, since);
        // 파괴 광선의 잔열: 게이지가 낮아도 꺼진 직후에는 달아올라 있다
        float after = (Time.time - beamEnd) * 1000f;
        if (after >= 0f && after < BeamCool * 4f) heat = Max(heat, BeamHeat * Exp(-after / BeamCool));
        var c = canvas;
        c.Begin();
        c.RoundCap = true;
        if (heat > .05f)
        {
            float back = 1.76f - 1.32f * heat;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                c.Line(back + .15f, .152f * sign, 1.74f, .152f * sign, .012f, HOT, .42f * heat * L * leave);
                c.Dot(Tint.Hot, 1.72f, .15f * sign, .07f + .09f * heat, .045f, heat * .6f * L * leave);
                // 과열: 레일 끝이 백열로 남는다
                if (over) c.Dot(Tint.Hot, 1.75f, .15f * sign, .13f, .075f, .5f * L * leave);
            }
            c.Dot(Tint.Warm, 1.25f, 0f, .55f * heat + .2f, .2f, heat * .18f * L * leave);
            // 레일 사이 열 아지랑이
            float shimmer = Z * heat * (basic ? 1f : .6f) * (over ? 1.6f : 1f) * leave;
            for (int j = 0; j < 2; j++)
                c.Haze(.45f, 1.5f, (j - .5f) * .07f, .018f, 7f + j * 3f, ms * .018f + j * 2.4f, .28f * shimmer * D, 0xffe2c0, .01f);
        }
        // 작은 아크: 사격 직후, 과열이면 520ms 동안 거의 매 순간 두 줄씩
        float arcLife = basic ? (over ? 520f : 260f) : beam ? BeamArc : 0f;
        if (arcLife > 0f && age < arcLife)
        {
            float bucket = Floor(ms / 22f), p = Exp(-age / (arcLife * .45f)), chance = over ? Max(.6f, p) : p;
            for (int j = 0; j < 2; j++)
            {
                if (H(bucket, j, 7) > chance * .9f) continue;
                float x = .55f + 1.05f * H(bucket, j, 1), dx = (H(bucket, j, 2) - .5f) * .25f;
                c.Arc(x, -.12f, x + dx, .12f, bucket * 7f + j, Max(p, over ? .55f : 0f) * .85f * L * D, .012f);
            }
        }
        c.End();
    }
}
