namespace PG.EditorHost;

/// <summary>
/// «Назад» (Esc, B на геймпаде) достаётся кому-то одному, как в Unity: если открытое меню его примет (закроет панель
/// настроек), код игры эту клавишу не видит, пока её не отпустят. Иначе один Esc и закрывал бы панель, и ставил
/// или снимал паузу (действие Pause). Интерфейс клавишу видит как обычно.
/// </summary>
public sealed class BackGuard
{
    private static readonly string[] Keys = ["Key/Escape", "Pad/East"];

    private readonly float[] saved = new float[Keys.Length];
    private bool hiding;

    /// <summary>Перед шагом мира. uiTakesBack — открытое меню само примет «Назад».</summary>
    public void Hide(InputSnapshot now, bool uiTakesBack)
    {
        bool held = false;
        for (int index = 0; index < Keys.Length; index++)
        {
            saved[index] = now.Value(Keys[index]);
            held |= saved[index] > .5f;
        }
        if (!held) hiding = false;
        else if (uiTakesBack) hiding = true;            // нажали, пока меню может принять «Назад»: до отпускания — не игре
        if (!hiding) return;
        foreach (var key in Keys) now.Set(key, 0f);
    }

    /// <summary>После шага мира: интерфейс видит клавишу как есть.</summary>
    public void Restore(InputSnapshot now)
    {
        if (!hiding) return;
        for (int index = 0; index < Keys.Length; index++) now.Set(Keys[index], saved[index]);
    }
}
