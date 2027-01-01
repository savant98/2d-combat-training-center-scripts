using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>공동 연출 중에만 세계 카메라를 따로 렌더링한다. 호스트의 UI, 바탕 화면과 파일은 사용하지 않는다.</summary>
internal sealed class CoopCinema : IDisposable
{
    const int Width = 960, Height = 540, Limit = 160000;
    readonly RawImage output;
    RenderTexture stage;
    Camera lens;
    Texture2D encoder, decoded;
    bool busy, disposed, unsupported;
    int epoch, latest;
    float next, validUntil;

    internal CoopCinema(RawImage output) => this.output = output;
    public bool Visible => output != null && output.gameObject.activeSelf;

    public void Render(Camera source, int shot, int number, Action<int,int,byte[]> publish)
    {
        if (disposed || busy || unsupported || source == null || shot == 0 || Time.realtimeSinceStartup < next
            || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !SystemInfo.supportsAsyncGPUReadback) return;
        if (stage == null)
        {
            stage = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            stage.Create();
            lens = new GameObject("CoopCutsceneCamera").AddComponent<Camera>();
            lens.enabled = false;
            encoder = new Texture2D(Width,Height,TextureFormat.RGBA32,false);
        }
        lens.CopyFrom(source);
        lens.enabled = false;
        lens.transform.SetPositionAndRotation(source.transform.position,source.transform.rotation);
        lens.cullingMask &= ~(1 << LayerMask.NameToLayer("UI"));
        lens.rect = new Rect(0,0,1,1);
        var cameraData = lens.GetUniversalAdditionalCameraData();
        if (source.TryGetComponent<UniversalAdditionalCameraData>(out var original))
        {
            cameraData.renderPostProcessing = original.renderPostProcessing;
            cameraData.volumeLayerMask = original.volumeLayerMask;
            cameraData.renderShadows = original.renderShadows;
        }
        var request = new UniversalRenderPipeline.SingleCameraRequest { destination = stage };
        if (!RenderPipeline.SupportsRenderRequest(lens, request)) { unsupported = true; return; }
        RenderPipeline.SubmitRenderRequest(lens, request);
        busy = true;
        next = Time.realtimeSinceStartup + 1f / 24;
        AsyncGPUReadback.Request(stage,0,TextureFormat.RGBA32, result =>
        {
            busy = false;
            if (disposed) { ReleaseStage(); return; }
            if (result.hasError) { unsupported = true; return; }
            encoder.LoadRawTextureData(result.GetData<byte>());
            byte[] pixels = encoder.EncodeToJPG(78);
            if (pixels.Length > Limit) pixels = encoder.EncodeToJPG(48);
            if (pixels.Length > Limit) return;
#if !CTC_LOCAL_TEST
            next = Mathf.Max(next,Time.realtimeSinceStartup + pixels.Length / 650000f);
#endif
            publish(shot,number,pixels);
        });
    }

    public void SetShot(int id)
    {
        if (id == epoch) return;
        epoch = id;
        latest = 0;
        if (output != null) output.gameObject.SetActive(false);
    }

    public void Receive(BinaryReader r)
    {
        int id = r.ReadInt32(), number = r.ReadInt32();
        if (output == null || epoch == 0 || epoch != id || number <= latest) return;
        int size = (int)(r.BaseStream.Length - r.BaseStream.Position);
        if (size < 20 || size > Limit) return;
        byte[] bytes = r.ReadBytes(size);
        if (!MatchesSize(bytes)) return;
        if (decoded == null) decoded = new Texture2D(Width,Height,TextureFormat.RGB24,false);
        if (!decoded.LoadImage(bytes,false)) return;
        latest = number;
        validUntil = Time.realtimeSinceStartup + .4f;
        output.texture = decoded;
        output.gameObject.SetActive(true);
    }

    // Unity 인코더가 보낸 기준선 JPEG의 크기를 디코딩 전에 확인한다.
    static bool MatchesSize(byte[] b)
    {
        if (b[0] != 255 || b[1] != 216) return false;
        for (int p=2; p+10<b.Length;)
        {
            if (b[p] != 255) return false;
            int tag=b[p+1], len=b[p+2]*256+b[p+3];
            if (len < 2 || p+len+2 > b.Length) return false;
            if (tag == 192) return len >= 11 && b[p+5]*256+b[p+6] == Height && b[p+7]*256+b[p+8] == Width;
            if (tag != 196 && tag != 219 && tag != 221 && tag != 254 && (tag < 224 || tag > 239)) return false;
            p += len + 2;
        }
        return false;
    }

    public void Refresh()
    {
        if (Visible && Time.realtimeSinceStartup > validUntil) output.gameObject.SetActive(false);
    }

    void ReleaseStage()
    {
        if (stage != null) { stage.Release(); Object.Destroy(stage); }
    }

    public void Dispose()
    {
        disposed = true;
        if (output != null) { output.texture = null; output.gameObject.SetActive(false); }
        if (lens != null) Object.Destroy(lens.gameObject);
        if (!busy) ReleaseStage();
        if (decoded != null) Object.Destroy(decoded);
        if (encoder != null) Object.Destroy(encoder);
    }
}
