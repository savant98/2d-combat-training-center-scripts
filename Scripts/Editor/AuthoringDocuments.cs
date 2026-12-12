using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;

// Unity가 저장하면서 자동으로 바꾼 무관한 YAML 문서는 원문을 유지한다.
// 변경 전과 단순 재저장 결과를 먼저 확보한 제작 도구에서만 사용한다.
public static class AuthoringDocuments
{
    public static string ResavePrefab(string path)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        byte[] original = File.ReadAllBytes(path);
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            try { PrefabUtility.SaveAsPrefabAsset(root, path); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return File.ReadAllText(path);
        }
        finally
        {
            File.WriteAllBytes(path, original);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }

    public static string KeepIntendedDocuments(string path, string before, string resaved)
    {
        string after = File.ReadAllText(path);
        var (header, beforeDocs, beforeOrder) = SplitDocuments(before);
        var (_, resavedDocs, _) = SplitDocuments(resaved);
        var (_, afterDocs, afterOrder) = SplitDocuments(after);
        var merged = new StringBuilder(header);
        int restored = 0, kept = 0, added = 0, removed = 0;
        foreach (long id in beforeOrder)
        {
            string original = beforeDocs[id];
            if (!afterDocs.TryGetValue(id, out string now))
            {
                if (!resavedDocs.ContainsKey(id)) { merged.Append(original); restored++; }
                else removed++;
                continue;
            }
            bool intended = !resavedDocs.TryGetValue(id, out string plain) || now != plain;
            if (intended) { merged.Append(now); if (now != original) kept++; continue; }
            if (now != original) restored++;
            merged.Append(original);
        }
        foreach (long id in afterOrder)
        {
            if (beforeDocs.ContainsKey(id)) continue;
            if (resavedDocs.TryGetValue(id, out string plain) && plain == afterDocs[id]) { restored++; continue; }
            merged.Append(afterDocs[id]);
            added++;
        }
        File.WriteAllText(path, merged.ToString());
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        return $"문서: 새로 만든 것 {added}개, 고친 것 {kept}개, 지운 것 {removed}개, 원문으로 되돌린 것 {restored}개";
    }

    public static (string header, Dictionary<long, string> documents, List<long> order) SplitDocuments(string text)
    {
        var matches = Regex.Matches(text, @"(?m)^--- !u!\d+ &(-?\d+)");
        var documents = new Dictionary<long, string>();
        var order = new List<long>();
        for (int i = 0; i < matches.Count; i++)
        {
            int start = matches[i].Index, end = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
            long id = long.Parse(matches[i].Groups[1].Value);
            documents[id] = text.Substring(start, end - start);
            order.Add(id);
        }
        return (matches.Count > 0 ? text.Substring(0, matches[0].Index) : text, documents, order);
    }
}
