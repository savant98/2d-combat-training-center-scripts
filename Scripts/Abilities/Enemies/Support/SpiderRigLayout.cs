using System;
using UnityEngine;

// 거미형 추적자 리그(SpiderRig)의 설정 묶음이다. 생성 도구가 Sprite 표(tsv)의 rig 행으로 채우고, 리그는 읽기만 한다.
// - 단위: 칸·초·도. 좌표는 Body 로컬(+x = 머리, +y = 등)이다.
// - 2D 값(hips·rest·shoulders·armRest)은 옆모습 투영이 끝난 값, 3D 값(hip3·shoulder3)은 빠른 돌아서기의 의사 3D 투영(W3)에 쓰는 원값이다.
// - 다리 배열 순서: near1, near2, near3, far1, far2, far3. 팔 배열 순서: near(0), far(1).
// - 돌아서기의 시간·감속(버팀·회전·정리·90° 뒤 비율·쿨다운·제동 한도)은 추격 데이터(PursuerHuntDataSO)에 있다. 여기 값은 화면용이다.

/// <summary>걸음 표 하나. cycle = 걸음 주기 T(초), lean = 몸 기울기(도, 음수 = 머리 숙임), bob = 걸음 출렁임(칸).</summary>
[Serializable]
public struct SpiderGait { public float speed, cycle, lift, lean, bob; }

/// <summary>리그가 MaterialPropertyBlock으로 세기를 바꾸는 발광 역할. 색은 재질 값을 그대로 쓴다(바꾸지 않는다).</summary>
public enum SpiderGlowRole { Red, RedFar, Seam, Light, Beam, Core, Orange, OrangeLo, Hot }

/// <summary>발광 렌더러 하나. baseIntensity가 0 이하이면 리그가 처음 켜질 때 재질의 _EmissionColor·_Intensity를 읽어 채운다.</summary>
[Serializable]
public sealed class SpiderGlowSlot
{
    public SpriteRenderer renderer;
    public SpiderGlowRole role;
    public Color baseColor;
    public float baseIntensity;
}

/// <summary>다리 하나의 마디(루트 → Femur → Tibia → Claw 중첩). 리그는 루트 위치와 마디 localRotation만 쓴다.</summary>
[Serializable]
public sealed class SpiderLegParts { public Transform root, femur, tibia, claw; }

/// <summary>톱날 팔 하나의 마디(루트 → Upper → Fore → Wrist). 톱날 중심 = Wrist. sawTrail은 가까운 팔만 쓴다(먼 팔은 null).</summary>
[Serializable]
public sealed class SpiderArmParts { public Transform root, upper, fore, wrist, guard, saw, sawSpin; public SpriteRenderer sawTrail, stabTrail; }

/// <summary>리그가 움직이는 부품 연결(생성 도구가 채운다).</summary>
[Serializable]
public sealed class SpiderRigParts
{
    public Transform body, head, core, waistGear, trap, trapGear, hitBox; public Transform[] blades = new Transform[3];
    public SpriteRenderer trapRam, cable, turnPlate, turnRed;
    public Sprite[] turnPlateFrames = new Sprite[4], turnRedFrames = new Sprite[4];   // 22.5·45·67.5·90° — 같은 캔버스·기준점·PPU(대비 선 Bake 조건)
    public Renderer[] hideOnTurn;                       // 회전 프레임이 켜질 때 끄는 몸 부품
    public SpiderLegParts[] legs = new SpiderLegParts[6]; // 순서: near1, near2, near3, far1, far2, far3
    public SpiderArmParts[] arms = new SpiderArmParts[2]; // 순서: near(0), far(1)
    public SpiderGlowSlot[] glows;                      // 리그가 MPB로 제어하는 발광 렌더러 전부(HitFlash·대비 선·궤적 제외)
}

/// <summary>리그 상수(몸 높이·뼈대·걸음 표·톱날·발광 배율). 코드 기본값은 시안 데이터 값이다.</summary>
[Serializable]
public sealed class SpiderRigLayout
{
    [Tooltip("몸 높이(표면에서 몸 중심까지, 칸): 평소 / 덮치기 준비 웅크림 / 경직 주저앉음. rideClamp = Root 대비 몸 표시 오프셋 한도, headTip = 머리 끝 x.")]
    public float ride = 1.25f, crouch = .85f, slump = .8f, rideClamp = .6f, headTip = 2.22f;
    public Vector2[] hips = new Vector2[6], rest = new Vector2[6];        // Body 로컬(옆모습 2D 투영 값), 다리 순서 같음
    public Vector3[] hip3 = new Vector3[6];                                 // 돌아서기 W3 투영용 3D 뿌리(x, y, z)
    public Vector2 obl = new(.25f, .2f); public float footZ = 1.25f;        // W3 의사 깊이 기울기, 회전 중 발 z
    public Vector3[] legSegs = new Vector3[6];                              // (femur, tibia, claw)
    public float[] legBias = new float[6], legLift = new float[6];
    public Vector2[] shoulders = new Vector2[2], armRest = new Vector2[2]; // near, far
    public Vector3[] shoulder3 = new Vector3[2];                           // 돌아서기 W3 투영용
    public Vector2 armSegs = new(1.25f, 1.2f), guardAnchor; public float sawRadius = .34f;
    public Vector2 corePos = new(.56f, .03f), waistPos = new(-.17f, .05f), trapMount = new(-1.06f, -.18f);   // 쉬는 자세(돌아서기 좁힘 기준)
    public float trapLen = .42f; public float[] bladeX = { -1.4f, -1.06f, -.72f };
    [Tooltip("톱날 회전 속도(도/초): 대기·추격·공격·광폭 최소, 경직 감속(도/초²), 톱날 궤적 길이(초).")]
    public float sawIdle = 180f, sawChase = 540f, sawAttack = 1080f, sawBerserkMin = 720f, sawStaggerDecel = 1800f, sawTrailSeconds = .2f;
    public SpiderGait walk = new() { speed = 4.2f, cycle = .4f, lift = .32f, lean = -5f, bob = .045f };
    public SpiderGait chase = new() { speed = 6f, cycle = .46f, lift = .42f, lean = -8f, bob = .06f };
    public SpiderGait berserk = new() { speed = 6.8f, cycle = .44f, lift = .46f, lean = -9f, bob = .065f };
    [Tooltip("디딘 발이 목표 디딤점에서 이 거리(칸)보다 벗어나면 그 다리의 묶음이 걷는다.")]
    public float stepThreshold = .85f;
    public float turnDip = .1f, turnStepSeconds = .07f, turnStepThreshold = .3f, turnStepLift = .3f;   // 시간·감속은 PursuerHuntDataSO.turn*
    [Tooltip("Up 회전 속도(1/초): 강제 Up·디딘 표면·머리 우선, 디딘 발이 없을 때의 8방향 검사 간격(초), 다리 닿는 거리(칸), 공중 판정 지연(초).")]
    public float upRateForced = 14f, upRateSurface = 6f, upRateHeadFirst = 5f, upCheckInterval = .1f, legReach = 2.6f, airborneTuckDelay = .15f;
    public float flinchDistance = .12f, flinchSeconds = .12f;
    public float berserkRedScale = 1.25f, berserkCorePulseHz = 4f, staggerGlowScale = .26f, dangerGlowScale = 1.3f, coreBlinkHz = 3f;
    public float sparkInterval = .22f; public Color farTint = new(.645f, .649f, .674f);
}
