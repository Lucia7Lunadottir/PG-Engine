using System.Numerics;

namespace PG.Import.Fbx;

/// <summary>
/// Анимации FBX. AnimationStack — одна анимация (дубль, «Take 001», «Walk»); в ней слои (AnimationLayer); в слое —
/// AnimationCurveNode, прицепленные к модели через свойство (Lcl Translation, Lcl Rotation, Lcl Scaling); к узлу кривых —
/// AnimationCurve на каждую ось (d|X, d|Y, d|Z): KeyTime (в тиках, 46 186 158 000 в секунду) и KeyValueFloat.
/// Для glTF каждая анимация снимается покадрово с частотой файла: положение узла в кадре — по той же формуле FBX,
/// что и без анимации (FbxTransforms), поэтому повороты до/после, опоры и порядок углов учтены сами.
/// </summary>
public static class FbxAnimation
{
    public const double TicksPerSecond = 46_186_158_000;

    /// <summary>Одна анимация: имя, длина в секундах и кривые узлов: модель → свойство → ось → ключи (время, значение).</summary>
    public sealed record Take(string Name, double Start, double Stop, Dictionary<long, Dictionary<string, Curves>> Nodes);

    /// <summary>Три оси свойства: ключи по осям (null — ось не анимирована, берётся значение по умолчанию узла кривых).</summary>
    public sealed record Curves(Vector3 Default, (double Time, float Value)[]?[] Axes)
    {
        public Vector3 At(double time) => new(Axis(0, time, Default.X), Axis(1, time, Default.Y), Axis(2, time, Default.Z));

        private float Axis(int n, double time, float fallback)
        {
            var keys = Axes[n];
            if (keys is null || keys.Length == 0) return fallback;
            if (time <= keys[0].Time) return keys[0].Value;
            if (time >= keys[^1].Time) return keys[^1].Value;
            int hi = Array.FindIndex(keys, k => k.Time >= time);
            var (a, b) = (keys[hi - 1], keys[hi]);
            return b.Time > a.Time ? a.Value + (b.Value - a.Value) * (float)((time - a.Time) / (b.Time - a.Time)) : b.Value;
        }
    }

    /// <summary>Кадров в секунду (GlobalSettings: TimeMode, CustomFrameRate).</summary>
    public static double FrameRate(FbxProperties settings)
    {
        int mode = (int)settings.Number("TimeMode", 6);
        return mode switch
        {
            1 => 120, 2 => 100, 3 => 60, 4 => 50, 5 => 48, 6 or 7 => 30, 8 or 9 => 29.97, 10 => 25, 11 => 24, 12 => 1000, 13 => 23.976,
            14 => settings.Number("CustomFrameRate", 30) is var c && c > 0 ? c : 30, 15 => 96, 16 => 72, 17 => 59.94, 18 => 119.88, _ => 30,
        };
    }

    public static List<Take> Takes(FbxScene scene)
    {
        var takes = new List<Take>();
        foreach (var stack in scene.Objects.Values.Where(o => o.Name == "AnimationStack"))
        {
            var p = FbxProperties.Of(stack);
            var nodes = new Dictionary<long, Dictionary<string, Curves>>();
            double first = double.MaxValue, last = double.MinValue;
            foreach (var (layer, _) in scene.Below(stack.Long(0), "AnimationLayer"))
                foreach (var (curveNode, _) in scene.Below(layer.Long(0), "AnimationCurveNode"))
                {
                    var (model, property) = scene.Above(curveNode.Long(0)).FirstOrDefault(a => scene.Objects.TryGetValue(a.Parent, out var o) && o.Name == "Model");
                    if (model == 0 || property is not ("Lcl Translation" or "Lcl Rotation" or "Lcl Scaling")) continue;
                    var defaults = FbxProperties.Of(curveNode);
                    var axes = new (double, float)[]?[3];
                    foreach (var (curve, axis) in scene.Below(curveNode.Long(0), "AnimationCurve"))
                    {
                        int n = axis switch { "d|X" => 0, "d|Y" => 1, "d|Z" => 2, _ => -1 };
                        if (n < 0) continue;
                        var times = curve.Child("KeyTime")?.Values.FirstOrDefault() as long[] ?? [];
                        var values = curve.Child("KeyValueFloat")?.Doubles() ?? [];
                        axes[n] = [.. times.Zip(values, (t, v) => (t / TicksPerSecond, (float)v))];
                        if (axes[n]!.Length > 0) (first, last) = (Math.Min(first, axes[n]![0].Item1), Math.Max(last, axes[n]![^1].Item1));
                    }
                    if (axes.All(a => a is null)) continue;
                    var fallback = new Vector3((float)defaults.Number("d|X"), (float)defaults.Number("d|Y"), (float)defaults.Number("d|Z"));
                    (nodes.TryGetValue(model, out var own) ? own : nodes[model] = [])[property] = new Curves(fallback, axes);
                }
            if (nodes.Count == 0) continue;
            double start = p.Has("LocalStart") ? p.Number("LocalStart") / TicksPerSecond : first;
            double stop = p.Has("LocalStop") ? p.Number("LocalStop") / TicksPerSecond : last;
            if (stop <= start) (start, stop) = (first, last);
            takes.Add(new Take(FbxScene.Title(stack), start, Math.Max(stop, start), nodes));
        }
        return takes;
    }
}
