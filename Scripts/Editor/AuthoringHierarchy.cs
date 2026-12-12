using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

// 생성 도구 전용. 직접 편집한 자식이 없는 생성 영역에서만 Fresh를 쓴다.
public static class AuthoringHierarchy
{
    // 같은 이름과 허용된 컴포넌트만 있는 자식을 재사용한다. 다른 구성은 기존 도구처럼 교체한다.
    public static Transform Fresh(Transform parent, string name, params Type[] allowed)
    {
        var found = parent.Find(name);
        if (found != null)
        {
            bool clean = found.GetComponents<Component>().All(c => c != null && (c is Transform || allowed.Any(a => a.IsInstanceOfType(c))));
            if (clean) return found;
            UnityEngine.Object.DestroyImmediate(found.gameObject);
        }
        var child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    public static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        Folder(path.Substring(0, slash));
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
