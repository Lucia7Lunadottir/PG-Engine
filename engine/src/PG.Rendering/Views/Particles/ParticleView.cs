using PG.Core;
using PG.Emitters;
using PG.Rendering.Assets;
using Stride.Core;
using Stride.Engine;
using Stride.Graphics;

namespace PG.Rendering.Views;

/// <summary>Отметка на объекте: отсюда летят частицы.</summary>
public sealed class ParticleMark : ActivableEntityComponent
{
    /// <summary>Пустой конструктор требует Stride.</summary>
    public ParticleMark() { }

    internal ParticleMark(IParticles field, ParticleSettings look) => (Field, Look) = (field, look);

    [DataMemberIgnore] internal IParticles Field { get; } = null!;
    [DataMemberIgnore] internal ParticleSettings Look { get; } = null!;
    [DataMemberIgnore] internal bool Shown;

    /// <summary>В редакторе: источник без Play On Awake сейчас играет, потому что выделен.</summary>
    [DataMemberIgnore] internal bool Previewed;
}

/// <summary>Компонент ParticleSystem.</summary>
public sealed class ParticleView(GraphicsDevice device, Scene scene, AssetLibrary assets, Primitives primitives) : IComponentView
{
    private readonly List<ParticleMark> live = [];

    public string Component => "ParticleSystem";

    /// <summary>Игра идёт, а не режим редактирования.</summary>
    public bool InGame { get; set; }

    /// <summary>
    /// Режим редактирования: выделен ли объект (или его родитель). Источник без Play On Awake сам не начинает ни в игре,
    /// ни в «Сцене» редактора (её 15.12: «запуск программы запускает частицы»); в «Сцене» он играет, пока выделен.
    /// </summary>
    public Func<Entity, bool> Chosen { get; set; } = static _ => false;

    /// <summary>Где камера: прозрачные сортируются по расстоянию до неё.</summary>
    public System.Numerics.Vector3 Eye { get; set; }

    /// <summary>Во что ударяются частицы; даёт идущая игра.</summary>
    public ParticleHit? Hit { get; set; }

    /// <summary>Объект по имени-номеру: кого родить, когда частица исчезла.</summary>
    public Func<string, Entity?> Find { get; set; } = static _ => null;

    public void Show(Entity entity, ComponentReader c)
    {
        if (Quality.Now.Particles <= 0) return;
        var look = ParticleSettings.Read(c, Quality.Now.Particles);
        var style = look.Look switch { ParticleShape.Horizontal => ParticleStyle.Horizontal, ParticleShape.Mesh => ParticleStyle.Mesh, _ => ParticleStyle.Billboard };
        var mesh = style == ParticleStyle.Mesh ? ParticlePart.Copy(device, assets.Model(look.Model)?.Parts.FirstOrDefault()?.Levels[^1] ?? primitives.Get("Cube")) : ParticlePart.Square(device);
        var paint = ParticlePart.Paint(device, look.Additive, assets.Picture(look.Texture), style);
        IParticles field = look.Gpu ? new GpuParticles(device, scene, look, style, mesh, paint, () => Hit) : new CpuParticles(device, scene, look, style, mesh, paint, () => Hit, () => Eye);
        var mark = new ParticleMark(field, look);
        entity.Add(mark);
        live.Add(mark);
    }

    /// <summary>Источник объекта; null — нет или его считает видеокарта.</summary>
    public static Emitter? EmitterOf(Entity? entity) => entity?.Get<ParticleMark>()?.Field is CpuParticles cpu ? cpu.Emitter : null;

    /// <summary>Запустить сначала: и те, что считает процессор, и те, что видеокарта.</summary>
    public static void Play(Entity? entity) => entity?.Get<ParticleMark>()?.Field.Play();

    /// <summary>Новых не рождать; те, что есть, долетят.</summary>
    public static void Stop(Entity? entity) => entity?.Get<ParticleMark>()?.Field.Stop();

    /// <summary>Все частицы сцены — сначала: кнопка «Заново» над «Сценой».</summary>
    public void RestartAll() => live.ForEach(mark => mark.Field.Restart());

    /// <summary>Перед кадром. delta — сколько прошло в игре: на паузе ноль.</summary>
    public void Update(float delta)
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var mark = live[i];
            if (mark.Entity is not { } entity)
            {
                mark.Field.Dispose();
                live.RemoveAt(i);
                continue;
            }
            bool shown = mark.Enabled && entity.InScene();
            if (!shown) mark.Field.Hide();
            else
            {
                if (!mark.Shown) Begin(mark);
                Preview(mark, entity);
                if (mark.Look.Shape == EmitterShape.Mesh && mark.Field is CpuParticles { Emitter.Surface: null } cpu)
                    cpu.Emitter.Surface = Surface(entity, mark.Look);
                entity.Transform.UpdateWorldMatrix();
                mark.Field.Step(entity.Transform.WorldMatrix, delta);
                Breed(mark);
            }
            mark.Shown = shown;
        }
    }

    /// <summary>
    /// Поверхность для Shape = Mesh: модель этого объекта (с его позой — частицы рождаются на двигающемся теле) или модель
    /// из файла MeshModel (стоит). null — модели ещё нет (объект только что появился): спросим в следующем кадре.
    /// </summary>
    private IEmitSurface? Surface(Entity entity, ParticleSettings look)
    {
        if (look.MeshFrom == "Model")
            return assets.Model(look.MeshModel) is { } file ? new MeshEmitSurface(file.Pieces.Value, static () => null) : null;
        if (entity.Get<Animation.BatchedModel>() is not { } own) return null;
        return new MeshEmitSurface(own.File.Pieces.Value, own.File.Moves && own.File.Poses is not null ? () => own.Pose : static () => null);
    }

    /// <summary>Появился впервые или копия префаба появилась снова.</summary>
    private void Begin(ParticleMark mark)
    {
        mark.Field.Restart();
        if (!mark.Look.PlayOnAwake) mark.Field.Stop();      // не велено начинать самому: ни в игре, ни в «Сцене» редактора
        mark.Previewed = false;
    }

    /// <summary>В «Сцене» редактора источник без Play On Awake играет, пока его объект выделен: так его видно и настраивают.</summary>
    private void Preview(ParticleMark mark, Entity entity)
    {
        if (InGame || mark.Look.PlayOnAwake) return;
        bool chosen = Chosen(entity);
        if (chosen == mark.Previewed) return;
        mark.Previewed = chosen;
        if (chosen) mark.Field.Play();
        else mark.Field.Stop();
    }

    /// <summary>Частицы исчезли: на их месте появляются другие.</summary>
    private void Breed(ParticleMark mark)
    {
        if (mark.Field is not CpuParticles { Emitter.Dead.Count: > 0 } cpu || EmitterOf(Find(mark.Look.OnDeath)) is not { } child || child == cpu.Emitter)
            return;
        foreach (var (place, _) in cpu.Emitter.Dead) child.Emit(mark.Look.OnDeathCount, place);
    }

    /// <summary>Лампы всех светящихся частиц (CastLight) — в into.</summary>
    public void Lights(List<(System.Numerics.Vector3 Place, System.Numerics.Vector3 Color, float Range)> into)
    {
        foreach (var mark in live)
            if (mark.Shown && mark.Look.Light > 0 && mark.Entity is { } entity)
                mark.Field.Lights(entity.Transform.WorldMatrix, into);
    }
}
