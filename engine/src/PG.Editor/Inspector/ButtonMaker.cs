using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>Кнопка компонента («Запечь свет», «Запечь навигацию»): выполняет команду редактора (do в components.json) для этого объекта.</summary>
internal sealed class ButtonMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["button"];

    public VisualElement Make(SchemaField f, FieldSlot slot)
    {
        var button = new Button(() => ExtensionHost.Current.Bridge.Call(f.Do, new() { ["id"] = slot.Owner.Id })) { text = EditorWords.Of($"button.{f.Do}") };
        button.AddToClassList("pg-action");
        return button;
    }
}
