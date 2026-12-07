using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>Кнопки, которые игрок поменял под себя.</summary>
public sealed class InputRebinds(InputActions actions)
{
    private const string Cancel = "Key/Escape";

    private Dictionary<string, string> changed = [];        // «действие|прежняя кнопка» -> новая
    private readonly HashSet<string> ignored = [];          // нажато ещё до начала: той же кнопкой открыли меню
    private (string Key, bool Pad)? waiting;

    /// <summary>Игрок поменял кнопки: пора сохранить <see cref="Text"/>.</summary>
    public event Action? Changed;

    /// <summary>Ждём, пока игрок нажмёт новую кнопку.</summary>
    public bool Waiting => waiting is not null;

    /// <summary>Что сохранить в файл. Испорченный файл пропускается.</summary>
    public string Text
    {
        get => JsonSerializer.Serialize(changed);
        set
        {
            try
            {
                changed = (JsonSerializer.Deserialize<Dictionary<string, string?>>(value) ?? []).Where(p => IsButton(p.Value ?? "")).ToDictionary(p => p.Key, p => p.Value!);
            }
            catch (JsonException)
            {
                changed = [];
            }
            actions.Reload();
        }
    }

    internal string Find(string action, string path) => changed.GetValueOrDefault($"{action}|{path}", path);

    /// <summary>part — сторона для четырёх клавиш: up, down, left, right; пусто — обычная кнопка.</summary>
    public void Start(string action, bool pad, string part)
    {
        var old = actions.Written(action).Select(b => new ComponentReader(b)).Where(b => b.Text("kind", "") == (part.Length > 0 ? "keys" : "control"))
            .Select(b => b.Text(part.Length > 0 ? part : "path", "")).FirstOrDefault(p => IsButton(p) && IsPad(p) == pad);
        if (old is null) return;
        waiting = ($"{action}|{old}", pad);
        ignored.Clear();
        ignored.UnionWith(actions.Now.Pressed);
    }

    public void Stop() => waiting = null;

    public void Reset()
    {
        waiting = null;
        changed = [];
        actions.Reload();
        Changed?.Invoke();
    }

    /// <summary>true — в этом кадре слушаем.</summary>
    internal bool Listen()
    {
        if (waiting is not { } w) return false;
        var pressed = actions.Now.Pressed.ToList();
        ignored.IntersectWith(pressed);
        var found = pressed.Where(p => !ignored.Contains(p)).ToList();
        if (found.Contains(Cancel)) waiting = null;
        else if (found.FirstOrDefault(p => IsButton(p) && IsPad(p) == w.Pad) is { } chosen)
        {
            waiting = null;
            changed[w.Key] = chosen;
            actions.Reload();
            Changed?.Invoke();
        }
        return true;
    }

    private static bool IsPad(string path) => path.StartsWith("Pad/", StringComparison.Ordinal);

    private static bool IsButton(string path) => path.Contains('/') && !InputBinding.IsMove(path);
}
