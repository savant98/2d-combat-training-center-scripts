using UnityEngine;
using UnityEngine.UI;
using static SoloLiftPanel;
using Segment = SoloLiftTraining.Segment;

// 시안의 두 도면이 같은 고도와 분기 기록을 읽는다. 위쪽은 아직 지나지 않은 경로다.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class SoloLiftMap : MaskableGraphic
{
    public SoloLiftTraining Source { get; set; }
    public bool full;
    public float stroke = 2;
    static readonly Color32 Passed = new(101,231,239,255), Pending = new(51,98,115,255), Current = new(255,189,84,255);

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        var s = Source;
        if (s == null || s.History == null) return;
        int n = s.course.stages.Length, current = Mathf.Clamp(s.Stage-1,0,n-1);
        bool fork = s.State == Segment.Fork;
        int min = 0, max = 0, lane = 0;
        foreach (int turn in s.History)
        {
            lane += turn;
            min = Mathf.Min(min,lane);
            max = Mathf.Max(max,lane);
        }
        if (fork)
        {
            min = Mathf.Min(min,lane-1);
            max = Mathf.Max(max,lane+1);
        }
        float dy = full ? 44 : 12.6f, dx = full ? 46 : 11;
        var bounds = rectTransform.rect;
        Vector2 a = new(bounds.center.x+(full ? 6 : 0)-(min+max)*dx*.5f,bounds.yMin+(full ? 29 : 9));
        Vector2 symbol = a;
        for (int i=0;i<=n;i++)
        {
            int dir = i < s.History.Length ? s.History[i] : 0;
            bool choice = i == current && fork;
            if (choice) dir = s.Lever;
            Vector2 b = a + Vector2.up*(dy*.48f), c = a + new Vector2(dx*dir,dy);
            bool done = s.AtTop || i < current;
            if (full)
            {
                Line(vh,new Vector2(bounds.xMin+68,a.y),new Vector2(bounds.xMax-14,a.y),1,new Color32(28,69,85,255));
                if (dir != 0 && !choice)
                {
                    // 도형으로 화살표를 그려 글꼴의 특수문자 지원 여부에 의존하지 않는다.
                    Vector2 tip = new(bounds.xMax-41+dir*5,b.y+6);
                    Line(vh,tip-new Vector2(dir*11,11),tip,2,Passed);
                    Line(vh,tip-Vector2.up*9,tip,2,Passed);
                    Line(vh,tip-Vector2.right*dir*9,tip,2,Passed);
                }
            }
            if (i<n)
            {
                Path(vh,a,b,done||choice);
                if (choice)
                {
                    Line(vh,b,c,stroke*1.25f,Current);
                    Path(vh,b,c-Vector2.right*(2*dir*dx),false);
                }
                else Path(vh,b,c,done);
                if (i==current)
                {
                    float p = Mathf.Clamp01(s.Elevation-current);
                    float turn = s.State==Segment.Diagonal ? Mathf.Clamp01((s.Altitude-s.ForkHeight)/SoloLiftTraining.Rise)
                        : s.State==Segment.Express || s.AtTop ? 1 : 0;
                    symbol = Vector2.Lerp(a,b,choice?Mathf.Lerp(p,1,Mathf.SmoothStep(0,1,s.TimeInSegment/s.course.selectionSeconds)):p);
                    if (s.State==Segment.Brake) symbol=Vector2.Lerp(a,c,p);
                    if (turn>0)
                    {
                        symbol=Vector2.Lerp(b,c,turn);
                        Line(vh,b,symbol,stroke,Passed);
                    }
                    Line(vh,a,turn>0?b:symbol,stroke,Passed);
                }
            }
            float r = full ? 5 : 2.35f;
            for (int k=0;k<6;k++)
            {
                float angle=k*Mathf.PI/6;
                var v=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*r;
                Line(vh,a-v,a+v,r*.55f,done||i==current?Passed:Pending);
            }
            a=c;
        }
        void Diamond(float radius,Color32 tint)
        {
            Vector2 corner = Vector2.one*(radius*.5f);
            Line(vh,symbol-corner,symbol+corner,radius*1.4142f,tint);
        }
        Diamond(full?14:6,new Color32(255,244,210,255));
        Diamond(full?10:4,Current);
    }

    void Path(VertexHelper vh,Vector2 a,Vector2 b,bool visited)
    {
        if (visited) { Line(vh,a,b,stroke,Passed); return; }
        float span=full?6:2.6f, length=Vector2.Distance(a,b);
        for (float t=0;t<length;t+=span*2)
            Line(vh,Vector2.Lerp(a,b,t/length),Vector2.Lerp(a,b,(t+span)/length),stroke,Pending);
    }
}
