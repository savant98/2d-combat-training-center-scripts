using UnityEngine;
using static UnityEngine.Mathf;
using static CombatMachinery;

// 실내의 왼쪽 위를 기준으로 고정한 벽면이다. 연결된 통로의 카메라 경계가 바뀌어도 부품 축이 밀리지 않는다.
internal sealed class CombatWall
{
    const float Bloom = CombatScenery.GlowB;
    readonly CombatMachinery machinery;
    CombatScenery.Layout layout;
    SceneryLayer layer;
    Color tint;
    float w,h,t;
    Rect visible;

    public CombatWall(CombatMachinery machinery) => this.machinery=machinery;

    public void Configure(CombatScenery.Layout next)
    {
        layout=next; w=next.width; h=next.height;
        if (!ColorUtility.TryParseHtmlString(next.tint,out tint)) tint=new Color(.525f,.77f,.84f);
    }

    public void Draw(SceneryLayer target,Vector2 eye,Vector2 size,float time)
    {
        layer=target;
        t=time;
        Vector2 scale=new Vector2(size.x/w,size.y/h);
        visible=new Rect((eye-target.Size*.5f)/scale,target.Size/scale);
        layer.Local=Pose(-visible.x*scale.x,-visible.y*scale.y,scale.x,scale.y);
        if (layout.kit=="CableTrunk")
        {
            layer.WallPanel(w,h,.5f,.5f);
            TrayWires();
            layer.WallPanel(w,h,0,.5f);
            Junctions();
            return;
        }
        layer.WallPanel(w,h);
        switch (layout.kit)
        {
            case "Duct": Fans(); break;
            case "Pipe": Pipes(); break;
            case "Facility": Screens(); break;
        }
    }

    Color Ink(float opacity) => new Color(tint.r,tint.g,tint.b,opacity);

    void Fans()
    {
        var origin=layer.Local;
        for (float x=w/2-Ceil(w/24)*12;x<w+5;x+=12)
        {
            if (x<visible.xMin-3 || x>visible.xMax+3) continue;
            for (float y=h/2-Ceil(h/16)*8;y<h+4;y+=8)
            {
                if (y<visible.yMin-3 || y>visible.yMax+3) continue;
                float scale=3.8f*120/245;
                layer.Local=origin*Pose(x+.02f,y,scale,scale);
                layer.Opacity=.9f;
                float angle=t*1.45f+(x-1.88f)*.31f+(y-1.9f)*.14f;
                machinery.Fan(layer,angle);
                layer.Local=origin;
                layer.Opacity=1;
                float intensity=(.64f+.11f*Sin(angle*5))*Bloom;
                layer.Glow(x,y-2.13f,1.52f,.32f,Ink(intensity));
                layer.Glow(x,y-1.68f,1.69f,1.39f,Ink(intensity*.35f));
            }
        }
    }

    // 연결부의 반사는 보강 띠를 지나는 순간에만 밝아진다.
    void Pipes()
    {
        for (float x=w/2-6*Ceil((w/2-visible.xMin+1)/6);x<=visible.xMax+1;x+=6)
        {
            bool up=RoundToInt((x-w/2)/6)%2!=0;
            float f=Phase(t*.104f+(x-w/2)*.033f);
            float y=-4+(up?1-f:f)*(h+8);
            layer.Glow(x-.3f,y,.85f,3.25f,Ink(.12f+Bloom*.16f));
            layer.Glow(x-.28f,y,.09f,3,Ink(.45f));
            for (int i=0;i<2;i++)
            {
                float pos=i==0?1.15f:h-1.15f;
                layer.Glow(x-.29f,pos,1.54f,.32f,Ink((.24f+Bloom*.28f)*Clamp01(1-Abs(pos-y)*.3f)));
            }
        }
    }

    void Screens()
    {
        if (visible.yMin<5)
        {
            for (float x=w/2-5*Ceil((w/2-visible.xMin+2)/5);x<visible.xMax+2;x+=5)
                if (x>=-.8f && x<=w+.8f) Screen(x);
        }
        if (layout.name!="CombatSawLine") return;
        for (int i=0;i<5;i++)
        {
            float x=i<3?22.5f+13*i:29.5f+13*(i-3),y=h-(i<3?2.5f:15.5f);
            float a=t*1.17f+x;
            layer.Glow(x+Sin(a)*2.44f,y+Cos(a)*1.72f,2.63f,2.16f,Ink(.07f+.12f*Bloom));
        }
    }

    static float Peak(float n,float p,float radius) => Max(0,1-Abs(n-p)/radius);

    void Screen(float x)
    {
        const float y=3.4f;
        layer.Fill(x-.96f,y-.52f,1.92f,1.04f,new Color(.035f,.059f,.078f));
        layer.Fill(x-.9f,y-.47f,1.8f,.94f,Ink(.06f));
        for (int i=-1;i<=1;i++) layer.Fill(x-.86f,y+i*.23f,1.72f,.015f,Ink(.125f));
        float scan=Phase(t*.44f-x*.049f);
        if (layout.style=="bars")
        {
            for (int i=0;i<10;i++)
            {
                float v=.29f+.15f*Sin(i*.72f+t*1.61f+x*.36f)+.13f*Sin(t*2.3f-i-x*.25f);
                float u=x-.77f+i*.17f;
                layer.Line(u,y+.31f,u,y+.25f-v,.072f,Ink(.63f));
                layer.Glow(u,y+.26f-v*.5f,.17f,v*.5f+.14f,Ink(Bloom*.48f));
            }
        }
        else if (layout.style=="flow")
        {
            for (int i=0;i<6;i++)
            {
                float u=x-.76f+i*.28f;
                float f=.25f+.59f*Pow(1-Phase(scan-i/6f),2);
                layer.Line(u,y-.15f,u+.13f,y+.02f,.042f,Ink(f));
                layer.Line(u+.13f,y+.02f,u,y+.19f,.042f,Ink(f));
                layer.Glow(u+.06f,y,.27f,.39f,Ink(f*Bloom*.54f));
            }
        }
        else
        {
            float lastX=0,lastY=0;
            for (int i=0;i<=72;i++)
            {
                float u=i/72f,n=Phase(u-scan);
                float value=layout.style=="pressure" ? Clamp01((.29f-Abs(n-.5f))*6)*.43f-.12f
                    : .16f*Peak(n,.31f,.057f)-.35f*Peak(n,.4f,.05f)+.26f*Peak(n,.47f,.055f)+.09f*Peak(n,.64f,.095f);
                float a=x+(u-.5f)*1.73f,b=y+.09f-value;
                if (i>0) layer.Line(lastX,lastY,a,b,.041f,Ink(.86f));
                if (i%2==0) layer.Glow(a,b,.126f,.17f,Ink(Bloom*.26f));
                lastX=a; lastY=b;
            }
        }
        layer.Fill(x-.84f,y-.394f,.36f,.027f,Ink(.66f));
        layer.Fill(x-.84f,y-.32f,.21f,.025f,Ink(.46f));
        layer.Fill(x-.89f+1.77f*scan,y-.44f,.046f,.86f,Ink(.19f));
        layer.Glow(x,y,1.36f,.73f,Ink(.22f*Bloom));
        layer.Glow(x,y+.55f,1.36f,.5f,Ink(.15f*Bloom));
    }

    // 피복과 신호에 같은 포물선을 사용하고 교차점에서 수직 배선으로 이어 준다.
    void TrayWires()
    {
        const float step=6,riser=.66f;
        float center=w/2,first=h/2-1.93f;
        int last=CeilToInt((visible.xMax-center)/step);
        for (int i=FloorToInt((visible.xMin-center)/step);i<last;i++)
        {
            float x=center+i*step,v=x+riser;
            layer.Line(v,0,v,h,.088f,new Color(.024f,.05f,.082f));
            layer.Line(v,0,v,h,.028f,new Color(.21f,.28f,.33f));
            for (int row=CeilToInt(-first/7);first+row*7<h;row++)
            {
                float y=first+row*7;
                if (y<visible.yMin-8 || y>visible.yMax) continue;
                float head=Phase((t*2.05f+row*8.7f-i*step)/24)*24;
                for (int j=0;j<32;j++)
                {
                    float a=j/32f,b=(j+1)/32f;
                    float u=x+step*a,m=y+3*a*(1-a),end=x+step*b,n=y+3*b*(1-b);
                    layer.Line(u,m,end,n,.118f,new Color(.027f,.055f,.09f));
                    layer.Line(u,m,end,n,.038f,new Color(.25f,.34f,.41f));
                    float tail=head-step*a;
                    if (tail>=0 && tail<2.2f) layer.Line(u,m,end,n,.07f,Ink(1-tail/2.2f));
                }
                if (head<step)
                {
                    float f=head/step;
                    layer.Glow(x+head,y+3*f*(1-f),.76f,.39f,Ink(.5f*Bloom));
                }
                float p=(head-riser)/4.6f;
                if (p>0 && p<1)
                {
                    float pos=y+3*(riser/step)*(1-riser/step)+p*7;
                    layer.Line(v,pos-.64f,v,pos,.043f,Ink(Sin(PI*p)*.68f));
                    layer.Glow(v,pos-.32f,.34f,1.27f,Ink(Sin(PI*p)*.36f*Bloom));
                }
            }
        }
    }

    static Vector2 Signal(float x,float y,float u)
    {
        float b=1-u;
        float k=3*b*b*u*.21f+3*b*u*u*.74f+u*u*u;
        return new Vector2(x-7.85f+k*7.85f,y+.11f+3*b*u*1.7f);
    }

    void Junctions()
    {
        int rows=Max(1,RoundToInt(h/15));
        float height=h/rows;
        for (int j=0;j<rows;j++)
        {
            float y=height*(j+.55f)-2;
            for (int k=0;1.78f+k*7.85f<w+6;k++)
            {
                float x=1.78f+k*7.85f;
                if (x<visible.xMin-2 || x>visible.xMax+9) continue;
                float f=Phase((t*.44f+j*.87f-k)/3)*3;
                if (f<1.23f)
                {
                    var a=Signal(x,y,Clamp01(f-.23f));
                    for (int i=1;i<=20;i++)
                    {
                        var b=Signal(x,y,Clamp01(f-.23f+i*.23f/20));
                        if (a!=b)
                        {
                            layer.Line(a.x,a.y,b.x,b.y,.05f,Ink(.78f));
                            layer.Glow(b.x,b.y,.22f,.23f,Ink(.22f*Bloom));
                        }
                        a=b;
                    }
                }
                float pulse=.22f+.78f*Cycle(f,.86f,1,1.13f,1.56f);
                layer.Fill(x-.29f,y+.93f,.58f,.06f,Ink(pulse));
                layer.Glow(x,y+.89f,1.04f,1.12f,Ink(pulse*.49f*Bloom));
                if (f>1 && f<2)
                {
                    float pos=y+1+(f-1)*(height*(j+1)-y-1);
                    float a=Sin((f-1)*PI)*.58f;
                    layer.Line(x,pos-.37f,x,pos+.34f,.043f,Ink(a));
                    layer.Glow(x,pos,.38f,1.41f,Ink(a*Bloom));
                }
            }
        }
    }
}
