using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

// 부품의 좌표와 회전축은 원본 Prop의 로컬 좌표를 쓴다. 배경에는 충돌체, Animator, 게임 장치를 복제하지 않는다.
internal sealed class CombatMachinery
{
    const float BeltSpeed = 1.5f, SortPeriod = 6.4f;
    static readonly string[] Slats = { "Slat0","Slat1","Slat2","Slat3","Slat4","Slat5" };
    static readonly string[] Rollers = { "Roller0","Roller1","Roller2","Roller3","Roller4" };
    static readonly string[] Bars = { "Bar0","Bar1","Bar2" }, Lamps = { "Lamp0","Lamp1","Lamp2" };
    readonly Dictionary<string,Dictionary<string,CombatScenery.Slice>> groups = new();
    Dictionary<string,CombatScenery.Slice> rig;
    SceneryLayer layer;
    float t, seed;

    public CombatMachinery(CombatScenery.Slice[] slices)
    {
        foreach (var part in slices)
        {
            if (!groups.TryGetValue(part.group,out var entries))
                groups[part.group] = entries = new Dictionary<string,CombatScenery.Slice>();
            entries.Add(part.key,part);
        }
    }

    internal static float Phase(float v) => v-Floor(v);
    internal static float Cycle(float p,float start,float held,float release,float end)
        => SmoothStep(0,1,(p-start)/(held-start))-SmoothStep(0,1,(p-release)/(end-release));

    internal static Matrix4x4 Pose(float x,float y,float sx=1,float sy=1)
    {
        var matrix=Matrix4x4.identity;
        matrix.m00=sx; matrix.m11=sy; matrix.m03=x; matrix.m13=y;
        return matrix;
    }

    static Matrix4x4 Pivot(float x,float y,float angle)
    {
        float c=Cos(angle),s=Sin(angle);
        var m=Matrix4x4.identity;
        m.m00=m.m11=c; m.m10=s; m.m01=-s;
        m.m03=x-c*x+s*y; m.m13=y-s*x-c*y;
        return m;
    }

    void Part(string key,float x=0,float y=0,float angle=0,float alpha=1,Rect? clip=null)
    {
        var item=rig[key];
        float px=item.px+x,py=item.py+y;
        var original=layer.Local;
        if (angle!=0) layer.Local*=Pivot(px,py,angle);
        layer.Stamp(item,px+item.l,py+item.t,item.dw,item.dh,alpha,clip);
        layer.Local=original;
    }

    // 자식 부품이 같은 관절을 따라갈 때는 변환을 유지한다.
    void Joint(string key,float angle)
    {
        var item=rig[key];
        layer.Local*=Pivot(item.px,item.py,angle);
        Part(key);
    }

    public void Draw(SceneryLayer target,CombatScenery.Mark[] marks,float time)
    {
        t=time;
        layer=target;
        foreach (var item in marks)
        {
            if (item.kind=="Plate") { layer.Plate(item); continue; }
            var kind=item.kind;
            seed=item.seed;
            float travel=0;
            if (kind=="RailTrolley") travel=1.84f*Sin(t*.53f+seed);
            if (kind=="InspectionTrolley" || kind=="SortingArm") travel=.56f*Sin(t*.7f+seed);
            layer.Local=Pose(item.x+Sign(item.sx)*travel,item.y,item.sx,item.sy);
            layer.Opacity=item.alpha;
            string group=kind switch
            {
                "Hoist" => "CraneHook", "RailTrolley" => "InspectionTrolley",
                "Picker" => "SortingArm", "PalletLine" => "Cargo", _ => kind
            };
            rig=groups[group];
            switch (kind)
            {
                case "ConveyorBelt": Belt(); break;
                case "PalletLine": Pallets(); break;
                case "Picker": case "SortingArm": Sort(kind=="Picker"); break;
                case "FabricatorBooth": Fabricate(); break;
                case "RepairCradle": Repair(); break;
                case "GearDrive": Gear(); break;
                case "ShredderHousing": Press(); break;
                case "CraneHook": case "Hoist": Hoist(item.travel); break;
                case "InspectionTrolley": case "RailTrolley": Trolley(travel/item.sy); break;
                case "RelayBeacon": Beacon(); break;
                case "Console": case "ControlDesk": Control(kind=="Console"); break;
            }
            layer.Local=Matrix4x4.identity;
            layer.Opacity=1;
        }
    }

    void Gear()
    {
        float angle=-18*Deg2Rad*(t+seed);
        Part("Frame"); Part("Motor");
        Part("GearMain",angle:angle);
        Part("GearIdler",angle:-2*angle);
        Part("GearPinion",angle:-angle*8/3);
        Part("MotorLamp",alpha:.58f+.21f*Sin(6*angle));
    }

    void Press()
    {
        float a=(t+seed)*48*Deg2Rad;
        float stroke=Cycle(Phase((t+seed)/3.9f),.16f,.39f,.49f,.92f);
        Part("Frame"); Part("GearLeft",angle:a); Part("GearRight",angle:-a);
        Part("Ram",y:.43f*stroke); Part("Lamps"); Part("Status",alpha:.3f+.7f*stroke);
    }

    // 한 벨트에서 이동한 거리로 두 드럼과 작은 롤러의 각도를 정한다.
    void Belt()
    {
        float d=BeltSpeed*t;
        Part("Frame"); Part("Roller",angle:d/.16f); Part("Roller",1,angle:d/.16f);
        Part("DrumL",angle:d/.3f); Part("DrumR",angle:d/.3f); Part("Front");
        var clip=new Rect(-1.72f,-.55f,3.44f,.25f);
        for (int i=-1;i<=1;i++)
        {
            Part("Cleats",Phase(d*2)*.5f+i*3.5f,clip:clip);
            Part("Chevrons",Phase(d)+i*3,clip:clip);
        }
        Part("RunLampL"); Part("RunLampR");
    }

    void Pallets()
    {
        float d=t*BeltSpeed*5.6f*120/485;
        for (int i=0;i<3;i++)
        {
            float x=Phase(d/28+i/3f)*28,w=i==1 ? 2 : 1.25f;
            var bin=rig[i==1 ? "PalletStack" : "PartsBin"];
            float h=w*bin.dh/bin.dw;
            layer.Stamp(bin,x,-h,w,h);
            if (x+w>28) layer.Stamp(bin,x-28,-h,w,h);
        }
    }

    void Hoist(float amplitude)
    {
        bool loaded=amplitude!=0;
        float d=loaded ? amplitude*Cycle(Phase((t+seed)/9),.06f,.42f,.56f,.94f) : .17f*Sin(.83f*t+seed);
        if (loaded) layer.Stamp(groups["Cargo"]["CargoContainer"],-.95f,.12f+d,1.9f,1.9f);
        Part("Carriage",clip:new Rect(-1,-2.5f,2,1.04f));
        for (int s=-1;s<=1;s+=2)
            layer.Line(.48f*s,-1.47f,.82f*s,d-.12f,.033f,new Color(.31f,.37f,.42f));
        Part("Head",y:d);
        float grip=loaded ? 0 : .23f+.16f*Sin(t*.83f+seed);
        Part("ClawL",0,d,grip); Part("ClawR",0,d,-grip);
    }

    // 손목 목표 위치에서 두 링크의 각도를 구한다. 집는 순간과 내려놓는 순간에 이송물의 소속이 바뀐다.
    void Sort(bool picker)
    {
        float p=Phase((t+seed)/SortPeriod);
        float reach=Cycle(p,.06f,.21f,.28f,.42f)+Cycle(p,.6f,.74f,.81f,.97f);
        float x=(Cycle(p,.28f,.74f,.81f,1)-.5f)*.84f,y=1.14f+.49f*reach;
        float elbow=Acos(Clamp((x*x+y*y-.95f*.95f-.9f*.9f)/(2*.95f*.9f),-1,1));
        float shoulder=Atan2(x,y)-Atan2(.9f*Sin(elbow),.95f+.9f*Cos(elbow));
        float grip=Cycle(p,.21f,.27f,.74f,.8f),inspect=Sin((t+seed)*.92f);
        Part("Frame");
        bool held=p>=.245f && p<.775f;
        if (picker && !held)
        {
            float d=SortPeriod*BeltSpeed*4.9f*120/485/1.2f;
            float pos=p<.245f ? (p-.245f)*d-.42f : (p-.775f)*d+.42f;
            Part("Item",pos,-.27f,clip:new Rect(-2.16f,.45f,4.08f,.57f));
        }
        Joint("Shoulder",picker ? -shoulder : -.55f+.3f*inspect);
        Joint("Elbow",picker ? -elbow : 1.84f-.28f*inspect);
        Joint("Wrist",picker ? shoulder+elbow : -1.45f-.4f*inspect);
        if (picker && held) Part("Item");
        Part("FingerLeft",angle:.29f*(1-grip)); Part("FingerRight",angle:-.29f*(1-grip));
    }

    void Contact(float x,float y,float amount)
    {
        if (amount<=0) return;
        float value=amount*(.85f+.12f*Sin(13*t));
        layer.Glow(x,y,.91f,.79f,new Color(.32f,.59f,.77f,value*.52f));
        layer.Glow(x,y,.25f,.26f,new Color(.64f,.91f,1,value*.83f));
        layer.Fill(x-.044f,y-.045f,.088f,.09f,new Color(.82f,.97f,1,value));
        for (int i=0;i<4;i++)
        {
            float p=Phase(t*2.5f+i*.23f),v=.42f*Sin(i*4.9f+1.5f),q=Max(0,p-.13f);
            float vy=-.38f+.16f*(i%2);
            layer.Line(x+v*p,y+p*(p*.83f+vy),x+v*q,y+q*(q*.83f+vy),.018f,new Color(.67f,.86f,.93f,value*(1-p)));
        }
    }

    void Fabricate()
    {
        float p=Phase((t+seed)/8.6f);
        float open=Cycle(p,.06f,.24f,.81f,.98f),feed=Cycle(p,.2f,.36f,.68f,.83f);
        float weld=Cycle(p,.37f,.42f,.61f,.67f),reach=Cycle(p,.25f,.37f,.66f,.77f);
        Part("Frame"); Part("BayLights",alpha:.24f+open*.61f);
        layer.Glow(0,.51f,1.2f,1.4f,new Color(.4f,.62f,.73f,.15f));
        float lift=1.57f-1.16f*feed;
        var clip=new Rect(-1.2f,-1.43f,2.4f,3.04f);
        if (lift+.75f<clip.yMax) layer.Fill(-.27f,lift+.75f,.54f,clip.yMax-lift-.75f,new Color(.07f,.12f,.17f));
        if (lift+.58f<clip.yMax) layer.Fill(-.56f,lift+.58f,1.12f,Min(.17f,clip.yMax-lift-.58f),new Color(.31f,.38f,.42f));
        var model=groups["RepairCradle"]["Model"];
        layer.Stamp(model,model.l,lift+model.t,model.dw,model.dh,1,clip);
        for (int s=-1;s<=1;s+=2)
        {
            var old=layer.Local;
            Joint(s<0 ? "ArmL" : "ArmR",s*((1-reach)*1.18f-.11f-.16f*weld*Sin(t*3.6f)));
            Contact(s*.42f,.01f,weld);
            layer.Local=old;
        }
        for (int i=0;i<6;i++) Part(Slats[i],y:-3.12f*open,clip:clip);
        Part("BayFloor");
        for (int i=0;i<5;i++) Part(Rollers[i],angle:(p-feed*.17f)*PI*14);
        Part("StatusLamp",alpha:.35f+open*.6f);
        layer.Line(-.32f,-1.84f,.32f,-1.84f,.035f,new Color(.54f,.75f,.81f,open*.67f));
    }

    void Repair()
    {
        float p=Phase((t+seed)/6.8f);
        float grip=Cycle(p,.03f,.18f,.79f,.96f),scan=Cycle(p,.26f,.32f,.61f,.71f);
        Part("Frame"); Part("Model");
        Part("ClampL",angle:-.46f*(1-grip)); Part("ClampR",angle:.46f*(1-grip));
        float theta=.75f*(1-Cycle(p,.14f,.27f,.7f,.83f))+scan*.46f*Sin(2*PI*(p-.3f)/.36f);
        var old=layer.Local;
        Joint("RepairArm",theta);
        Part("Torch"); Contact(.04f,-.14f,scan);
        layer.Local=old;
        Part("StatusLamp",alpha:.29f+.63f*grip);
        float eye=Clamp(.04f-1.08f*Sin(theta),-.25f,.25f);
        layer.Line(eye-.08f,.109f,eye+.08f,.109f,.058f,new Color(.51f,.76f,.86f,grip*.72f));
    }

    void Trolley(float travel)
    {
        Part("Frame");
        Part("WheelLeft",angle:travel/.14f); Part("WheelRight",angle:travel/.14f);
        Part("DriveGear",angle:-travel/.17f);
        Part("StatusLamp",alpha:.36f+.25f*Cos(t*2+seed));
    }

    public void Inspection(CombatScenery.Layout layout,float time)
    {
        seed=layout.phase; t=time;
        for (int i=0;i<5;i++)
        {
            float glow=.46f+.08f*Sin(t*1.76f+i*4.1f);
            layer.Glow(2.8f+i*5.6f,1.47f,1.63f,.42f,new Color(.58f,.78f,.83f,glow*CombatScenery.GlowB));
        }
        float travel=Sin(t*.57f+seed)*Min(4.25f,layout.gap-4.44f);
        float u=14+travel,scale=1.78f*120/211;
        layer.Fill(u-.81f,1.1f,1.62f,.16f,new Color(.14f,.19f,.23f));
        layer.Local=Pose(u,1.73f,scale,scale);
        rig=groups["InspectionTrolley"];
        Trolley(travel/scale);
        layer.Local=Matrix4x4.identity;
        float sweep=.56f*Sin(t*1.32f+seed);
        layer.Glow(u+sweep*.5f,3.22f,.96f,1.94f,new Color(.5f,.72f,.82f,.08f));
        layer.Glow(u,2.22f,.62f,.38f,new Color(.48f,.77f,.88f,CombatScenery.GlowB));
        layer.Fill(u-.16f,2.18f,.32f,.055f,new Color(.55f,.77f,.82f));
        for (int i=0;i<3;i++) layer.Fill(u-1.13f+i*.93f,.85f,.39f,.036f,new Color(.36f,.6f,.67f));
    }

    void Beacon()
    {
        float u=Phase(t*.46f+seed),f=.26f+.74f*Sin(u*PI);
        Part("Frame"); Part("Coils"); Part("Spinner",angle:-t*1.35f+seed);
        Part("StatusLamp",alpha:.4f); Part("Lens",alpha:f);
        layer.Glow(0,-.94f,.64f,.54f,new Color(.52f,.79f,.89f,f*.4f));
        layer.Glow(0,.79f-u*1.19f,.37f,.38f,new Color(.44f,.71f,.8f,f*.4f));
    }

    void Control(bool console)
    {
        Part("Frame");
        if (console)
        {
            float p=Phase(t*.36f+seed);
            Part("StatusLamp",alpha:.53f);
            for (int i=0;i<3;i++) Part(Lamps[i],alpha:1-Phase(p-i/3f)*.8f);
            layer.Glow((p-.5f)*1.28f,-.71f,.37f,.3f,new Color(.53f,.8f,.84f,.42f));
        }
        else
        {
            Part("KeyLampRed",alpha:.48f); Part("KeyLamp");
            var old=layer.Local;
            for (int i=0;i<3;i++)
            {
                layer.Local=old*Pose(0,0,1,.86f+.36f*Sin(t*1.8f+seed+i));
                Part(Bars[i]);
            }
        }
    }

    public void Fan(SceneryLayer target,float angle)
    {
        layer=target;
        rig=groups["DuctFan"];
        Part("Frame"); Part("Rotor",angle:angle);
        var grill=new Color(.27f,.31f,.35f);
        for (int i=0;i<8;i++)
        {
            float a=(i+.5f)*PI/4;
            layer.Line(0,0,.85f*Cos(a),.85f*Sin(a),.015f,grill);
        }
        for (int i=0;i<32;i++)
        {
            float a=i*PI/16,b=a+PI/16;
            layer.Line(.5f*Cos(a),.5f*Sin(a),.5f*Cos(b),.5f*Sin(b),.015f,grill);
        }
        Part("Frame",clip:new Rect(-.17f,-.17f,.34f,.34f));
        Part("StatusLamp",alpha:.42f);
    }
}
