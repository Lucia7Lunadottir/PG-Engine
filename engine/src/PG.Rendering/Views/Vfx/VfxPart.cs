using PG.Core;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>Один узел Output: рисует частицы своей системы.</summary>
public sealed class VfxPart(GraphicsDevice device, Scene scene, VfxEffect effect, VfxRun run, VfxOutput output, ParticleStyle style, Mesh mesh, Material material) : ParticlePart(device, scene, style, mesh, material)
{
    private ComputeEffectShader? shader;

    public static string NameOf(VfxOutput output) => $"PgVfxOut{output.Id}";

    /// <summary>Частицы где-то здесь.</summary>
    public void Show(Vector3 at)
    {
        Shown = true;
        var reach = new Vector3(run.System.Spawn.Bounds);
        Around(at - reach, at + reach);
    }

    protected override void Fill(RenderDrawContext context)
    {
        var commands = context.CommandList;
        var values = effect.Values(commands);
        run.Simulate(context, values);
        var table = Table(run.Capacity);
        Orders.SetData(commands, (ReadOnlySpan<uint>)[(uint)Corners, 0, 0, 0, 0]);
        shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = NameOf(output), ThreadNumbers = new Int3(VfxRun.GroupSize, 1, 1) };
        var to = shader.Parameters;
        run.Tell(to, values);
        to.Set(PgVfxKeys.Count, new Vector4(run.Capacity, 0, 0, output.Stretch));
        to.Set(PgVfxKeys.Table, table);
        to.Set(PgVfxKeys.Orders, Orders);
        shader.ThreadGroupCounts = new Int3((run.Capacity + VfxRun.GroupSize - 1) / VfxRun.GroupSize, 1, 1);
        using (GpuParts.Measure(context, GpuParts.Vfx)) shader.Draw(context);
        commands.ResourceBarrierTransition(Orders, BarrierLayout.IndirectArgument);
        commands.ResourceBarrierTransition(table, BarrierLayout.ShaderResource);
    }
}

/// <summary>Весь граф на одном объекте.</summary>
public sealed class VfxEffect : IDisposable
{
    private readonly GraphicsDevice device;
    private readonly VfxGraph graph;
    private readonly LandHeights land;
    private readonly List<VfxRun> runs = [];
    private readonly List<VfxPart> parts = [];
    private readonly System.Numerics.Vector4[] own;
    private Buffer? table;
    private bool changed = true;

    /// <summary>make — сетка и краска для узла Output.</summary>
    public VfxEffect(GraphicsDevice device, Scene scene, VfxGraph graph, ComponentReader values, LandHeights land, Func<VfxOutput, (ParticleStyle, Mesh, Material)> make)
    {
        (this.device, this.graph, this.land) = (device, graph, land);
        own = [.. graph.Values.Select(v => Start(v, values))];
        foreach (var system in graph.Systems)
        {
            var run = new VfxRun(device, system, land);
            runs.Add(run);
            foreach (var output in system.Outputs)
            {
                var (style, mesh, material) = make(output);
                parts.Add(new VfxPart(device, scene, this, run, output, style, mesh, material));
            }
        }
    }

    /// <summary>Число графа с правкой этого объекта.</summary>
    private static System.Numerics.Vector4 Start(GraphValue v, ComponentReader values)
    {
        var plain = new System.Numerics.Vector3(v.Value.X, v.Value.Y, v.Value.Z);
        if (v.IsColor) return Linear(v.Name.Length > 0 ? values.Color(v.Name, plain) : plain);
        return values.Json(v.Name).ValueKind switch
        {
            _ when v.Name.Length == 0 => v.Value,
            System.Text.Json.JsonValueKind.Number => new(values.Float(v.Name, v.Value.X)),
            System.Text.Json.JsonValueKind.Array => new(values.Vector(v.Name, plain), 0),
            _ => v.Value,
        };
    }

    private static System.Numerics.Vector4 Linear(System.Numerics.Vector3 color)
    {
        var c = color.ToColor().ToLinear();
        return new(c.R, c.G, c.B, 1);
    }

    /// <summary>Код игры меняет число с этим именем. false — такого в графе нет.</summary>
    public bool Set(string name, System.Numerics.Vector4 value)
    {
        bool found = false;
        for (int i = 0; i < own.Length; i++)
        {
            if (graph.Values[i].Name != name || name.Length == 0) continue;
            own[i] = graph.Values[i].IsColor ? Linear(new(value.X, value.Y, value.Z)) : value;
            found = changed = true;
        }
        return found;
    }

    public void Restart() => runs.ForEach(r => r.Restart());

    public void Stop() => runs.ForEach(r => r.Playing = false);

    public void Play() => Restart();

    public void Send(string name) => runs.ForEach(r => r.Send(name));

    public void Step(in Matrix at, float delta)
    {
        land.Find(at.TranslationVector);
        foreach (var run in runs) run.Step(at, delta, own);
        foreach (var part in parts) part.Show(at.TranslationVector);
    }

    public void Hide()
    {
        foreach (var part in parts) part.Shown = false;
    }

    internal Buffer Values(CommandList commands)
    {
        if (table is null) table = Buffer.Structured.New(device, graph.Table(own));
        else if (changed)
        {
            table.SetData(commands, graph.Table(own));
            commands.ResourceBarrierTransition(table, BarrierLayout.ShaderResource);
        }
        changed = false;
        return table;
    }

    public void Dispose()
    {
        foreach (var part in parts) part.Dispose();
        foreach (var run in runs) run.Dispose();
        table?.Dispose();
        land.Dispose();
    }
}
