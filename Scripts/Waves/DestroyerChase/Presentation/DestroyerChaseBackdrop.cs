using UnityEngine;

/// <summary>
/// 추격전의 임시 배경. 층마다 옅은 색조의 판과 줄만 두어 검은 지형이 또렷하고 빠르기가 느껴지게 하고, 옥상 위는 밤하늘로 둔다.
/// </summary>
public sealed class DestroyerChaseBackdrop : MonoBehaviour
{
    private const float Margin = 14f, SkyTop = 40f;

    private ChaseMeshBuilder panels, sky;

    public void Configure(DestroyerChaseCourse course, Material material)
    {
        var bounds = new Bounds(new Vector3(course.width * 0.5f, course.height * 0.5f), new Vector3(course.width + Margin * 4, course.height + Margin * 4, 1));
        int roof = course.roof;
        panels = new ChaseMeshBuilder("ChaseBackdrop", bounds, 512);
        for (int i = 0; i < course.zones.Length; i++)
        {
            float bottom = i == 0 ? -Margin : course.zones[i].bottom, top = i + 1 < course.zones.Length ? course.zones[i + 1].bottom : roof;
            if (bottom >= roof) break;
            Panel(DestroyerChasePalette.Theme(course.zones[i].id), i, bottom, Mathf.Min(top, roof), course.width);
        }
        panels.Upload();
        panels.CreateRenderer("Panels", transform, material, 0, DestroyerChaseSorting.Backdrop);

        sky = new ChaseMeshBuilder("ChaseSky", bounds, 512);
        Sky(roof, course.width);
        sky.Upload();
        sky.CreateRenderer("Sky", transform, material, 0, DestroyerChaseSorting.Sky);
    }

    private void OnDestroy()
    {
        panels?.Dispose();
        sky?.Dispose();
    }

    private void Panel(DestroyerChaseTheme theme, int zone, float bottom, float top, float width)
    {
        Color32 back = theme.backdrop;
        panels.Block(-Margin, bottom, width + Margin * 2, top - bottom, back, 4);
        // 멀리 선 기둥과 들보: 달릴 때 빠르기를 느끼게 하는 최소한의 결
        for (int i = 0; i < 9; i++)
        {
            float x = -6 + i * 11 + DestroyerChaseTerrain.Hash(i, zone) * 5, w = 1.2f + DestroyerChaseTerrain.Hash(zone, i) * 1.6f;
            panels.Box(x, bottom, w, top - bottom, Shade(back, 0.78f));
            panels.Box(x, bottom, 0.06f, top - bottom, ChaseMeshBuilder.Fade(theme.line, 0.10f));
        }
        for (float y = bottom + 9; y < top - 2; y += 13)
        {
            panels.Box(-Margin, y, width + Margin * 2, 0.7f, Shade(back, 0.84f));
            panels.Box(-Margin, y + 0.64f, width + Margin * 2, 0.06f, ChaseMeshBuilder.Fade(theme.line, 0.08f));
        }
        // 층이 바뀌는 자리는 이어지는 띠로 나눈다.
        panels.Box(-Margin, top - 0.5f, width + Margin * 2, 0.5f, Shade(back, 0.6f));
    }

    private static Color32 Shade(Color32 c, float k) => new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), 255);

    private void Sky(float roof, float width)
    {
        Color32 low = DestroyerChaseTheme.Rgb(0x1a2040), high = DestroyerChaseTheme.Rgb(0x05060f);
        float left = -Margin * 2, span = width + Margin * 4;
        sky.Gradient(left, roof, span, 24, low, high);
        sky.Box(left, roof + 24, span, SkyTop, high);
        for (int i = 0; i < 130; i++)
        {
            float x = left + DestroyerChaseTerrain.Hash(i, 1) * span, y = roof + 5 + DestroyerChaseTerrain.Hash(i, 2) * 30, s = 0.04f + 0.07f * DestroyerChaseTerrain.Hash(i, 3);
            sky.Box(x, y, s, s, new Color32(214, 224, 255, (byte)(90 + 150 * DestroyerChaseTerrain.Hash(i, 4))));
        }
        // 멀리 보이는 건물 윤곽
        float at = left;
        for (int i = 0; at < left + span; i++)
        {
            float w = 3 + DestroyerChaseTerrain.Hash(i, 11) * 5, h = 1.5f + DestroyerChaseTerrain.Hash(i, 12) * 5;
            sky.Box(at, roof, w, h, DestroyerChaseTheme.Rgb(0x0b0e1c));
            for (int k = 0; k < 5; k++)
                if (DestroyerChaseTerrain.Hash(i * 5 + k, 13) > 0.55f)
                    sky.Box(at + 0.4f + DestroyerChaseTerrain.Hash(i, k + 14) * (w - 0.9f), roof + 0.4f + DestroyerChaseTerrain.Hash(k, i + 15) * (h - 0.8f), 0.16f, 0.2f, new Color32(255, 206, 140, 130));
            at += w + 0.3f;
        }
    }
}
