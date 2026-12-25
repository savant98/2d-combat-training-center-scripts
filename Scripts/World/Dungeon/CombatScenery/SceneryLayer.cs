using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

// 한 층을 그리는 순서대로 단일 동적 메시로 묶는다. 좌표와 UV 모두 입력은 왼쪽 위 기준이다.
internal sealed class SceneryLayer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Corner
    {
        public Vector3 position;
        public Color32 color;
        public Vector3 uv;
    }

    static readonly VertexAttributeDescriptor[] Attributes =
    {
        new(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
        new(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4),
        new(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,3)
    };
    const MeshUpdateFlags Silent = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices
        | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

    readonly Mesh mesh = new Mesh { name = "SceneryLayer", hideFlags = HideFlags.DontSave };
    // 꼭짓점 네 개가 사각형 하나다. 사각형을 잇는 순서는 늘 같으므로 자리가 늘어날 때만 다시 만든다.
    Corner[] corners = new Corner[2400];
    int count, reserved;
    Vector2 plateUnit, partUnit;
    float dx, dy;
    bool repeating;
    public RenderTexture Target { get; private set; }
    public Vector2 Size { get; private set; }
    public Matrix4x4 Local = Matrix4x4.identity;
    public float Opacity = 1;

    readonly Vector2 solidPixel;

    public SceneryLayer(Vector2? solidPixel = null)
    {
        // 단색 선을 그릴 때 각 부품 이미지의 흰 칸을 쓴다. 기본값은 전투훈련의 Mechanisms다.
        this.solidPixel = solidPixel ?? new Vector2(16,2424);
        mesh.MarkDynamic();
    }

    public void Begin(float w, float h, int density, bool repeat, Material material)
    {
        Size = new Vector2(w,h);
        dx = 2 / w;
        dy = -2 / h;
        Local = Matrix4x4.identity;
        Opacity = 1;
        count = 0;
        var plate = material.GetTexture("_Plate");
        var parts = material.GetTexture("_Parts");
        plateUnit = new Vector2(1f/plate.width,1f/plate.height);
        partUnit = new Vector2(1f/parts.width,1f/parts.height);
        // 확대·축소 중에 매 프레임 새 텍스처를 만들지 않는다.
        int width = repeat ? Mathf.RoundToInt(w*density) : Mathf.Clamp(Mathf.CeilToInt(w*density/128)*128, 768, 1920);
        int height = repeat ? Mathf.RoundToInt(h*density) : Mathf.Clamp(Mathf.CeilToInt(h*density/128)*128, 432, 1080);
        if (Target != null && (Target.width != width || Target.height != height || repeating != repeat)) ReleaseTarget();
        if (Target == null)
        {
            repeating = repeat;
            Target = new RenderTexture(width,height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear)
            {
                name = repeat ? "CombatParallax" : "CombatWall", hideFlags = HideFlags.DontSave,
                wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
        }
        if (!Target.IsCreated()) Target.Create();
    }

    public void Submit(CommandBuffer commands, Material material, string tex, string filter, float radius)
    {
        Upload();
        commands.SetRenderTarget(Target);
        commands.ClearRenderTarget(false,true,repeating ? Color.clear : new Color(.039f,.055f,.086f,1));
        commands.DrawMesh(mesh,Matrix4x4.identity,material,0,1);
        material.SetTexture(tex,Target);
        if (radius <= 0f)
        {
            // 시차형 방에서 쓰던 재질을 재사용해도 이웃 텍셀의 가중치가 남지 않게 한다.
            material.SetVector(filter,new Vector4(0,0,1,0));
            return;
        }
        // 시안의 1536×864(60px/칸) 반경을 현재 층의 텍셀 단위로 바꾼다.
        float sigma = Mathf.Max(.1f,radius * Target.height / (60 * Size.y));
        float a = Mathf.Exp(-.5f/(sigma*sigma)), b = a*a*a*a;
        float weight = 1/(1+2*(a+b)), step = (a+2*b)/(a+b);
        material.SetVector(filter,new Vector4(step/Target.width,step/Target.height,weight,weight*(a+b)));
    }

    void Upload()
    {
        if (reserved < corners.Length)
        {
            reserved = corners.Length;
            int size = reserved/4*6;
            mesh.SetVertexBufferParams(reserved,Attributes);
            mesh.SetIndexBufferParams(size,IndexFormat.UInt32);
            var order = new uint[size];
            for (uint quad=0,i=0; i<size; quad+=4)
            {
                order[i++]=quad; order[i++]=quad+1; order[i++]=quad+2;
                order[i++]=quad; order[i++]=quad+2; order[i++]=quad+3;
            }
            mesh.SetIndexBufferData(order,0,0,size,Silent);
            mesh.subMeshCount = 1;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 3);
        }
        if (count > 0) mesh.SetVertexBufferData(corners,0,0,count,0,Silent);
        mesh.SetSubMesh(0,new SubMeshDescriptor(0,count/4*6) { vertexCount = count },Silent);
    }

    public void Plate(CombatScenery.Mark cmd)
    {
        var uv = new Rect(cmd.u*plateUnit.x,cmd.v*plateUnit.y,cmd.w*plateUnit.x,cmd.h*plateUnit.y);
        Quad(cmd.x,cmd.y,cmd.sx,cmd.sy,uv,Color.white,0);
    }

    public void WallPanel(float w,float h,float start=0,float height=1)
        => Quad(0,0,w,h,new Rect(0,start,1,height),Color.white,0);

    public void Stamp(CombatScenery.Slice item, float x, float y, float w, float h, float alpha=1, Rect? clip=null)
    {
        var uv = new Rect(item.u*partUnit.x,item.v*partUnit.y,item.w*partUnit.x,item.h*partUnit.y);
        if (clip.HasValue)
        {
            var r = clip.Value;
            float left = Mathf.Max(r.xMin,x), top = Mathf.Max(r.yMin,y);
            float right = Mathf.Min(r.xMax,x+w), bottom = Mathf.Min(r.yMax,y+h);
            if (left>=right || top>=bottom) return;
            uv = new Rect(uv.x+uv.width*(left-x)/w,uv.y+uv.height*(top-y)/h,
                uv.width*(right-left)/w,uv.height*(bottom-top)/h);
            x=left; y=top; w=right-left; h=bottom-top;
        }
        Quad(x,y,w,h,uv,new Color(1,1,1,alpha),1);
    }

    public void Fill(float x,float y,float w,float h,Color c)
        => Quad(x,y,w,h,new Rect(solidPixel*partUnit,Vector2.zero),c,1);

    public void Glow(float x,float y,float w,float h,Color c)
        => Quad(x-w,y-h,w*2,h*2,new Rect(40*partUnit.x,2346*partUnit.y,168*partUnit.x,168*partUnit.y),c,2);

    public void Line(float x,float y,float endX,float endY,float width, Color c)
    {
        var old = Local;
        float vx=endX-x, vy=endY-y;
        float length=Mathf.Sqrt(vx*vx+vy*vy);
        if (length < .0001f) return;
        Matrix4x4 m=Matrix4x4.identity;
        m.m00=m.m11=vx/length; m.m10=vy/length; m.m01=-m.m10;
        m.m03=x; m.m13=y;
        Local*=m;
        Fill(-.005f,-width/2,length+.01f,width,c);
        Local=old;
    }

    void Quad(float x,float y,float w,float h,Rect uv,Color color,int source)
    {
        color.a *= Opacity;
        if (color.a <= 0) return;
        if (count+4 > corners.Length) Array.Resize(ref corners,corners.Length*2);
        Color32 c=color;
        Point(x,y,uv.x,uv.y,source,c);
        Point(x+w,y,uv.xMax,uv.y,source,c);
        Point(x+w,y+h,uv.xMax,uv.yMax,source,c);
        Point(x,y+h,uv.x,uv.yMax,source,c);
    }

    void Point(float x,float y,float u,float v,int source,Color32 c)
    {
        var p=Local.MultiplyPoint3x4(new Vector3(x,y,0));
        ref var corner=ref corners[count++];
        corner.position=new Vector3(p.x*dx-1,p.y*dy+1,0);
        corner.color=c;
        corner.uv=new Vector3(u,1-v,source);
    }

    public void ReleaseTarget()
    {
        if (Target==null) return;
        Target.Release();
        CombatScenery.Discard(Target);
        Target=null;
    }

    public void Dispose()
    {
        ReleaseTarget();
        CombatScenery.Discard(mesh);
    }
}
