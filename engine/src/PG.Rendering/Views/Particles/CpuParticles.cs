using PG.Emitters;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering.Views;

/// <summary>Источник частиц, который умеет показать себя.</summary>
public interface IParticles : IDisposable
{
    bool Over { get; }

    void Restart();

    /// <summary>Запустить сначала.</summary>
    void Play();

    /// <summary>Новых не рождать; те, что есть, долетят.</summary>
    void Stop();

    void Hide();

    void Step(in Matrix at, float delta);

    /// <summary>Лампы частиц: где, какого цвета с силой, докуда.</summary>
    void Lights(in Matrix at, List<(System.Numerics.Vector3 Place, System.Numerics.Vector3 Color, float Range)> into);
}

/// <summary>Частицы, которые считает процессор: ударяются о мир, оставляют следы, рождают другие.</summary>
public sealed class CpuParticles : IParticles
{
    private sealed class Part(GraphicsDevice device, Scene scene, ParticleStyle style, Mesh mesh, Material material) : ParticlePart(device, scene, style, mesh, material)
    {
        private ParticleRows[] rows = new ParticleRows[64];
        private int count;

        public Span<ParticleRows> Room(int wanted)
        {
            if (wanted > rows.Length) rows = new ParticleRows[Math.Max(wanted, rows.Length * 2)];
            count = wanted;
            return rows;
        }

        private float[] far = [];

        /// <summary>Прозрачные рисуются от дальних к ближним, иначе дальняя легла бы поверх ближней.</summary>
        public void Sort(System.Numerics.Vector3 eye)
        {
            if (far.Length < count) far = new float[rows.Length];
            for (int i = 0; i < count; i++) far[i] = -(rows[i].Place - eye).LengthSquared();
            Array.Sort(far, rows, 0, count);
        }

        public void Show(Vector3 low, Vector3 high)
        {
            Shown = count > 0;
            Around(low, high);
        }

        protected override void Fill(RenderDrawContext context)
        {
            var table = Table(rows.Length);
            Orders.SetData(context.CommandList, (ReadOnlySpan<uint>)[(uint)Corners, (uint)count, 0, 0, 0]);
            if (count > 0)
                table.SetData(context.CommandList, System.Runtime.InteropServices.MemoryMarshal.Cast<ParticleRows, System.Numerics.Vector4>(rows.AsSpan(0, count)));
            context.CommandList.ResourceBarrierTransition(Orders, BarrierLayout.IndirectArgument);
            context.CommandList.ResourceBarrierTransition(table, BarrierLayout.ShaderResource);
        }
    }

    private readonly Part main;
    private readonly Part? trails;
    private readonly Func<ParticleHit?> hit;
    private readonly Func<System.Numerics.Vector3> eye;
    private readonly bool sorted, hidden;

    /// <summary>hit — во что ударяются; null — пока не во что: игра стоит. eye — где камера.</summary>
    public CpuParticles(GraphicsDevice device, Scene scene, ParticleSettings look, ParticleStyle style, Mesh mesh, Material material, Func<ParticleHit?> hit, Func<System.Numerics.Vector3> eye)
    {
        (this.hit, this.eye, sorted, hidden) = (hit, eye, !look.Additive, look.Look == ParticleShape.None);
        Emitter = new Emitter(look);
        main = new Part(device, scene, style, mesh, material);
        if (look.Trails)
            trails = new Part(device, scene, ParticleStyle.Trail, ParticlePart.Square(device), ParticlePart.Paint(device, look.Additive, null, ParticleStyle.Trail));
    }

    public Emitter Emitter { get; }

    public bool Over => Emitter.Over;

    public void Restart() => Emitter.Restart();

    public void Play() => Emitter.Play();

    public void Stop() => Emitter.Stop();

    public void Hide()
    {
        main.Shown = false;
        if (trails is not null) trails.Shown = false;
    }

    public void Step(in Matrix at, float delta)
    {
        var place = at.ToNumerics();
        Emitter.Step(place, delta, hit());
        var (low, high) = Emitter.Write(main.Room(Emitter.Count), place);
        Vector3 a = new(low.X, low.Y, low.Z), b = new(high.X, high.Y, high.Z);
        if (sorted) main.Sort(eye());
        if (hidden) main.Shown = false;
        else main.Show(a, b);
        if (trails is null) return;
        Emitter.WriteTrails(trails.Room(Emitter.TrailCount), place);
        trails.Show(a - new Vector3(5), b + new Vector3(5));
    }

    public void Lights(in Matrix at, List<(System.Numerics.Vector3 Place, System.Numerics.Vector3 Color, float Range)> into) => Emitter.Lights(at.ToNumerics(), into);

    public void Dispose()
    {
        main.Dispose();
        trails?.Dispose();
    }
}
