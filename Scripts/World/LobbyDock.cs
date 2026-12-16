using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>정비 도크의 네 층을 카메라 이동에 맞춰 그린다. 지형과 상호작용 설비는 합성에 포함하지 않는다.</summary>
[DefaultExecutionOrder(210)]
[RequireComponent(typeof(MeshRenderer), typeof(MeshFilter))]
[DisallowMultipleComponent]
public sealed class LobbyDock : MonoBehaviour
{
    // BakeLobby.cjs와 같은 좌표계. 오른쪽과 아래쪽이 양수다.
#pragma warning disable CS0649
    [Serializable] sealed class Plane
    {
        public int u,v,w,h,d;
        public float x,y,follow,blur;
    }
    [Serializable] struct Machine { public float x,y,w,r; }
    [Serializable] sealed class Layout
    {
        public Plane[] planes;
        public Machine[] rigs, belts;
        public CombatScenery.Slice[] parts;
    }
#pragma warning restore CS0649

    [SerializeField] TextAsset layout;
    static readonly string[] Images = { "_Shaft", "_Frames", "_Service", "_Line" };
    static readonly string[] Filters = { "_ShaftFilter", "_FramesFilter", "_ServiceFilter", "_LineFilter" };
    readonly Dictionary<string,CombatScenery.Slice> parts = new();
    readonly SceneryLayer[] layers = new SceneryLayer[4];
    readonly CombatScenery.Mark plate = new() { x=-29, y=9, sx=80, sy=36 };
    Layout data;
    Material paint;
    CommandBuffer commands;
    Camera view;
    SceneryLayer layer;
    const float Period = 13f;
    const float Tau = 2*Mathf.PI;
    float clock;
    // 날개는 4주기, 안쪽 링은 3주기에 한 바퀴 돈다. 원본 그림의 회전 각도도 12주기에 걸쳐 연속으로 유지한다.
    public float MotionTime => clock%Period;
    public bool Ready => layers[3]?.Target != null && layers[3].Target.IsCreated();

    void Awake()
    {
        data=JsonUtility.FromJson<Layout>(layout.text);
        foreach(var item in data.parts) parts.Add(item.key,item);
        var white=parts["Solid"];
        var pixel=new Vector2(white.u+white.w/2f,white.v+white.h/2f);
        for(int i=0;i<layers.Length;i++) layers[i]=new SceneryLayer(pixel);
        var panel=GetComponent<MeshRenderer>();
        paint=new Material(panel.sharedMaterial) { name="LobbyDock", hideFlags=HideFlags.DontSave };
        panel.sharedMaterial=paint;
        commands=new CommandBuffer { name="LobbyDock" };
    }

    void OnEnable() => Draw();

    void LateUpdate()
    {
        clock=(clock+Time.deltaTime)%(12*Period);
        Draw();
    }

    void Draw()
    {
        if(view==null || !view.isActiveAndEnabled) view=Camera.main;
        if(view==null || !view.orthographic) return;
        // 루트가 방과 함께 이동할 수 있으므로 월드 원점에 고정하지 않는다.
        var center=transform.InverseTransformPoint(view.transform.position);
        var right=transform.InverseTransformVector(view.transform.right*(view.orthographicSize*view.aspect));
        var up=transform.InverseTransformVector(view.transform.up*view.orthographicSize);
        Vector2 eye=new(11+76*center.x,27-32*center.y);
        float w=76*(Mathf.Abs(right.x)+Mathf.Abs(up.x)), h=32*(Mathf.Abs(right.y)+Mathf.Abs(up.y));
        // 카메라 흔들림과 블러 여유를 두고 네 칸씩 확장한다. 축소 중의 매 프레임 재할당을 피한다.
        Vector2 size=new(4*Mathf.Ceil((w+1)*.5f),4*Mathf.Ceil((h+1)*.5f));
        paint.SetVector("_View",new Vector4(eye.x,eye.y,w,h));
        paint.SetVector("_Size",size);
        commands.Clear();
        for(int i=0;i<layers.Length;i++)
        {
            var band=data.planes[i];
            var origin=Vector2.Lerp(eye,new Vector2(band.x,band.y),band.follow)-size*.5f;
            layer=layers[i];
            layer.Begin(size.x,size.y,band.d,true,paint);
            layer.Local=Matrix4x4.Translate(-origin);
            plate.u=band.u; plate.v=band.v; plate.w=band.w; plate.h=band.h;
            layer.Plate(plate);
            switch(i)
            {
                case 0: Lifts(); break;
                case 2: Inspection(); break;
                case 3: Transport(); break;
            }
            layer.Submit(commands,paint,Images[i],Filters[i],band.blur);
        }
        Graphics.ExecuteCommandBuffer(commands);
    }

    void Part(string key,float x,float y,float size=1,float opacity=1,float angle=0,Rect? clip=null)
    {
        var p=parts[key];
        var saved=layer.Local;
        if(angle!=0)
        {
            float c=Mathf.Cos(angle),s=Mathf.Sin(angle);
            var m=Matrix4x4.identity;
            m.m00=c; m.m11=c; m.m10=s; m.m01=-s; m.m03=x; m.m13=y;
            layer.Local*=m;
            x=y=0;
        }
        layer.Stamp(p,x+size*p.l,y+size*p.t,size*p.dw,size*p.dh,opacity,clip);
        layer.Local=saved;
    }

    void Lifts()
    {
        float phase=.37f*Mathf.Sin(MotionTime*Tau/Period);
        for(int n=-5;n<=5;n++) Part("Lift",11+6.7f*n,25+7.6f*Mathf.Sin(phase+2.25f*n));
    }

    void Inspection()
    {
        float phase=Tau*MotionTime/Period;
        float spin=Tau*clock/Period;
        for(int i=0;i<data.rigs.Length;i++)
        {
            var rig=data.rigs[i];
            float x=rig.x,y=rig.y,s=rig.r/3;
            float turn=i%2==0 ? -spin : spin;
            float a=phase+Tau*i*.29f;
            Part("Wheel",x,y,s,angle:i+turn/4);
            Part("Ring",x,y,s,angle:i+turn/3);
            Part("Hub",x,y,s,.87f+.13f*Mathf.Cos(2*a));
            Part("Scan",x,y,s,angle:a);
            for(int k=0;k<4;k++)
            {
                float b=k*Tau/4;
                Part("Pulse",x,y,s,.38f+.58f*Mathf.Pow(.5f+.5f*Mathf.Cos(a-b),4),b);
            }
        }
    }

    static readonly int[] Cycles={3,-2,4,0,2};
    static readonly float[] WarningLights={-16.72f,-9.17f,12.23f,25.24f,36.36f};
    static readonly Color Marker=new Color32(102,148,152,255);
    static readonly Color Steel=new Color32(22,43,59,255);
    static readonly Color Rim=new Color32(88,134,139,255);
    static readonly Color Dark=new Color32(8,23,39,255);
    static readonly Color Edge=new Color32(64,85,100,255);

    void Transport()
    {
        float u=(MotionTime+3.85f)%Period;
        float feed=Ease(8.65f,12.95f,u);
        for(int i=0;i<data.belts.Length;i++)
        {
            var belt=data.belts[i];
            float x=belt.x,y=belt.y,w=belt.w;
            int count=Mathf.FloorToInt((w-.64f)/.61f);
            float pitch=(w-.64f)/count, step=(i==2?4:5)*pitch;
            // 집게로 들어가는 벨트는 상자를 집기 전에 정지한다.
            float travel=i==3 ? 3.78f*feed : MotionTime*step*Cycles[i]/Period;
            float radius=i==3 ? 3.78f/(6*Mathf.PI) : pitch/Mathf.PI;
            float shift=Mathf.Repeat(travel,pitch);
            for(int j=0;j<count;j++)
            {
                Part("Roller",x+.32f+(j+.5f)*pitch,y+.41f,radius/.205f,angle:travel/radius);
            }
            // 눈금의 앞뒤를 벨트 끝에서 잘라 한 칸 넘어갈 때도 끊기지 않게 한다.
            float start=x+.34f;
            for(int j=-1;j<count;j++)
            {
                float mark=start+j*pitch+shift;
                float left=Mathf.Max(start,mark), right=Mathf.Min(start+pitch*count,mark+.17f);
                if(right>left) layer.Fill(left,y+.005f,right-left,.054f,Marker);
            }
            if(i==3) continue;
            float progress=Mathf.Repeat(travel+i,step);
            var clip=new Rect(x,y-1.2f,w,1.24f);
            for(float p=progress;p<=w+1;p+=step) Part("Cargo",x+p-.51f,y,i==2 ? .61f : .79f,clip:clip);
            Part("Housing",x-.2f,y);
            Part("Housing",x+w-.48f,y);
            float end=i==1 ? 0 : w-.28f;
            float pulse=.5f+.5f*Mathf.Cos(Tau*(progress-end-.51f)/step);
            Part("Light",x+end+.14f,y+.39f,.56f,.12f+.86f*Mathf.Pow(pulse,5));
        }
        Crane(u,feed);
        foreach(float x in WarningLights) Part("Amber",x,19.37f,1,.54f+.31f*Mathf.Sin(x+MotionTime*Tau*3/Period));
    }

    static float Ease(float start,float end,float u) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,u));

    void Crane(float u,float feed)
    {
        const float from=16.58f,to=23.53f;
        float x=Mathf.Lerp(from,to,Ease(3.44f,6.92f,u)-Ease(9.24f,12.86f,u));
        float low=Ease(.49f,1.72f,u)-Ease(2.1f,3.31f,u);
        float high=Ease(6.98f,7.94f,u)-Ease(8.47f,9.86f,u);
        float h=22.4f+3.49f*low+4.43f*high;
        float grip=Ease(1.68f,2.02f,u)-Ease(8,8.3f,u);
        float jaws=.7f-.27f*grip;
        // 베지어 곡선의 처짐이 이동 거리에 따라 커지며 두 단자는 항상 레일·트롤리에 닿는다.
        Cable(x-.32f,20.72f,.72f+(x-from)*.11f,.094f);
        Cable(x-.32f,20.78f,.98f+(x-from)*.11f,.05f);
        for(int s=-1;s<=1;s+=2)
        {
            layer.Fill(x+s*.217f-.036f,20.71f,.072f,h-20.71f,Steel);
            layer.Fill(x+s*.217f,20.74f,.025f,h-20.74f,Rim);
        }
        Part("Trolley",x,20);
        Part("Axle",x,h);
        if(u<2.01f || u>8.65f)
            Part("Cargo",Mathf.Lerp(12.8f,from,u<2.01f?1:feed),26.9f,clip:new Rect(13.32f,25,4.3f,2));
        else if(u<8.01f) Part("Cargo",x,h+1.01f);
        else if(u<9.45f) Part("Cargo",to,27.84f+1.3f*Ease(8.01f,9.45f,u),clip:new Rect(22.45f,26,2.17f,1.93f));

        for(int s=-1;s<=1;s+=2)
        {
            float joint=x+s*(jaws+.17f),tip=x+s*jaws;
            for(int pass=0;pass<2;pass++)
            {
                Color c=pass==0?Dark:Edge;
                float w=pass==0 ? .24f : .115f;
                layer.Line(x,h,joint,h+.48f,w,c);
                layer.Line(joint,h+.48f,tip+s*.15f,h+.82f,w,c);
                layer.Line(tip+s*.15f,h+.82f,tip,h+.87f,w,c);
            }
            Part("Joint",joint,h+.48f);
        }
        Part("Chute",to,27.84f);
        float on=.28f+.72f*grip;
        Part("Light",x,20.42f,1,on);
        Part("Pivot",x,h,1,on);
        for(int s=-1;s<=1;s+=2)
            Part("Light",to+s*.98f,27.89f,.72f,Ease(8.28f,8.71f,u)-Ease(10,10.56f,u));
    }

    void Cable(float end,float top,float sag,float width)
    {
        float x=12.53f,y=top;
        for(int i=1;i<=16;i++)
        {
            float t=i/16f,a=1-t;
            float nx=Mathf.Lerp(12.53f,end,3*a*a*t*.11f+3*a*t*t*.84f+t*t*t);
            float ny=Mathf.SmoothStep(top,20.96f,t)+3*a*t*sag;
            layer.Line(x,y,nx,ny,width,Steel);
            layer.Line(x,y-width*.26f,nx,ny-width*.26f,width*.2f,Rim);
            x=nx;y=ny;
        }
    }

    void OnDisable()
    {
        commands?.Clear();
        if(paint==null) return;
        for(int i=0;i<layers.Length;i++)
        {
            paint.SetTexture(Images[i],null);
            layers[i].ReleaseTarget();
        }
    }

    void OnDestroy()
    {
        commands?.Release();
        foreach(var band in layers) band?.Dispose();
        CombatScenery.Discard(paint);
    }
}
