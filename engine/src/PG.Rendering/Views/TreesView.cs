using PG.Core;
using PG.Core.Terrains;
using PG.Rendering.Animation;
using PG.Rendering.Assets;
using Stride.Core;
using Stride.Core.Mathematics;
using Stride.Engine;

namespace PG.Rendering.Views;

/// <summary>Отметка на объекте: здесь посажен лес.</summary>
public sealed class TreeMark : EntityComponent
{
    /// <summary>Пустой конструктор требует Stride.</summary>
    public TreeMark() { }

    internal TreeMark(IReadOnlyList<ResidentSet?> sets, List<TreePlace> places, float sink) => (Sets, Places, Sink) = (sets, places, sink);

    /// <summary>Набор копий на каждый вид дерева (строку Kinds); null — модели у вида нет.</summary>
    [DataMemberIgnore] internal IReadOnlyList<ResidentSet?> Sets { get; } = [];
    /// <summary>На сколько метров ствол уходит в землю.</summary>
    [DataMemberIgnore] public float Sink { get; }
    [DataMemberIgnore] internal Vector3 At;
    [DataMemberIgnore] internal int Land = -1;

    /// <summary>Деревья. Меняешь — позови Changed.</summary>
    [DataMemberIgnore] public List<TreePlace> Places { get; } = [];

    public void Changed() => Land = -1;

    /// <summary>Рассыпка: места считаются из правил заново, когда земля другая. null — места посажены руками (лес).</summary>
    [DataMemberIgnore] public Func<List<TreePlace>>? Grow { get; init; }

    /// <summary>Код игры срубил или посадил: дальше места живут как у леса и сами не пересчитываются.</summary>
    [DataMemberIgnore] public bool Kept { get; set; }

    private int grown = int.MinValue;

    /// <summary>Пересчитать рассыпку, если земля с прошлого раза другая.</summary>
    public void Refresh(int land)
    {
        if (Grow is not { } grow || Kept || grown == land) return;
        grown = land;
        Places.Clear();
        Places.AddRange(grow());
    }
}

/// <summary>
/// Компонент Trees: сколько угодно деревьев на земле, нескольких видов (Kinds — модель или префаб, PG.Core/Terrains/TreeKinds.cs).
/// Каждый вид — свой набор копий; кого рисовать, решает видеокарта.
/// </summary>
public sealed class TreesView(AssetLibrary assets, Func<ModelBatches> batches, TerrainView lands) : IComponentView
{
    private readonly List<TreeMark> live = [];

    public string Component => "Trees";

    /// <summary>Чужая отметка (рассыпка): рисовать так же, как лес.</summary>
    internal void Adopt(TreeMark mark) => live.Add(mark);

    /// <summary>Места рассыпки по нынешней земле: физике нужны раньше, чем кадр их нарисует.</summary>
    public void Ready(TreeMark mark) => mark.Refresh(lands.Version);

    /// <summary>Наборы копий по видам деревьев.</summary>
    internal List<ResidentSet?> SetsFor(ComponentReader c) => [.. TreeKinds.Of(c, assets.Prefab).Select(kind => SetFor(c, kind))];

    /// <summary>Набор копий одного вида: Material — на всё дерево, Materials — по частям (хвоя, ствол), как у MeshRenderer.</summary>
    private ResidentSet? SetFor(ComponentReader c, TreeKind kind)
    {
        if (assets.Model(kind.Model) is not { Poses: not null } file) return null;
        var slots = new ComponentReader(kind.Materials);
        // самый дальний уровень — impostor, по умолчанию у всех (её 08.12); выключить — Impostor = false
        var impostor = c.Bool("Impostor", true) ? assets.Impostors.For(file, assets.LooksOf(kind.Model, file, kind.Material, slots)) : null;
        return batches().Instances(file, assets.MaterialsOf(kind.Model, file, kind.Material, slots), c.Bool("Shadows", true), impostor);
    }

    public void Show(Entity entity, ComponentReader c)
    {
        var mark = new TreeMark(SetsFor(c), TreeData.Read(c.Text("Places", "")), c.Float("Sink", 0));
        entity.Add(mark);
        live.Add(mark);
    }

    /// <summary>Где стоит дерево в мире: на земле, а где её нет — на высоте самого объекта.</summary>
    public System.Numerics.Vector3 PlaceOf(Entity entity, in TreePlace tree, float sink)
    {
        var at = entity.Transform.WorldMatrix.TranslationVector;
        float x = at.X + tree.X, z = at.Z + tree.Z;
        return new(x, (lands.HeightAt(x, z) ?? at.Y) - sink * tree.Scale, z);
    }

    /// <summary>Перед кадром.</summary>
    public void Update()
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var mark = live[i];
            if (mark.Entity is not { } entity)
            {
                foreach (var gone in mark.Sets) gone?.Dispose();
                live.RemoveAt(i);
                continue;
            }
            if (mark.Sets.All(s => s is null)) continue;
            entity.Transform.UpdateWorldMatrix();
            var at = entity.Transform.WorldMatrix.TranslationVector;
            bool shown = entity.InScene();
            int now = shown ? lands.Version : -2;
            if (mark.Land != now || mark.At != at)
            {
                (mark.Land, mark.At) = (now, at);
                if (shown) mark.Refresh(now);
                Plant(entity, mark, shown);
            }
            foreach (var set in mark.Sets) set?.Refresh();
        }
    }

    /// <summary>Разложить деревья по наборам их видов. Вид, которого в списке больше нет, не рисуется.</summary>
    private void Plant(Entity entity, TreeMark mark, bool shown)
    {
        var byKind = mark.Sets.Select(_ => new List<MeshInstance>()).ToArray();
        if (shown)
            foreach (var tree in mark.Places)
                if (tree.KindIndex < byKind.Length)
                    byKind[tree.KindIndex].Add(new MeshInstance(PlaceOf(entity, tree, mark.Sink))
                    {
                        Rotation = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, tree.Turn),
                        Scale = new System.Numerics.Vector3(tree.Scale),
                    });
        for (int k = 0; k < byKind.Length; k++)
            mark.Sets[k]?.Replace([.. byKind[k]], byKind[k].Count);
    }
}
