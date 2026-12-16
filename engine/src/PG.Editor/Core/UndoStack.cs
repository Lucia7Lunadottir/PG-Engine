namespace PG.Editor.Core;

/// <summary>Один шаг истории Ctrl+Z: сделать (и повторить) и отменить.</summary>
public interface IUndoStep
{
    /// <summary>Название в меню «Правка»: «Отменить: …».</summary>
    string Text { get; }

    void Redo();

    void Undo();

    /// <summary>Склеить следующий шаг с этим (тащат мышью — сотня правок станет одной отменой). false — не склеивается.</summary>
    bool Absorb(IUndoStep next);
}

/// <summary>
/// История Ctrl+Z документа (перенос с QUndoStack, которым пользовался Python-редактор): шаги, склейка подряд идущих,
/// пачки (BeginMacro/EndMacro — много правок как одна отмена) и метка «сохранено» (IsClean).
/// </summary>
public sealed class UndoStack
{
    private readonly List<IUndoStep> steps = [];
    private readonly Stack<Macro> open = new();
    private int index;                  // сколько шагов сделано: steps[..index]
    private int clean;                  // index в момент сохранения; -1 — сохранённое состояние ушло из истории

    /// <summary>Поменялось «сохранено / не сохранено» — заголовок окна, звёздочка.</summary>
    public event Action<bool>? CleanChanged;

    /// <summary>Сколько шагов в истории (QUndoStack.count).</summary>
    public int Count => steps.Count;

    /// <summary>Сколько шагов сделано (остальные можно повторить).</summary>
    public int Index => index;

    public bool CanUndo => index > 0 && open.Count == 0;

    public bool CanRedo => index < steps.Count && open.Count == 0;

    public string UndoText => CanUndo ? steps[index - 1].Text : "";

    public string RedoText => CanRedo ? steps[index].Text : "";

    public bool IsClean => index == clean;

    /// <summary>Сделать шаг и положить в историю; внутри пачки — в пачку. Что можно было повторить, пропадает.</summary>
    public void Push(IUndoStep step)
    {
        step.Redo();
        if (open.TryPeek(out var macro))
        {
            if (macro.Steps.Count == 0 || !macro.Steps[^1].Absorb(step)) macro.Steps.Add(step);
            return;
        }
        bool wasClean = IsClean;
        if (index < steps.Count)
        {
            steps.RemoveRange(index, steps.Count - index);
            if (clean > index) clean = -1;
        }
        // как QUndoStack: в сохранённое состояние не склеиваем — иначе «сохранено» пропало бы молча
        if (index > 0 && index != clean && steps[index - 1].Absorb(step))
        {
            Tell(wasClean);
            return;
        }
        steps.Add(step);
        index++;
        Tell(wasClean);
    }

    /// <summary>
    /// Начать пачку: всё до EndMacro — одна отмена (её текст — text). Пачки вкладываются. Как у QUndoStack: пачка ложится
    /// в историю сразу (Count растёт уже сейчас), и пустая пачка тоже остаётся шагом.
    /// </summary>
    public void BeginMacro(string text)
    {
        var macro = new Macro(text);
        if (open.TryPeek(out var outer))
        {
            outer.Steps.Add(macro);
            open.Push(macro);
            return;
        }
        bool wasClean = IsClean;
        if (index < steps.Count)
        {
            steps.RemoveRange(index, steps.Count - index);
            if (clean > index) clean = -1;
        }
        steps.Add(macro);
        index++;
        open.Push(macro);
        Tell(wasClean);
    }

    public void EndMacro() => open.Pop();

    public void Undo()
    {
        if (!CanUndo) return;
        bool wasClean = IsClean;
        steps[--index].Undo();
        Tell(wasClean);
    }

    public void Redo()
    {
        if (!CanRedo) return;
        bool wasClean = IsClean;
        steps[index++].Redo();
        Tell(wasClean);
    }

    /// <summary>Сохранили: это место истории — «как в файле».</summary>
    public void SetClean()
    {
        bool wasClean = IsClean;
        clean = index;
        Tell(wasClean);
    }

    /// <summary>Открыли другую сцену: истории нет.</summary>
    public void Clear()
    {
        bool wasClean = IsClean;
        steps.Clear();
        open.Clear();
        index = clean = 0;
        Tell(wasClean);
    }

    private void Tell(bool wasClean)
    {
        if (wasClean != IsClean) CleanChanged?.Invoke(IsClean);
    }

    /// <summary>Пачка шагов как один: отменяется с конца.</summary>
    private sealed class Macro(string text) : IUndoStep
    {
        public List<IUndoStep> Steps { get; } = [];

        public string Text => text;

        public void Redo()
        {
            foreach (var step in Steps) step.Redo();
        }

        public void Undo()
        {
            for (int i = Steps.Count - 1; i >= 0; i--) Steps[i].Undo();
        }

        public bool Absorb(IUndoStep next) => false;
    }
}
