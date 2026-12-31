using UnityEngine;
using UnityEngine.UI;

// 시안의 절삭 모서리와 단말기 표식을 화면 배율에 맞게 그린다.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class SoloLiftPanel : MaskableGraphic
{
    public enum Style { Console, Route, Section, Mini, Button, Overlay }
    public Style style;
    public Color edge;
    public float border = 1, cut = 6;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        if (style == Style.Overlay)
        {
            for (float y = r.yMin+12; y < r.yMax-12; y += 4)
                Line(vh,new Vector2(r.xMin+16,y),new Vector2(r.xMax-16,y),1,color);
            return;
        }
        bool half = style is Style.Route or Style.Section or Style.Mini;
        Fill(vh,r,cut,half,edge,edge);
        r.xMin += border;
        r.yMin += border;
        r.xMax -= border;
        r.yMax -= border;
        Fill(vh,r,cut-border*.5f,half,color,style == Style.Console ? new Color32(5,12,19,255) : color);
        if (style == Style.Route)
            for (float x = r.xMin+40; x < r.xMax-8; x+=39)
                Line(vh,new Vector2(x,r.yMin),new Vector2(x,r.yMax),1,new Color32(28,166,174,14));
        if (style != Style.Console) return;
        Vector2 center = new(r.xMin+68,r.yMax-47);
        for (int i=0;i<64;i++)
        {
            Vector2 Unit(int n) => new(Mathf.Cos(n*Mathf.PI/32),Mathf.Sin(n*Mathf.PI/32));
            Vector2 a=Unit(i),b=Unit(i+1);
            if(i%4<2) Line(vh,center+a*22,center+b*22,3,edge);
            Line(vh,center+a*15,center+b*15,1.5f,new Color32(120,184,201,255));
        }
    }

    static void Fill(VertexHelper vh,Rect r,float cut,bool half,Color32 left,Color32 right)
    {
        int start=vh.currentVertCount;
        float other=half ? 0 : cut;
        void Point(float x,float y) => vh.AddVert(new Vector2(x,y),
            Color32.Lerp(left,right,Mathf.InverseLerp(r.xMin,r.xMax,x)),Vector2.zero);
        Point(r.center.x,r.center.y);
        Point(r.xMin,r.yMax-cut); Point(r.xMin+cut,r.yMax);
        Point(r.xMax-other,r.yMax); Point(r.xMax,r.yMax-other);
        Point(r.xMax,r.yMin+cut); Point(r.xMax-cut,r.yMin);
        Point(r.xMin+other,r.yMin); Point(r.xMin,r.yMin+other);
        for(int i=0;i<8;i++) vh.AddTriangle(start,start+1+i,start+1+(i+1)%8);
    }

    internal static void Line(VertexHelper vh, Vector2 a, Vector2 b, float width, Color32 tint)
    {
        Vector2 normal = Vector2.Perpendicular(b-a).normalized * (width*.5f);
        int start = vh.currentVertCount;
        vh.AddVert(a-normal,tint,Vector2.zero);
        vh.AddVert(a+normal,tint,Vector2.zero);
        vh.AddVert(b+normal,tint,Vector2.zero);
        vh.AddVert(b-normal,tint,Vector2.zero);
        vh.AddTriangle(start,start+1,start+2);
        vh.AddTriangle(start,start+2,start+3);
    }
}
