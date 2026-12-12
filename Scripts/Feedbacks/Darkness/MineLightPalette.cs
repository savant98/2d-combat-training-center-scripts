using UnityEngine;

// 폐광·구 로비 어둠 광원 값 모음(2026-12-11 어둠 개편 — 폐광 3차 누락 보완).
// 3차 1차 클릭 결정 'P2 약하게(ambient 0·주황 광원)'와 승인 시안(장면 어둠판·구 로비 5차)의 빛 모델 값을 그대로 옮겼다.
// 시안 색은 선형 값이라 FromLinear로 sRGB 인스펙터 색으로 바꿔 둔다(DarknessPass가 다시 선형으로 넘긴다).
// - 부드러움 = 1 − 가운데 평탄 비율(시안의 p), 꼬리 = 시안의 F, 원뿔 각은 DarknessLight와 같은 전체 각(시안의 반각 × 2).
// - 생성 도구(MineCartPropSetup·MinePropVariantSetup·MineCartTransitSetup·MineBackdropSetup·OldLobbyLayoutSetup·MineDarknessLightSetup)가
//   광원을 만들거나 고칠 때 이 값을 쓰고, 검사도 이 값과 비교한다.
public static class MineLightPalette
{
    public struct Preset
    {
        public string name;
        public Color core, edge;
        public float radius, softness, tail, intensity;
        // 원뿔 전체 각(도). 0이면 원형
        public float innerAngle, outerAngle;

        public bool IsCone => outerAngle > 0f;
    }

    public static Color FromLinear(float r, float g, float b) =>
        new(Mathf.LinearToGammaSpace(r), Mathf.LinearToGammaSpace(g), Mathf.LinearToGammaSpace(b), 1f);

    // 시안 색(선형): 고정 전등 2700K → 1900K, 광차 전조등 주황 흰빛, 차체 빛, 구 로비 비상 주황등, 불꽃, 대기 붉은 점, 홀로그램 붉은빛
    public static readonly Color LampCore = FromLinear(1f, .724f, .593f), LampEdge = FromLinear(1f, .346f, .150f);
    public static readonly Color HeadlightCore = FromLinear(1f, .86f, .70f), HeadlightEdge = FromLinear(1f, .55f, .30f);
    public static readonly Color CartBodyCore = FromLinear(1f, .78f, .64f), CartBodyEdge = FromLinear(1f, .48f, .26f);
    public static readonly Color EmergencyCore = FromLinear(1f, .70f, .52f), EmergencyEdge = FromLinear(1f, .33f, .12f);
    public static readonly Color SparkCore = FromLinear(1f, .88f, .66f), SparkEdge = FromLinear(1f, .6f, .3f);
    public static readonly Color StandbyCore = FromLinear(1f, .32f, .24f), StandbyEdge = FromLinear(1f, .25f, .18f);
    public static readonly Color HologramCore = FromLinear(1f, .25f, .22f), HologramEdge = FromLinear(1f, .18f, .15f);

    // 승인 시안 값 ─ 폐광
    public static readonly Preset Lamp = new() { name = "켠 전등", core = LampCore, edge = LampEdge, radius = 13f, softness = .6f, tail = 2f, intensity = 1.35f };
    public static readonly Preset LampStandby = new() { name = "꺼진 전등 대기 점", core = StandbyCore, edge = StandbyEdge, radius = 1.5f, softness = .9f, tail = 3f, intensity = .3f };
    public static readonly Preset Headlight = new() { name = "광차 전조등", core = HeadlightCore, edge = HeadlightEdge, radius = 16f, softness = .85f, tail = 2f, intensity = 1.15f, innerAngle = 44f, outerAngle = 68f };
    public static readonly Preset CartBody = new() { name = "광차 차체 빛", core = CartBodyCore, edge = CartBodyEdge, radius = 4.5f, softness = .7f, tail = 3f, intensity = .8f };
    // 판단값(시안에 없던 기존 광원 — 색만 주황 계열로, 반경은 그대로): 조명탄 = 불꽃 색, 시설·크레인 고리 = 비상 주황
    public static readonly Preset Flare = new() { name = "조명탄", core = SparkCore, edge = SparkEdge, radius = 7f, softness = .8f, tail = 2f, intensity = .9f };
    public static readonly Preset Dock = new() { name = "도크·적재 호퍼", core = EmergencyCore, edge = EmergencyEdge, radius = 5f, softness = .85f, tail = 2.5f, intensity = .9f };
    public static readonly Preset Terminal = new() { name = "하역 단말기", core = EmergencyCore, edge = EmergencyEdge, radius = 6f, softness = .85f, tail = 2.5f, intensity = .9f };
    public static readonly Preset CraneHook = new() { name = "크레인 고리", core = EmergencyCore, edge = EmergencyEdge, radius = 3.5f, softness = .85f, tail = 2.5f, intensity = .7f };

    // 승인 시안 값 ─ 구 로비(5차 어둠판 실시간 광원)
    public static readonly Preset OldLobbyEmergency = new() { name = "비상 주황등", core = EmergencyCore, edge = EmergencyEdge, radius = 6.5f, softness = .7f, tail = 2.5f, intensity = 1f };
    public static readonly Preset OldLobbyWorkLamp = new() { name = "매달린 작업등", core = LampCore, edge = LampEdge, radius = 7.5f, softness = .7f, tail = 2.5f, intensity = 1.1f };
    public static readonly Preset OldLobbyPortal = new() { name = "갱도 입구 비상등", core = EmergencyCore, edge = EmergencyEdge, radius = 7f, softness = .7f, tail = 2.5f, intensity = 1.1f };
    public static readonly Preset OldLobbyTunnelDeep = new() { name = "갱도 안 등", core = EmergencyCore, edge = EmergencyEdge, radius = 3f, softness = .8f, tail = 3f, intensity = .6f };
    public static readonly Preset OldLobbyWestDoor = new() { name = "서쪽 문틀 비상등", core = EmergencyCore, edge = EmergencyEdge, radius = 4.5f, softness = .7f, tail = 2.5f, intensity = .8f };
    public static readonly Preset StationSpark = new() { name = "끊긴 전선 불꽃", core = SparkCore, edge = SparkEdge, radius = 1.6f, softness = .9f, tail = 3f, intensity = .5f };
    public static readonly Preset HologramRed = new() { name = "홀로그램 표적 붉은빛", core = HologramCore, edge = HologramEdge, radius = 3f, softness = .9f, tail = 3f, intensity = .3f };

    /// <summary>광원에 값을 넣는다(모양·반경·부드러움·꼬리·세기·색, 원뿔이면 각). 켜짐·깜박임은 건드리지 않는다.</summary>
    public static void Apply(DarknessLight light, Preset preset, bool keepRadius = false, bool keepIntensity = false)
    {
        if (light == null)
            return;

        if (preset.IsCone)
        {
            light.Shape = DarknessLight.LightShape.Cone;
            light.SetAngles(preset.innerAngle, preset.outerAngle);
        }
        else
            light.Shape = DarknessLight.LightShape.Circle;

        if (!keepRadius)
            light.Radius = preset.radius;
        if (!keepIntensity)
            light.Intensity = preset.intensity;
        light.Softness = preset.softness;
        light.Tail = preset.tail;
        light.Color = preset.core;
        light.EdgeColor = preset.edge;
    }

    /// <summary>광원 값이 묶음과 같은지(검사용). 다르면 다른 점을 적는다.</summary>
    public static bool Matches(DarknessLight light, Preset preset, out string difference, bool ignoreRadius = false, bool ignoreIntensity = false)
    {
        difference = null;
        if (light == null)
        {
            difference = "광원 없음";
            return false;
        }

        var problems = new System.Collections.Generic.List<string>();
        if (preset.IsCone != (light.Shape == DarknessLight.LightShape.Cone)) problems.Add($"모양 {light.Shape}");
        if (preset.IsCone && (!Near(light.InnerAngle, preset.innerAngle) || !Near(light.OuterAngle, preset.outerAngle)))
            problems.Add($"각 {light.InnerAngle}/{light.OuterAngle}° ≠ {preset.innerAngle}/{preset.outerAngle}°");
        if (!ignoreRadius && !Near(light.Radius, preset.radius)) problems.Add($"반경 {light.Radius} ≠ {preset.radius}");
        if (!ignoreIntensity && !Near(light.Intensity, preset.intensity)) problems.Add($"세기 {light.Intensity} ≠ {preset.intensity}");
        if (!Near(light.Softness, preset.softness)) problems.Add($"부드러움 {light.Softness} ≠ {preset.softness}");
        if (!Near(light.Tail, preset.tail)) problems.Add($"꼬리 {light.Tail} ≠ {preset.tail}");
        if (!Near(light.Color, preset.core) || !Near(light.EdgeColor, preset.edge)) problems.Add("색이 다름");
        if (problems.Count == 0)
            return true;

        difference = string.Join(", ", problems);
        return false;
    }

    private static bool Near(float a, float b) => Mathf.Abs(a - b) < 1e-3f;

    private static bool Near(Color a, Color b) => Mathf.Abs(a.r - b.r) < 2e-3f && Mathf.Abs(a.g - b.g) < 2e-3f && Mathf.Abs(a.b - b.b) < 2e-3f;
}
