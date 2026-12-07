namespace PG;

/// <summary>Управление игры. Такой struct редактор пишет сам по вкладке «Управление».</summary>
public interface IGameInput<TSelf> where TSelf : struct, IGameInput<TSelf>
{
    static abstract TSelf Read(InputActions actions);
}

/// <summary>Управление в этом кадре. Системы читают его по ссылке из любых потоков.</summary>
public static class InputValue<T> where T : struct, IGameInput<T>
{
    public static T Current;
}
