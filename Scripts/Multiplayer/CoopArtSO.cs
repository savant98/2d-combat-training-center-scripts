using System.Collections.Generic;
using UnityEngine;

/// <summary>양쪽 빌드가 공유하는 외형 사전. 수신한 번호로 게임 로직을 생성하지 않는다.</summary>
public sealed class CoopArtSO : ScriptableObject
{
    public Renderer[] sources;
    public FeedbackDataSO[] feedback;
    public AudioClip[] clips;
    readonly Dictionary<Object, int> media = new();
    public int Index(Object asset)
    {
        if (asset == null) return -1;
        if (media.Count == 0)
        {
            for (int i=0; i<(feedback?.Length ?? 0); i++) if (feedback[i] != null) media[feedback[i]] = i;
            for (int i=0; i<(clips?.Length ?? 0); i++) if (clips[i] != null) media[clips[i]] = i;
        }
        return media.TryGetValue(asset,out int index) ? index : -1;
    }
    readonly Dictionary<string, ushort> ids = new();
    public static string Key(Renderer r)
    {
        if (r == null || r.sharedMaterial == null) return null;
        var material = r.sharedMaterial.name.Replace(" (Instance)", "");
        if (r is SpriteRenderer sprite && sprite.sprite != null) return "S/" + sprite.sprite.name + "/" + material;
        if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null)
            return "M/" + f.sharedMesh.name.Replace(" Instance", "") + "/" + material;
        return null;
    }

    public bool Lookup(Renderer r, out ushort id)
    {
        if (ids.Count == 0)
            for (int i = 0; i < sources.Length; i++)
                if (Key(sources[i]) is string name) ids.TryAdd(name, (ushort)i);
        id = 0;
        return Key(r) is string key && ids.TryGetValue(key, out id);
    }
}
