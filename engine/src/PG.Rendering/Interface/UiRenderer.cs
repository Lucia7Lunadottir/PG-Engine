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

    public float Advance(char letter, float size, bool bold, string face) => font.Advance(letter, size, bold, face);

    /// <summary>Откуда брать шрифты по имени; null — такого нет.</summary>
    public void UseFonts(Func<string, bool, byte[]?> files) => font.Files = files;

    public System.Numerics.Vector2 Picture(string name) => picture(name) is { } found ? new(found.Width, found.Height) : default;

    /// <summary>Начать кадр. scale — во сколько раз точка страницы больше точки экрана.</summary>
    public void Begin(Texture target, float pageScale)
    {
        (count, screen, scale) = (0, new Vector2(target.Width, target.Height), pageScale);
        runs.Clear();
    }

    private bool linearBlend;       // нынешний рисунок смешивается как в Unity (Kind.z + LinearMark)

    /// <summary>Прибавка к Kind.z: шейдер смешивает такой рисунок без браузерной поправки.</summary>
    private const float LinearMark = 4;

    public void Add(IReadOnlyList<UiDraw> draws)
    {
        for (int i = 0; i < draws.Count; i++)
        {
            var d = draws[i];
            int first = count;
            linearBlend = d.LinearBlend;
            if (d.Text.Length > 0) Text(d);
            else Box(d);
            if (d.Turn is { } turn) Turn(first, turn);
        }
    }

    /// <summary>Повернуть нарисованное на экране.</summary>
    private void Turn(int first, System.Numerics.Matrix3x2 turn)
    {
        for (int i = first; i < count; i++)
        {
            ref var place = ref vertices[i].Place;
            var at = System.Numerics.Vector2.Transform(new((place.X + 1) / 2 * screen.X / scale, (1 - place.Y) / 2 * screen.Y / scale), turn);
            (place.X, place.Y) = (at.X * scale / screen.X * 2 - 1, 1 - at.Y * scale / screen.Y * 2);
        }
    }

    private static Vector4 To(System.Numerics.Vector4 v) => new(v.X, v.Y, v.Z, v.W);

    private Vector4 Cut(UiBox c) => new(c.X * scale, c.Y * scale, c.Right * scale, c.Bottom * scale);

    /// <summary>Фигура целиком: её рисуют по частям, а скругление и рамка — общие.</summary>
    private readonly record struct Shape(Vector2 Middle, Vector2 Half, Vector4 Kind, Vector4 Edge, Vector4 Cut);

    private void Box(in UiDraw d)
    {
        var found = d.Image.Length > 0 ? picture(d.Image) : null;
        var (x, y, w, h) = (d.Box.X * scale, d.Box.Y * scale, d.Box.Width * scale, d.Box.Height * scale);
        if (w <= 0 || h <= 0) return;
        float radius = Math.Min(d.Radius * scale, Math.Min(w, h) / 2), soft = d.Soft * scale;
        var shape = new Shape(new Vector2(x + w / 2, y + h / 2), new Vector2(w, h) / 2, new Vector4(radius, d.Border * scale, found is null ? 0 : 1, soft), To(d.BorderColor), Cut(d.Clip));
        var color = To(d.Color);
        if (soft > 0)
            Cell(null, shape, x - soft, y - soft, x + w + soft, y + h + soft, default, color, color, color, color);
        else if (d.Gradient is { } g) Gradient(shape, g, d.Opacity, x, y, w, h);
        else if (found is not null && d.Slice > 0) Sliced(found, shape, d.Slice, d.SliceScale > 0 ? d.SliceScale : 1, x, y, w, h, color);
        else Cell(found, shape, x, y, x + w, y + h, To(d.Part), color, color, color, color);
    }

    /// <summary>Углы картинки не растягиваются: девять кусков.</summary>
    private void Sliced(Texture picture, in Shape shape, float border, float shrink, float x, float y, float w, float h, Vector4 color)
    {
        float onScreen = border / shrink * scale;          // кусок картинки — по её краю, на экране — меньше в shrink раз
        float u = Math.Min(.5f, border / picture.Width), v = Math.Min(.5f, border / picture.Height), bx = Math.Min(w / 2, onScreen), by = Math.Min(h / 2, onScreen);
        ReadOnlySpan<float> xs = [x, x + bx, x + w - bx, x + w], ys = [y, y + by, y + h - by, y + h], us = [0, u, 1 - u, 1], vs = [0, v, 1 - v, 1];
        for (int j = 0; j < 3; j++)
            for (int i = 0; i < 3; i++)
                Cell(picture, shape, xs[i], ys[j], xs[i + 1], ys[j + 1], new Vector4(us[i], vs[j], us[i + 1], vs[j + 1]), color, color, color, color);
    }

    private const int Mesh = 24;        // на столько клеток делится круглый и косой переход

    private void Gradient(in Shape shape, UiGradient g, float opacity, float x, float y, float w, float h)
    {
        var size = new System.Numerics.Vector2(w, h);
        Vector4 At(float u, float v)
        {
            var c = To(g.Color(g.Part(new System.Numerics.Vector2(u, v), size)));
            c.W *= opacity;
            return c;
        }
        Span<float> across = stackalloc float[Mesh + 1], down = stackalloc float[Mesh + 1];
        int columns = Lines(g, !g.Down, g.Across, across), rows = Lines(g, !g.Across, g.Down, down);
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < columns; i++)
            {
                float u0 = across[i], u1 = across[i + 1], v0 = down[j], v1 = down[j + 1];
                Cell(null, shape, x + w * u0, y + h * v0, x + w * u1, y + h * v1, default, At(u0, v0), At(u1, v0), At(u0, v1), At(u1, v1));
            }
    }

    /// <summary>На какие полоски делить сторону. Вернёт их число.</summary>
    private static int Lines(UiGradient g, bool split, bool plain, Span<float> to)
    {
        to[0] = 0;
        int n = 0;
        if (split && plain)         // ровный переход: полоска от цвета до цвета
        {
            bool back = g.Part(new System.Numerics.Vector2(0), new System.Numerics.Vector2(1)) > .5f;
            foreach (float at in g.Stops.Select(s => back ? 1 - s.At : s.At).Where(a => a is > 0 and < 1).Order().Take(Mesh - 1))
                to[++n] = at;
        }
        else if (split)
            for (; n < Mesh - 1; n++) to[n + 1] = (n + 1f) / Mesh;
        to[++n] = 1;
        return n;
    }

    private void Text(in UiDraw d)
    {
        int size = Math.Max(1, (int)MathF.Round(d.FontSize * scale));
        float pen = d.Box.X * scale, line = MathF.Round((d.Box.Y + d.FontSize * .82f) * scale);
        var (color, cut) = (To(d.Color), Cut(d.Clip));
        foreach (char letter in d.Text)
        {
            var g = font.Glyph(letter, size, d.Bold, d.Font);
            if (g.Width > 0)
            {
                float x = MathF.Round(pen) + g.X, y = line + g.Y;
                var shape = new Shape(default, default, new Vector4(0, 0, 2, 0), default, cut);
                int first = count;
                Cell(Same, shape, x, y, x + g.Width, y + g.Height, new Vector4(g.U0, g.V0, g.U1, g.V1), color, color, color, color);
                if (d.Italic) Lean(first, line);
            }
            pen += (font.Advance(letter, d.FontSize, d.Bold, d.Font) + d.Spacing) * scale;
        }
    }

    /// <summary>Курсив: буква наклоняется вокруг строки.</summary>
    private void Lean(int first, float line)
    {
        for (int i = first; i < count; i++)
            vertices[i].Place.X += (line - (1 - vertices[i].Place.Y) / 2 * screen.Y) * .2f / screen.X * 2;
    }

    /// <summary>Картинка не важна: рисуется вместе с предыдущими.</summary>
    private Texture? Same => runs.Count > 0 ? runs[^1].Picture : null;

    private void Cell(Texture? image, in Shape shape, float x0, float y0, float x1, float y1, Vector4 uv, in Vector4 a, in Vector4 b, in Vector4 c, in Vector4 d)
    {
        if (count + 6 > vertices.Length) Array.Resize(ref vertices, vertices.Length * 2);
        // у цветного прямоугольника картинки нет: ему подойдёт та, что уже выбрана
        if (runs.Count == 0 || (image is not null && runs[^1].Picture is { } now && now != image))
            runs.Add(new Run(image, count, 0));
        else if (image is not null && runs[^1].Picture is null) runs[^1] = runs[^1] with { Picture = image };
        vertices[count] = Corner(shape, x0, y0, uv.X, uv.Y, a);
        vertices[count + 1] = Corner(shape, x1, y0, uv.Z, uv.Y, b);
        vertices[count + 2] = Corner(shape, x0, y1, uv.X, uv.W, c);
        vertices[count + 3] = vertices[count + 1];
        vertices[count + 4] = Corner(shape, x1, y1, uv.Z, uv.W, d);
        vertices[count + 5] = vertices[count + 2];
        count += 6;
        runs[^1] = runs[^1] with { Count = runs[^1].Count + 6 };
    }

    private Vertex Corner(in Shape s, float x, float y, float u, float v, in Vector4 color) => new()
    {
        Place = new Vector4(x / screen.X * 2 - 1, 1 - y / screen.Y * 2, 0, 1),
        Uv = new Vector2(u, v),
        Color = color,
        Form = new Vector4(x - s.Middle.X, y - s.Middle.Y, s.Half.X, s.Half.Y),
        Kind = linearBlend ? s.Kind + new Vector4(0, 0, LinearMark, 0) : s.Kind,
        Edge = s.Edge,
        Cut = s.Cut,
    };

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
