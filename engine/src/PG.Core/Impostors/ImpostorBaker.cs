using System.Numerics;

namespace PG.Core.Impostors;

/// <summary>
/// Запекает impostor на процессоре (её 08.12: «Impostors должны быть в движке сразу, по умолчанию»): модель снимается
/// с Frames × Frames направлений октаэдра без света — только цвет, прозрачность и нормаль. Свет кладёт уже шейдер, поэтому
/// дальние деревья освещены так же, как ближние. Снимки независимы и идут параллельно; видеокарта не нужна — запекание
/// одинаково на любом компьютере и проверяется тестами.
/// </summary>
public static class ImpostorBaker
{
    public const int Frames = 12, Tile = 128;

    public static ImpostorAtlas Bake(IReadOnlyList<BakeSurface> surfaces, Vector3 min, Vector3 max, int frames = Frames, int tile = Tile)
    {
        var center = (min + max) / 2;
        float radius = Math.Max(1e-4f, (max - min).Length() / 2);
        int size = frames * tile;
        var (color, normal) = (new byte[size * size * 4], new byte[size * size * 4]);
        Parallel.For(0, frames * frames, frame =>
        {
            var shot = new Shot(tile, Octahedron.FrameDirection(frame % frames, frame / frames, frames), center, radius);
            foreach (var surface in surfaces) shot.Draw(surface);
            shot.Fill();
            shot.CopyTo(color, normal, frame % frames * tile, frame / frames * tile, size);
        });
        return new ImpostorAtlas(frames, tile, color, normal, center, radius);
    }

    /// <summary>
    /// Превью модели для «Проекта» (её 16.12: «очень не хватает иконок превью»): один снимок size × size с направления
    /// toward (от модели к зрителю), освещённый светом с направления light, фон прозрачный. RGBA, цвет как на экране.
    /// </summary>
    public static byte[] Picture(IReadOnlyList<BakeSurface> surfaces, Vector3 min, Vector3 max, Vector3 toward, Vector3 light, int size)
    {
        var center = (min + max) / 2;
        float radius = Math.Max(1e-4f, (max - min).Length() / 2);
        var shot = new Shot(size, Vector3.Normalize(toward), center, radius);
        foreach (var surface in surfaces) shot.Draw(surface);
        return shot.Lit(Vector3.Normalize(light));
    }

    /// <summary>Один снимок: свой буфер глубины, цвета и нормалей размером tile × tile.</summary>
    private sealed class Shot(int tile, Vector3 toward, Vector3 center, float radius)
    {
        private readonly (Vector3 Right, Vector3 Up) axes = Octahedron.Axes(toward);
        private readonly float[] depth = Filled(tile * tile, float.NegativeInfinity);
        private readonly Vector4[] colors = new Vector4[tile * tile];
        private readonly Vector3[] normals = new Vector3[tile * tile];

        private static float[] Filled(int count, float value)
        {
            var array = new float[count];
            Array.Fill(array, value);
            return array;
        }

        /// <summary>Точка модели → место на снимке (в точках) и глубина (больше — ближе к зрителю).</summary>
        private Vector3 Project(Vector3 p)
        {
            var rel = p - center;
            return new((Vector3.Dot(rel, axes.Right) / radius * .5f + .5f) * tile, (.5f - Vector3.Dot(rel, axes.Up) / radius * .5f) * tile, Vector3.Dot(rel, toward));
        }

        public void Draw(BakeSurface s)
        {
            var placed = s.Points.Select(Project).ToArray();
            for (int t = 0; t + 2 < s.Indices.Length; t += 3)
                Triangle(s, placed, s.Indices[t], s.Indices[t + 1], s.Indices[t + 2]);
        }

        private void Triangle(BakeSurface s, Vector3[] placed, int i0, int i1, int i2)
        {
            var (a, b, c) = (placed[i0], placed[i1], placed[i2]);
            float area = Edge(a, b, c);
            if (MathF.Abs(area) < 1e-9f) return;
            int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)))), x1 = Math.Min(tile - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))));
            int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)))), y1 = Math.Min(tile - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector3(x + .5f, y + .5f, 0);
                    float w0 = Edge(b, c, p) / area, w1 = Edge(c, a, p) / area, w2 = 1 - w0 - w1;
                    if (w0 < 0 || w1 < 0 || w2 < 0) continue;       // обе стороны: листья видны и сзади
                    Pixel(s, y * tile + x, new Vector3(w0, w1, w2), a.Z * w0 + b.Z * w1 + c.Z * w2, i0, i1, i2);
                }
        }

        private static float Edge(Vector3 a, Vector3 b, Vector3 p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);

        private void Pixel(BakeSurface s, int at, Vector3 w, float z, int i0, int i1, int i2)
        {
            if (z <= depth[at]) return;
            var uv = s.Uvs.Length > 0 ? s.Uvs[i0] * w.X + s.Uvs[i1] * w.Y + s.Uvs[i2] * w.Z : Vector2.Zero;
            var texel = s.Picture is { } picture ? Sample(picture, uv) : Vector4.One;
            if (s.Cutout && texel.W < s.Cutoff) return;
            var n = s.Normals.Length > 0 ? s.Normals[i0] * w.X + s.Normals[i1] * w.Y + s.Normals[i2] * w.Z : toward;
            n = n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : toward;
            if (Vector3.Dot(n, toward) < 0) n = -n;             // изнанка листа смотрит на зрителя
            depth[at] = z;
            colors[at] = new Vector4(Linear(texel.X) * s.Color.X, Linear(texel.Y) * s.Color.Y, Linear(texel.Z) * s.Color.Z, 1);
            normals[at] = new Vector3(Vector3.Dot(n, axes.Right), Vector3.Dot(n, axes.Up), Vector3.Dot(n, toward));
        }

        /// <summary>Картинка с повтором, четыре соседа вперемешку; 0…1, цвет как на экране.</summary>
        private static Vector4 Sample(BakePicture p, Vector2 uv)
        {
            float fx = (uv.X - MathF.Floor(uv.X)) * p.Width - .5f, fy = (uv.Y - MathF.Floor(uv.Y)) * p.Height - .5f;
            int x = (int)MathF.Floor(fx), y = (int)MathF.Floor(fy);
            float tx = fx - x, ty = fy - y;
            Vector4 At(int px, int py)
            {
                int i = (((py % p.Height) + p.Height) % p.Height * p.Width + ((px % p.Width) + p.Width) % p.Width) * 4;
                return new Vector4(p.Rgba[i], p.Rgba[i + 1], p.Rgba[i + 2], p.Rgba[i + 3]) / 255f;
            }
            return Vector4.Lerp(Vector4.Lerp(At(x, y), At(x + 1, y), tx), Vector4.Lerp(At(x, y + 1), At(x + 1, y + 1), tx), ty);
        }

        private static float Linear(float c) => c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f);

        private static float Srgb(float c) => c <= .0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1 / 2.4f) - .055f;

        /// <summary>
        /// Пустые точки у края берут цвет и нормаль соседей (прозрачные): видеокарта смешивает соседние точки картинки,
        /// и без этого у листьев вдали была бы тёмная кайма.
        /// </summary>
        public void Fill()
        {
            for (int pass = 0; pass < 4; pass++)
            {
                var (nextColors, nextNormals) = ((Vector4[])colors.Clone(), (Vector3[])normals.Clone());
                for (int y = 0; y < tile; y++)
                    for (int x = 0; x < tile; x++)
                        if (colors[y * tile + x].W == 0) Borrow(x, y, nextColors, nextNormals);
                Array.Copy(nextColors, colors, colors.Length);
                Array.Copy(nextNormals, normals, normals.Length);
            }
        }

        private void Borrow(int x, int y, Vector4[] nextColors, Vector3[] nextNormals)
        {
            var (sum, n, count) = (Vector3.Zero, Vector3.Zero, 0);
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= tile || ny >= tile) continue;
                    var c = colors[ny * tile + nx];
                    if (c.X + c.Y + c.Z == 0 && c.W == 0) continue;     // пустая и ещё ни у кого не заняла
                    (sum, n, count) = (sum + new Vector3(c.X, c.Y, c.Z), n + normals[ny * tile + nx], count + 1);
                }
            if (count == 0) return;
            nextColors[y * tile + x] = new Vector4(sum / count, 0);
            nextNormals[y * tile + x] = n / count;
        }

        /// <summary>Снимок с простым светом: рассеянный 35 % и прямой от light; пустое — прозрачное.</summary>
        public byte[] Lit(Vector3 light)
        {
            var rgba = new byte[tile * tile * 4];
            for (int i = 0; i < colors.Length; i++)
            {
                if (float.IsNegativeInfinity(depth[i])) continue;
                var local = normals[i];
                var n = axes.Right * local.X + axes.Up * local.Y + toward * local.Z;
                float shade = .35f + .65f * Math.Max(0, Vector3.Dot(n, light));
                var c = colors[i];
                (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (Byte(Srgb(c.X * shade)), Byte(Srgb(c.Y * shade)), Byte(Srgb(c.Z * shade)), 255);
            }
            return rgba;
        }

        public void CopyTo(byte[] color, byte[] normal, int left, int top, int size)
        {
            for (int y = 0; y < tile; y++)
                for (int x = 0; x < tile; x++)
                {
                    int from = y * tile + x, to = ((top + y) * size + left + x) * 4;
                    var c = colors[from];
                    (color[to], color[to + 1], color[to + 2], color[to + 3]) = (Byte(Srgb(c.X)), Byte(Srgb(c.Y)), Byte(Srgb(c.Z)), Byte(c.W));
                    var n = normals[from].LengthSquared() > 0 ? Vector3.Normalize(normals[from]) * .5f + new Vector3(.5f) : new Vector3(.5f, .5f, 1);
                    float z = float.IsNegativeInfinity(depth[from]) ? 0 : depth[from] / radius * .5f + .5f;
                    (normal[to], normal[to + 1], normal[to + 2], normal[to + 3]) = (Byte(n.X), Byte(n.Y), Byte(n.Z), Byte(z));
                }
        }

        private static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);
    }
}
