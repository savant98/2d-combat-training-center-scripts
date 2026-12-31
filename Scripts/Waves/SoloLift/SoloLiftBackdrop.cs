using System.Collections.Generic;
using UnityEngine;

// 시안 08의 1536×864 카메라 면. 거리별 레이어와 가동부를 승강기 고도로 투영한다.
internal sealed class SoloLiftBackdrop
{
    const float Ppu = 42, W = 1536, H = 864;
    readonly SoloLiftScenery art;
    readonly SoloLiftTraining run;
    readonly Transform deck;
    readonly List<SpriteRenderer> planes = new();
    int used;
    Vector3 eye;
    float sx, sy, x, y, shift;
    float Clock => run.Elapsed;
    static readonly float[] Rates = { .017f,.049f,.096f };
    static readonly float[] Heights = { 1276,1748,1430 };
    static readonly float[] EntryY = { -30,-112,1 };
    static readonly float[] Follow = { 70,112,237 };
    static readonly float[] Lead = { .07f,.215f,.254f };

    public SoloLiftBackdrop(SoloLiftScenery art, SoloLiftTraining run, Transform deck)
    {
        this.art = art;
        this.run = run;
        this.deck = deck;
    }

    // 같은 렌더러를 화면에 걸친 면의 수만큼만 재사용한다. 위치는 왼쪽 위 기준이다.
    void Draw(Sprite sprite,int order,float u,float v,float w,float h,float alpha=1,float angle=0,bool flip=false)
    {
        float margin = angle == 0 ? 30 : w*.36f;
        if (u+w < -margin || u>W+margin || v+h < -margin || v>H+margin || alpha<=0) return;
        if (used==planes.Count)
        {
            var node = new GameObject("ExteriorPlane");
            node.transform.SetParent(deck,false);
            planes.Add(node.AddComponent<SpriteRenderer>());
        }
        var r = planes[used++];
        r.enabled = true;
        r.sprite = sprite;
        r.sortingOrder = order;
        r.flipX = flip;
        r.color = new Color(1,1,1,alpha);
        var tr = r.transform;
        tr.localPosition = new Vector3(eye.x+(u+w*.5f-W*.5f)*sx,eye.y-(v+h*.5f-H*.5f)*sy);
        tr.localRotation = Quaternion.Euler(0,0,-angle);
        var size = sprite.bounds.size;
        tr.localScale = new Vector3(sx*w/size.x,sy*h/size.y,1);
    }

    public void Render(Camera camera)
    {
        used = 0;
        eye = deck.InverseTransformPoint(camera.transform.position);
        sy = camera.orthographicSize/432;
        sx = sy*Mathf.Max(1,camera.aspect*9/16);
        x = (run.TravelX+eye.x)*Ppu;
        y = run.Altitude*Ppu;
        shift = (float)System.Math.Tanh(x/6200);
        bool express = run.State==SoloLiftTraining.Segment.Express;
        if (run.Stage<=5) Dusk();
        if (run.Stage>=9 || express && run.Stage==8) Night();
        if (express || run.Stage>=6 && run.Stage<=8) Clouds(express);
        for(int i=used;i<planes.Count;i++)planes[i].enabled=false;
    }

    void Dusk()
    {
        float h = Mathf.Min(5,run.Elevation);
        Draw(art.sunset,-52,-240-shift*72,-535+h*12,2048,1480);
        for(int z=0;z<3;z++)
        {
            int order=-49+z*6;
            float dy=y*Rates[z],height=Heights[z];
            float top=EntryY[z]+(z==0?h*14:z==1?dy*.84f:dy);
            float left=-512-shift*Follow[z]-Mathf.Clamp(eye.x*Ppu,-1610,450)*Lead[z];
            if(top<H+32)
            {
                Draw(z==0?art.ridge:z==1?art.center:art.hoists,order,left,top,2560,1280);
                if(z==1)
                {
                    Crane(left+859,top+462,.82f,1,.4f,order+1);
                    Crane(left+1690,top+462,.62f,-1,5.6f,order+1);
                }
                if(z==2)for(int side=0;side<2;side++)for(int i=0;i<3;i++)for(int j=0;j<3;j++)
                    Draw(art.rotor,order+1,left+(side==0?242:1900)+8+i*122,
                        top+(side==0?276:147)+46+j*280+i*39,144,144,1,(i==1?-1:1)*Clock*83+j*57);
            }
            if(dy<=0) continue;
            float origin=-256-x*Rates[z];
            int first=Mathf.FloorToInt((-origin-48)/2048);
            for(int col=first;col<=first+1;col++)
            for(int row=Mathf.FloorToInt(dy/height);row>=0;row--)
            {
                float u=origin+col*2048,v=dy-(row+1)*height;
                if(v>H+48)break;
                if(u>W+48)continue;
                Draw(art.campus[z],order+2,u,v,2048,height+.7f);
                float phase=Mathf.Abs(col*17+row*23)%37*.23f;
                if(z==0)Crane(u+1209,v+494,.72f,-1,phase,order+3);
                else for(int i=0;i<2;i++)
                {
                    int dir=i==0?1:-1;
                    float a=u+(z==1?(i==0?355:1452):(i==0?244:1579));
                    float b=v+(z==1?(i==0?637:1316):(i==0?356:959));
                    if(z==1)Crane(a+123,b+1,.89f,dir,phase+(i==0?1.5f:6.5f),order+3);
                    else Hook(a+87+dir*242,b+115,1,dir,phase+(i==0?2:9),169,order+3);
                    for(int f=0;f<3;f++)Draw(art.fan,order+3,a-(z==1?77:113)+45.5f+94*f,b+17.5f,96,96,1,
                        57.3f*(phase+f*1.7f+Clock*(f==1?-2.4f:2.15f)));
                }
            }
        }
    }

    void Crane(float x0,float y0,float k,int dir,float phase,int order)
        => Hook(x0+dir*161*k,y0-189*k,k,dir,phase,154,order);

    void Hook(float x0,float y0,float k,int dir,float phase,float reach,int order)
    {
        float t=(Clock+phase)%12;
        float Ramp(float a,float b)=>Mathf.SmoothStep(0,1,(t-a)/(b-a));
        float u=x0+dir*k*reach*(Ramp(1.85f,5.1f)-Ramp(7.85f,11.1f));
        float drop=9+68*(Ramp(0,.72f)-Ramp(1,1.82f)+Ramp(5.4f,6.35f)-Ramp(6.8f,7.8f));
        Draw(art.wire,order,u-16*k,y0,32*k,(drop+18)*k);
        Draw(art.hook,order+1,u-52*k,y0+(drop-4)*k,104*k,128*k,1,0,dir<0);
    }

    void Clouds(bool express)
    {
        bool enter = run.Stage==5;
        float p=run.ExpressProgress;
        float top=express ? -560+p*1984-(enter?4620:500) :
            Mathf.Lerp(-3196,-1060,Mathf.Clamp01((run.Elevation-5)/3));
        Draw(art.clouds[3],-29,-256,top,2048,5120);
        for(int band=0;band<4;band++)
        {
            bool near=band>=2;
            int j=band%2;
            float stride=near?442:287;
            float rate=near?(j==0?.69f:1.11f):(j==0?.22f:.32f);
            float scroll=y*rate+j*361, lane=run.TravelX*Ppu*rate+eye.x*Ppu*.6f;
            int first=Mathf.FloorToInt(scroll/stride);
            for(int n=first-5;n<=first+5;n++)
            {
                uint seed=unchecked((uint)((n*73856093)^((j+1)*97189)^(near?0x1f422b:0)));
                float Rand(){seed=unchecked(seed*1664525+1013904223);return seed/4294967296f;}
                float v=scroll-n*stride+190+Rand()*118;
                if(express)
                {
                    float length=enter?558.24f:561.84f;
                    float limit=432+(p-(near?(enter?.41f:.61f):.5f))*length*Ppu*rate;
                    if(enter?v>limit:v<limit)continue;
                }
                float angle=(Rand()-.5f)*(near?.58f:.34f);
                float size=(near?1.23f:1.63f)+Rand()*.86f;
                float height=512*size*(near?.57f+Rand()*.36f:.82f+Rand()*.34f);
                float u=768+(Rand()-.5f)*474+Mathf.Sin(.28f*Clock+Rand()*Mathf.PI*2)*55-lane*.68f;
                if(near)u+=(n%2==0?1:-1)*(j==1?704:395);
                var texture=art.clouds[Mathf.Min(2,(int)(Rand()*3))];
                u+=Mathf.Round((768-u)/3150)*3150;
                for(int i=-1;i<=1;i++)Draw(texture,near?14+j:-27+j,u+3150*i-544*size,v-height*.5f,1088*size,height,
                    near?(j==1?.32f:.17f):.62f,angle*Mathf.Rad2Deg,n%2!=0);
            }
        }
    }

    void Night()
    {
        Draw(art.night,-52,-253-shift*59,-182+(run.Elevation-7)*27,2048,1170);
        for(int i=0;i<3;i++)
        {
            float rate=i==2?.067f:.029f,offset=(i==0?415:i==1?1302:981)-x*rate;
            float k=(i==0?118:i==1?98:186)/1260f;
            float u=offset+1840*Mathf.Round((768-offset)/1840)-768*k;
            float phase=i==0?215:i==1?730:507, speed=i==0?38:i==1?73:54;
            float rack=y*rate, span=1296*k;
            int order=i==2?-41:-46;
            for(int n=Mathf.FloorToInt((-48-rack)/span);rack+n*span<H+48;n++)
            {
                float v=rack+n*span;
                Draw(art.freightRails[n%3==0?1:0],order,u,v,1536*k,span+1);
                if(n%3==0)for(int d=0;d<2;d++)
                    Draw(art.lightSpot,order+1,u+(d==0?28:1380)*k,v+36*k,108*k,108*k,.5f+.4f*Mathf.Sin(3*Clock+phase));
            }
            float car=phase+rack-(Clock*speed*Ppu+570*Mathf.Sin(.75f*Clock+phase))*rate;
            car+=1158*Mathf.Round((432-car)/1158);
            Draw(art.freight[i],order+2,u,car-184*k,1536*k,568*k);
        }
    }
}
