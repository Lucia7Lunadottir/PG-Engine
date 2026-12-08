using System.Text.Json;

namespace PG.EditorHost;

/// <summary>Что движок умеет по просьбе редактора: имя сообщения -> что сделать. Новая просьба = новая строка On, без switch. Список — docs/PROTOCOL.md.</summary>
public sealed class Commands
{
    private readonly Dictionary<string, Action<JsonElement>> known = [];

    /// <summary>У одного сообщения может быть несколько слушателей: сработают по очереди.</summary>
    public void On(string type, Action<JsonElement> action) => known[type] = known.TryGetValue(type, out var before) ? before + action : action;

    /// <summary>Незнакомое сообщение — не ошибка: игре незачем знать всё, что знает редактор.</summary>
    public void Run(string type, JsonElement message)
    {
        if (known.TryGetValue(type, out var action)) action(message);
    }
}
