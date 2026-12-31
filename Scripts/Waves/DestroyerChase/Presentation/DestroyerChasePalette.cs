using UnityEngine;

/// <summary>층마다 다른 색(sRGB). 지형은 아직 검은 더미 블록이라, 층은 테두리와 배경의 옅은 색조로만 나눈다.</summary>
public readonly struct DestroyerChaseTheme
{
    /// <summary>지형 테두리, 길 표시, 먼지, 층 이름.</summary>
    public readonly Color32 line, arrow, dust, label;
    /// <summary>배경 판.</summary>
    public readonly Color32 backdrop;

    public DestroyerChaseTheme(uint line, uint arrow, uint dust, uint label, uint backdrop)
    {
        this.line = Rgb(line);
        this.arrow = Rgb(arrow);
        this.dust = Rgb(dust);
        this.label = Rgb(label);
        this.backdrop = Rgb(backdrop);
    }

    public static Color32 Rgb(uint hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);
}

public static class DestroyerChasePalette
{
    /// <summary>검은 더미 블록. 배경보다 늘 어둡다.</summary>
    public static readonly Color32 Block = DestroyerChaseTheme.Rgb(0x07080b);
    /// <summary>상자·기둥·기계처럼 지형과 나눠 보여야 하는 덩어리.</summary>
    public static readonly Color32 Object = DestroyerChaseTheme.Rgb(0x11141a);
    public static readonly Color32 Rubble = DestroyerChaseTheme.Rgb(0x15110f);
    /// <summary>보스가 뚫고 지나간 굴 안쪽.</summary>
    public static readonly Color32 Hollow = DestroyerChaseTheme.Rgb(0x0b0a0b);
    public static readonly Color32 RubbleEdge = new Color32(150, 132, 116, 200);
    /// <summary>방금 뜯긴 자리의 테두리.</summary>
    public static readonly Color32 TornEdge = new Color32(128, 112, 98, 185);
    public static readonly Color32 PlankEdge = DestroyerChaseTheme.Rgb(0xc9a06a);
    public static readonly Color32 GlassFill = new Color32(20, 34, 44, 170);
    public static readonly Color32 GlassEdge = DestroyerChaseTheme.Rgb(0xd6f4ff);
    /// <summary>벽 속에 박힌 철골(벽이 무너지면 드러나 딛고 오른다)과 레버로 여는 셔터.</summary>
    public static readonly Color32 Steel = DestroyerChaseTheme.Rgb(0x20262e);
    public static readonly Color32 SteelEdge = DestroyerChaseTheme.Rgb(0x8e9aa9);
    public static readonly Color32 Shutter = DestroyerChaseTheme.Rgb(0x181d25);
    public static readonly Color32 CrackLine = new Color32(255, 190, 140, 90);
    /// <summary>톱날의 붉은 톱니와 떨어지면 끝인 구덩이 밑의 붉은 어둠.</summary>
    public static readonly Color32 SawEdge = DestroyerChaseTheme.Rgb(0xff4334);
    public static readonly Color32 SawBody = DestroyerChaseTheme.Rgb(0x17191e);
    public static readonly Color32 PitGlow = DestroyerChaseTheme.Rgb(0xbe180e);
    public static readonly Color32 PitShade = DestroyerChaseTheme.Rgb(0x3a0604);
    /// <summary>쓸 수 있는 장치의 파랑과, 이미 쓴 장치의 밝은 하늘색.</summary>
    public static readonly Color32 Device = DestroyerChaseTheme.Rgb(0x5fb8ff);
    public static readonly Color32 DeviceUsed = DestroyerChaseTheme.Rgb(0xd8fbff);

    private static readonly DestroyerChaseTheme Default = new DestroyerChaseTheme(0xccd9e6, 0xffe9a8, 0x7a808a, 0xffffff, 0x1c2026);

    public static DestroyerChaseTheme Theme(string zone) => zone switch
    {
        "scrap" => new DestroyerChaseTheme(0xcfd8e2, 0xff9d5c, 0x847a70, 0xffb98a, 0x241d19),
        "mine" => new DestroyerChaseTheme(0xa39480, 0xff9f6c, 0x7e6c56, 0xff9f6c, 0x211a13),
        "lobby" => new DestroyerChaseTheme(0x74c9cf, 0x68ff86, 0x6e8288, 0x68ff86, 0x16252a),
        "combat" => new DestroyerChaseTheme(0xccd9e6, 0xcfe0f2, 0x7a808a, 0xccd9e6, 0x1c222d),
        "lab" => new DestroyerChaseTheme(0xe6f2ff, 0x5fb8ff, 0x8c8e94, 0x7cc4ff, 0x25282e),
        "summit" => new DestroyerChaseTheme(0x66e6fa, 0x66e6fa, 0xacacb0, 0x66e6fa, 0x272733),
        "roof" => new DestroyerChaseTheme(0xa9b4c2, 0xffe9a8, 0x787c86, 0xffe9a8, 0x0b1026),
        _ => Default,
    };
}
