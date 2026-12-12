// 인터페이스로 보관한 Unity 객체는 파괴된 뒤에도 일반 null 비교를 통과한다.
// 순수 C# 데이터 원본은 그대로 사용하고 파괴된 컴포넌트 참조만 해제한다.
internal static class DungeonViewSource
{
    internal static bool IsAlive<T>(ref T source) where T : class
    {
        if (source is UnityEngine.Object obj && obj == null) source = null;
        return source != null;
    }
}
