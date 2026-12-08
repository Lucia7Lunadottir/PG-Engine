using System.Runtime.InteropServices;
using PG.Pages;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Interface;

/// <summary>Поля шейдера PgUi.</summary>
public static class PgUiKeys
{
    public static readonly ObjectParameterKey<Texture> Picture = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> Letters = ParameterKeys.NewObject<Texture>();
}

/// <summary>Рисует страницы поверх готовой картинки игры. Соседи с одной картинкой — один вызов.</summary>
public sealed class UiRenderer(GraphicsDevice device, EffectSystem effects, Func<string, Texture?> picture) : IUiMeasure
{
    /// <summary>Вершина. Порядок — как в шейдере PgUi.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex
    {
        public Vector4 Place;
        public Vector2 Uv;
        public Vector4 Color, Form, Kind, Edge, Cut;

        public static readonly VertexDeclaration Layout = new(
            new VertexElement("POSITION", 0, PixelFormat.R32G32B32A32_Float), new VertexElement("TEXCOORD", 0, PixelFormat.R32G32_Float), new VertexElement("COLOR", 0, PixelFormat.R32G32B32A32_Float),
            new VertexElement("FORM", 0, PixelFormat.R32G32B32A32_Float), new VertexElement("KIND", 0, PixelFormat.R32G32B32A32_Float),
            new VertexElement("EDGE", 0, PixelFormat.R32G32B32A32_Float), new VertexElement("CUT", 0, PixelFormat.R32G32B32A32_Float));
    }

    private readonly record struct Run(Texture? Picture, int Start, int Count);

    private readonly UiFont font = new(device);
    private readonly List<Run> runs = [];
    private Vertex[] vertices = new Vertex[256];
    private int count;
    private Vector2 screen;
    private float scale = 1;
    private Buffer? buffer;
    private EffectInstance? effect;
    private MutablePipelineState? pipeline;

    public float Advance(char letter, float size, bool bold) => font.Advance(letter, size, bold);

    public System.Numerics.Vector2 Picture(string name) => picture(name) is { } found ? new(found.Width, found.Height) : default;

    /// <summary>Начать кадр. scale — во сколько раз точка страницы больше точки экрана.</summary>
    public void Begin(Texture target, float pageScale)
    {
        (count, screen, scale) = (0, new Vector2(target.Width, target.Height), pageScale);
        runs.Clear();
    }

    public void Add(IReadOnlyList<UiDraw> draws)
    {
        for (int i = 0; i < draws.Count; i++)
        {
            var d = draws[i];
            if (d.Text.Length > 0) Text(d);
            else Box(d);
        }
    }

    private static Vector4 To(System.Numerics.Vector4 v) => new(v.X, v.Y, v.Z, v.W);

    private Vector4 Cut(UiBox c) => new(c.X * scale, c.Y * scale, c.Right * scale, c.Bottom * scale);

    private void Box(in UiDraw d)
    {
        var found = d.Image.Length > 0 ? picture(d.Image) : null;
        var (x, y, w, h) = (d.Box.X * scale, d.Box.Y * scale, d.Box.Width * scale, d.Box.Height * scale);
        if (w <= 0 || h <= 0) return;
        float radius = Math.Min(d.Radius * scale, Math.Min(w, h) / 2);
        Quad(found, x, y, w, h, 0, 0, 1, 1, To(d.Color), To(d.Color2), d.Across, new Vector4(radius, d.Border * scale, found is null ? 0 : 1, 0), To(d.BorderColor), Cut(d.Clip));
    }

    private void Text(in UiDraw d)
    {
        int size = Math.Max(1, (int)MathF.Round(d.FontSize * scale));
        float pen = d.Box.X * scale, line = MathF.Round((d.Box.Y + d.FontSize * .82f) * scale);
        var (color, cut) = (To(d.Color), Cut(d.Clip));
        foreach (char letter in d.Text)
        {
            var g = font.Glyph(letter, size, d.Bold);
            if (g.Width > 0)
                Quad(Same, MathF.Round(pen) + g.X, line + g.Y, g.Width, g.Height, g.U0, g.V0, g.U1, g.V1, color, color, false, new Vector4(0, 0, 2, 0), default, cut);
            pen += font.Advance(letter, d.FontSize, d.Bold) * scale;
        }
    }

    /// <summary>Картинка не важна: рисуется вместе с предыдущими.</summary>
    private Texture? Same => runs.Count > 0 ? runs[^1].Picture : null;

    private void Quad(Texture? image, float x, float y, float w, float h, float u0, float v0, float u1, float v1, in Vector4 a, in Vector4 b, bool across, Vector4 kind, Vector4 edge, Vector4 cut)
    {
        if (count + 6 > vertices.Length) Array.Resize(ref vertices, vertices.Length * 2);
        // у цветного прямоугольника картинки нет: ему подойдёт та, что уже выбрана
        if (runs.Count == 0 || (image is not null && runs[^1].Picture is { } now && now != image)) runs.Add(new Run(image, count, 0));
        else if (image is not null && runs[^1].Picture is null) runs[^1] = runs[^1] with { Picture = image };
        Vertex Corner(int cx, int cy, in Vector4 first, in Vector4 second) => new()
        {
            Place = new Vector4((x + w * cx) / screen.X * 2 - 1, 1 - (y + h * cy) / screen.Y * 2, 0, 1), Uv = new Vector2(cx == 0 ? u0 : u1, cy == 0 ? v0 : v1),
            Color = (across ? cx : cy) == 0 ? first : second, Form = new Vector4(w * (cx - .5f), h * (cy - .5f), w / 2, h / 2), Kind = kind, Edge = edge, Cut = cut,
        };
        Vertex lt = Corner(0, 0, a, b), rt = Corner(1, 0, a, b), lb = Corner(0, 1, a, b), rb = Corner(1, 1, a, b);
        vertices[count] = lt;
        vertices[count + 1] = rt;
        vertices[count + 2] = lb;
        vertices[count + 3] = rt;
        vertices[count + 4] = rb;
        vertices[count + 5] = lb;
        count += 6;
        runs[^1] = runs[^1] with { Count = runs[^1].Count + 6 };
    }

    /// <summary>Всё собрано: нарисовать.</summary>
    public void End(GraphicsContext context, Texture target)
    {
        if (count == 0) return;
        var commands = context.CommandList;
        effect ??= new EffectInstance(effects.LoadEffect("PgUi").WaitForResult());
        effect.UpdateEffect(device);
        if (buffer is null || buffer.ElementCount < vertices.Length)
        {
            buffer?.Dispose();
            buffer = Buffer.Vertex.New<Vertex>(device, vertices.Length, GraphicsResourceUsage.Dynamic);
        }
        buffer.SetData(commands, (ReadOnlySpan<Vertex>)vertices.AsSpan(0, count));
        effect.Parameters.Set(PgUiKeys.Letters, font.Texture(commands));
        commands.SetRenderTargetAndViewport(null, target);
        pipeline ??= new MutablePipelineState(device);
        pipeline.State.SetDefaults();
        pipeline.State.RootSignature = effect.RootSignature;
        pipeline.State.EffectBytecode = effect.Effect.Bytecode;
        pipeline.State.BlendState = BlendStates.NonPremultiplied;
        pipeline.State.DepthStencilState = DepthStencilStates.None;
        pipeline.State.RasterizerState = RasterizerStates.CullNone;
        pipeline.State.InputElements = Vertex.Layout.CreateInputElements();
        pipeline.State.PrimitiveType = PrimitiveType.TriangleList;
        pipeline.State.Output.CaptureState(commands);
        pipeline.Update();
        commands.SetPipelineState(pipeline.CurrentState);
        commands.SetVertexBuffer(0, buffer, 0, Marshal.SizeOf<Vertex>());
        foreach (var run in runs)
        {
            effect.Parameters.Set(PgUiKeys.Picture, run.Picture ?? device.GetSharedWhiteTexture());
            effect.Apply(context);
            commands.Draw(run.Count, run.Start);
        }
    }
}
