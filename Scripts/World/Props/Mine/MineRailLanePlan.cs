/// <summary>
/// 폐광 3차 G8: 조합 광차의 차선 계획(설계 A3 3.3.3). 앞장선 차량의 앞 축은 핀보다 최대 2.5칸 앞이라 갈림 마디를 핀보다 먼저 지난다.
/// 그 사이 탑승자가 ↑/↓를 바꿔도 핀이 앞 축과 같은 갈래로 가도록, 앞 축이 처음 만난 마디에서 고른 갈래(선로·자리·진행 부호)를 적어 둔다.
/// - 적기: 앞 축 탐침(MineCartConsist)이 처음 만나는 마디를 lane으로 고르고 Record한다. 이미 적힌 마디는 적힌 대로 간다.
/// - 쓰기: MineRailNetwork.Advance(계획 오버로드)가 마디에서 적힌 갈래를 따르고, 핀이 지난 마디의 기록은 지운다.
/// - 역주행: 조합 광차가 비우고 뒤 차량이 놓인 갈래(지나온 길)로 다시 채운다.
/// 짧은 큐(최대 Capacity개 — 가득 차면 가장 오래된 기록을 버린다). 할당 없음.
/// </summary>
public sealed class MineRailLanePlan
{
    public const int Capacity = 8;
    private readonly MineRailNetwork.Node[] nodes = new MineRailNetwork.Node[Capacity];
    private readonly MineRailCursor[] choices = new MineRailCursor[Capacity];
    private int count;

    /// <summary>적힌 마디 수.</summary>
    public int Count => count;

    public void Clear()
    {
        for (int i = 0; i < count; i++) { nodes[i] = null; choices[i] = default; }
        count = 0;
    }

    /// <summary>마디 node에 적힌 갈래(마디 자리의 선로 위 커서). 없으면 false.</summary>
    public bool TryGet(MineRailNetwork.Node node, out MineRailCursor choice)
    {
        for (int i = 0; i < count; i++)
            if (nodes[i] == node) { choice = choices[i]; return true; }
        choice = default;
        return false;
    }

    /// <summary>마디 node에서 고른 갈래를 적는다(이미 있으면 덮는다).</summary>
    public void Record(MineRailNetwork.Node node, MineRailCursor choice)
    {
        if (node == null || !choice.IsValid) return;
        for (int i = 0; i < count; i++)
            if (nodes[i] == node) { choices[i] = choice; return; }
        if (count == Capacity) RemoveAt(0);
        nodes[count] = node;
        choices[count] = choice;
        count++;
    }

    /// <summary>마디 node의 기록을 지운다(핀이 지났다). 지웠으면 true.</summary>
    public bool Remove(MineRailNetwork.Node node)
    {
        for (int i = 0; i < count; i++)
            if (nodes[i] == node) { RemoveAt(i); return true; }
        return false;
    }

    private void RemoveAt(int index)
    {
        for (int i = index + 1; i < count; i++) { nodes[i - 1] = nodes[i]; choices[i - 1] = choices[i]; }
        count--;
        nodes[count] = null;
        choices[count] = default;
    }
}
