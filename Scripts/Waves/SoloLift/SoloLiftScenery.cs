using System.Collections.Generic;
using UnityEngine;

// 시안의 원화 레이어를 승강기 좌표계에서 움직인다. 외벽은 3개 구간만 재사용한다.
[DefaultExecutionOrder(18000)]
public sealed class SoloLiftScenery : MonoBehaviour
{
    public Sprite sunset, night, ridge, center, hoists, entry, launch, roof, fork, wall, opening, wheel, chevron, hatch;
    public Sprite rotor, fan, hook, wire, lightSpot;
    public Sprite[] campus, freightRails, freight, clouds, lever;
    public Material sparkMaterial;
    public SoundOptions grinder, crane;
    const float Ppu = 42f, Span = 1296 / Ppu;
    SoloLiftTraining run;
    Transform deck;
    Camera view;
    SoloLiftBackdrop background;
    SoloLiftDrive drive;
    SpriteRenderer entrance, lowerBay, summit, junction, handle;
    readonly SpriteRenderer[] faces = new SpriteRenderer[3], wheels = new SpriteRenderer[4],
        indicators = new SpriteRenderer[3], lids = new SpriteRenderer[2];
    float lean = -1;
    readonly List<Renderer> covered = new();

    // 충돌과 카메라 한계는 기존 셀을 쓰고 그림만 전용 진입로·갑판으로 교체한다.
    // 기본 바닥 음영이 레일 아래 빈 공간까지 가리지 않게 이 방에서만 제외한다.
    public void CoverTerrain()
    {
        void Cover(Renderer target)
        {
            if (target == null || target.forceRenderingOff) return;
            target.forceRenderingOff = true;
            covered.Add(target);
        }
        var terrain = GetComponentInParent<WaveCellTerrain>();
        if (terrain != null)
        {
            var cells = terrain.transform.Find("CellTerrain");
            if (cells != null)
                foreach (var item in cells.GetComponentsInChildren<Renderer>(true)) Cover(item);
        }
        var rules = GetComponentInParent<RoomViewRules>();
        if (rules != null) Cover(rules.Blinder);
    }

    void OnDisable()
    {
        drive?.Stop();
        foreach (var item in covered)
            if (item != null) item.forceRenderingOff = false;
        covered.Clear();
    }

    SpriteRenderer Add(Sprite sprite, int order)
    {
        var node = new GameObject(sprite.name);
        node.transform.SetParent(deck, false);
        var renderer = node.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = order;
        return renderer;
    }

    void Awake()
    {
        run = GetComponent<SoloLiftTraining>();
        deck = new GameObject("LiftOrigin").transform;
        deck.SetParent(transform, false);
        deck.localPosition = new Vector3(SoloLiftTraining.Middle, SoloLiftTraining.Floor);
        background = new SoloLiftBackdrop(this, run, deck);
        drive = new SoloLiftDrive(this,run,deck);
        for (int i = 0; i < 3; i++)
        {
            faces[i] = Add(wall, -17);
            indicators[i] = Add(chevron, 3);
        }
        lowerBay = Add(launch, -14);
        junction = Add(fork, -13);
        entrance = Add(entry, 1);
        summit = Add(roof, -5);
        handle = Add(lever[0], 1);
        for (int i = 0; i < 2; i++)
        {
            lids[i] = Add(hatch, 3);
            lids[i].flipX = i == 0;
        }
        for (int i = 0; i < 4; i++) wheels[i] = Add(wheel, 3);
    }

    void LateUpdate()
    {
        if (run == null || run.History == null) return;
        if (view == null) view = Camera.main;
        if (view == null) return;
        background.Render(view);
        drive.Update();
        Shaft();
        Machinery();
    }

    static void Place(SpriteRenderer art, float x, float y, bool visible)
    {
        art.enabled = visible;
        if (visible) art.transform.localPosition = new Vector3(x,y);
    }

    void Shaft()
    {
        float y = run.Altitude;
        Place(entrance,-15-834/Ppu,318/Ppu-y,y < 30);
        Place(lowerBay,0,174/Ppu-y,y < 25);
        float top = run.SummitHeight-y;
        Place(summit,0,top+7,top < 27);
        float bottom = run.ForkHeight-y;
        Place(junction,run.ForkX-run.TravelX,bottom+32,bottom < 30 && bottom > -80);
        junction.flipX = run.Lever < 0;
        bool incoming = run.State == SoloLiftTraining.Segment.Fork;
        bool crossing = run.State == SoloLiftTraining.Segment.Diagonal;
        float start = crossing ? run.ForkHeight + SoloLiftTraining.Rise + 6 : run.ShaftStart;
        float end = incoming ? run.ForkHeight-6 : run.SummitHeight;
        int first = Mathf.Max(0,Mathf.FloorToInt((y-12-start)/Span));
        for (int i=0;i<3;i++)
        {
            int index = first+i;
            float lo = start+index*Span;
            float height = Mathf.Min(Span,end-lo);
            bool shown = height > .01f && lo-y < 35 && lo+height-y > -12;
            float mid = lo-y+height*.5f;
            var panel = faces[i];
            Place(panel,0,mid,shown);
            if (!shown) continue;
            int period = run.ArrivalDirection > 0 ? 4 : run.ArrivalDirection < 0 ? 2 : 3;
            panel.sprite = index%period == 0 ? wall : opening;
            panel.transform.localScale = new Vector3(1,height/Span,1);
        }
    }

    void Machinery()
    {
        float angle = run.Heading, sn = Mathf.Sin(angle), cs = Mathf.Cos(angle);
        float t = run.TimeInSegment;
        bool select = run.State == SoloLiftTraining.Segment.Fork;
        bool turn = run.State == SoloLiftTraining.Segment.Diagonal;
        lean = Mathf.Lerp(lean, run.Lever, 1-Mathf.Exp(-20*Time.deltaTime));
        float Ease(float start, float length) => Mathf.SmoothStep(0,1,(t-start)/length);
        float cover = select ? Ease(0,.22f) : turn ? 1-Ease(.72f,.24f) : 0;
        float stroke = select ? Ease(.22f,.36f) : turn ? 1-Ease(.24f,.45f) : 0;
        float tilt = select ? Ease(.54f,.27f) : turn ? 1-Ease(0,.23f) : 0;
        float settle = select ? 3*Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-.52f)/.16f)) : 0;
        // 수납 시 갑판 뒤로 실제 축을 내리고 그 위에 두 덮개를 닫는다.
        Place(handle,0,(47-94*(1-stroke)+settle)/Ppu,stroke>0);
        handle.sprite=lever[Mathf.Clamp(Mathf.RoundToInt(4+4*lean*tilt),0,8)];
        for(int i=0;i<2;i++)Place(lids[i],(i==0?-1:1)*(27.5f+55*cover)/Ppu,-9.5f/Ppu,true);
        for (int i=0;i<4;i++)
        {
            int sideSign = i<2 ? -1 : 1;
            float offset = (i%2==0?1:-1)*27/Ppu;
            float x = sideSign*(15-27/Ppu)+sn*offset, y = -54/Ppu+cs*offset;
            var r = wheels[i];
            r.transform.localPosition = new Vector3(x,y);
            r.transform.localRotation = Quaternion.Euler(0,0,-sideSign*run.Distance*Ppu/27*Mathf.Rad2Deg);
        }
        for (int i=0;i<3;i++)
        {
            var r = indicators[i];
            float off = (1-i)*15/Ppu;
            r.transform.localPosition = new Vector3(sn*off,-56/Ppu+cs*off);
            r.transform.localRotation = Quaternion.Euler(0,0,-angle*Mathf.Rad2Deg);
            r.color = run.Speed < 1 || (Mathf.FloorToInt(run.Distance*.38f)+i)%3 != 0 ? Color.white : Color.gray;
        }
    }
}
