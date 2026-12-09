using PG.Core.Baking;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using Buffer = Stride.Graphics.Buffer;
using Row = System.Numerics.Vector4;

namespace PG.Rendering;

/// <summary>Поля шейдера PgLive.</summary>
public static class PgLiveKeys
{
    public static readonly ValueParameterKey<Vector4> Grid = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Counts = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> First = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Scene = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Turn = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Top = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Horizon = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Ground = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> Cells = ParameterKeys.NewObject<Buffer>();
    public static readonly ValueParameterKey<Vector4> Memory = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> Crowd = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Buffer> Blocks = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Shine = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Looks = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Lamps = ParameterKeys.NewObject<Buffer>();
    public static readonly ObjectParameterKey<Buffer> Probes = ParameterKeys.NewObject<Buffer>();
    public static readonly ValueParameterKey<Vector4> Area = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> AreaBoxes = ParameterKeys.NewValue<Vector4>();
}

/// <summary>
/// Plasma — живой отражённый свет: сцена — цветные кубики, по ним видеокарта пускает лучи из световых точек (ProbeLight).
/// За кадр обновляется только часть точек, поэтому свет догоняет перемены за доли секунды. Грань кубика помнит свой свет,
/// а когда всё успокоилось, лучи не пускаются вовсе.
/// </summary>
public sealed class LiveLight(GraphicsDevice device, ProbeLight light)
{
    private const int GroupSize = 64, MostLamps = 32, LampRows = 3, VolumeRows = 3;
    private const int MostMovers = 16, MoversAt = MostLamps * LampRows + Cascades.Levels * VolumeRows;
    private const int NumbersPerBox = 12;                        // шесть граней; у каждой — свет и кадр, когда он посчитан
    // Один путь и в редакторе, и в игре (до 10.12 было два, с разными числами: в игре свет так и не досчитывался — её жалоба).
    private const int Remember = 2;                              // столько кадров грань верит отскокам: свет досчитывается за секунды
    // сколько нового берём за раз: первые FullRounds обходов — всё (так набираются отскоки), дальше всё меньше, до Calm: иначе свет дрожал бы
    private const float Calm = .005f, Slowing = 3f, Fresh = .3f;
    private const int FullRounds = 96;
    // сколько раз обойти все точки после перемены и за сколько кадров один обход. Свет — среднее всех обходов:
    // после 12 (было) в тёмных углах оставался шум, и каждый пересчёт застывал с другими пятнами (её жалоба 09.12). Потом — стоп
    private const int Rounds = 144, Frames = 2, FramesFar = 16, FramesCalm = 1;
    private const int AreaFrames = 256;                           // предметы: точек за кадр — не больше 1/256 слоя (отсвет от пони — тонкая поправка; замер 10.12: 1/64 — 1,6 мс)
    private const int AreaRays = 4;                              // во столько раз меньше лучей у точек возле предметов
    private const float AreaMargin = .75f;                       // вокруг движущегося предмета пересчитываем точки ещё на столько метров

    /// <summary>Где остановились в слое.</summary>
    private sealed class Walk
    {
        public int First;               // с какой точки продолжить
        public long Done;               // сколько точек обновлено с последней перемены
        public bool Round;              // все точки посчитаны хоть раз
        public long Owed;               // сколько ещё точек обновить после переезда слоя
    }

    private ComputeEffectShader? shader;
    private ColorCells[] volumes = [];
    private Buffer? cellBuffer, blockBuffer, lookBuffer, shineBuffer, lampBuffer;
    private BoxScene? boxes;
    private int born, lit;              // кадр, с которого кубики эти, и кадр последней перемены света
    private Walk[] walks = [];
    private Cascade[] seen = [];
    private IReadOnlyList<BakeLamp> lamps = [];
    private readonly List<BakeLamp> lampsBefore = [];
    private readonly Row[] skyBefore = new Row[3];
    private int frame = 1, rays = 32, perFrame = 512, lag;

    public bool On => volumes.Length > 0;

    /// <summary>Свет ещё меняется: нужны новые кадры.</summary>
    public bool Unsettled => On && (changedCells || stirred || Walking);

    /// <summary>Обходим слои: после перемены света, кубиков или переезда слоя. Не обходим — свет посчитан и лежит готовый.</summary>
    private bool Walking => walks.Length != light.Layers.Count || walks.Where((w, i) => w.Owed > 0 || w.Done < (long)light.Layers[i].Count * Rounds).Any();

    /// <summary>Сцена кубиками, по одному набору на слой.</summary>
    /// <remarks>lagFrames — на сколько кадров можно опоздать, пока лампы движутся: 0 — нисколько.</remarks>
    public void Show(ColorCells[] scene, BoxScene made, int raysEach, int probesPerFrame, int lagFrames)
    {
        (volumes, boxes, rays, perFrame, lag) = (scene, made, raysEach, probesPerFrame, lagFrames);
        cellBuffer = Fill(cellBuffer, made.Cells);
        blockBuffer = Fill(blockBuffer, made.Blocks);
        lookBuffer = Fill(lookBuffer, made.Looks);
        int numbers = lookBuffer.ElementCount / 2 * NumbersPerBox;
        if (shineBuffer is null || shineBuffer.ElementCount != numbers) Freed.Swap(ref shineBuffer, Buffer.Structured.New(device, new uint[numbers], true));
        born = frame;
        // Кубики переложены — свет считается заново, даже если просто отъехала камера: со старым светом точек и новыми гранями
        // отскоки набирали лишнее (замер 10.12: 196 → 216). Полный пересчёт сходится к тому же за пару секунд
        changedCells = true;
    }

    private bool changedCells;
    private bool bouncesKept;           // свет пересчитывается из-за кубиков, а не ламп: отскоки из точек годятся сразу

    private Buffer Fill(Buffer? now, uint[] all)
    {
        if (now is not null && now.ElementCount >= all.Length && now.ElementCount <= Math.Max(Least, all.Length * 4L)) pending.Add((now, all));
        else
        {
            var roomy = new uint[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(Least, all.Length))];
            all.CopyTo(roomy, 0);
            pending.RemoveAll(p => p.To == now);
            Freed.Swap(ref now, Buffer.Structured.New(device, roomy));
        }
        return now!;
    }

    private const int Least = 1024;

    /// <summary>Что дослать видеокарте перед кадром: буфер прежнего размера не создаём заново, чтобы не копить мусор в видеопамяти.</summary>
    private readonly List<(Buffer To, uint[] Data)> pending = [];

    public void Light(IReadOnlyList<BakeLamp> all) => lamps = all;

    private readonly List<LightMover> movers = [];
    private bool stirred;               // кто-то из них сдвинулся

    /// <summary>Движущиеся предметы: первые — самые важные.</summary>
    public void Move(IReadOnlyList<LightMover> all)
    {
        int count = Math.Min(all.Count, MostMovers);
        stirred |= count != movers.Count;
        for (int i = 0; i < count && !stirred; i++) stirred = all[i] != movers[i];
        movers.Clear();
        for (int i = 0; i < count; i++) movers.Add(all[i]);
    }

    public void Stop()
    {
        (volumes, boxes) = ([], null);
        pending.Clear();
        Freed.Swap(ref cellBuffer, null);
        Freed.Swap(ref blockBuffer, null);
        Freed.Swap(ref lookBuffer, null);
        Freed.Swap(ref shineBuffer, null);
    }

    /// <summary>Один раз за кадр, перед рисованием.</summary>
    public void Run(RenderDrawContext context)
    {
        if (!On || light.Layers.Count == 0) return;
        var commands = context.CommandList;
        foreach (var (to, data) in pending)
        {
            to.SetData(commands, data);
            commands.ResourceBarrierTransition(to, BarrierLayout.ShaderResource);
        }
        pending.Clear();
        bool moving = stirred;              // запомнить до Watch: он это сбрасывает
        Watch();
        if (!Unsettled && !moving) return;  // ничего не движется: свет уже посчитан
        int known = SendLamps(commands);
        shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgLive", ThreadNumbers = new Int3(GroupSize, 1, 1) };
        var set = shader.Parameters;
        set.Set(PgLiveKeys.Top, Dim(light.Sky[0]));
        set.Set(PgLiveKeys.Horizon, Dim(light.Sky[1]));
        set.Set(PgLiveKeys.Ground, Dim(light.Sky[2]));
        set.Set(PgLiveKeys.Cells, cellBuffer!);
        set.Set(PgLiveKeys.Crowd, new Vector4(MoversAt, shownMovers, 0, 0));
        set.Set(PgLiveKeys.Blocks, blockBuffer!);
        set.Set(PgLiveKeys.Looks, lookBuffer!);
        set.Set(PgLiveKeys.Shine, shineBuffer!);
        // грань считаем заново, если её свет старше: кубики новые, лампы сменились или давно не проверяли отскоки
        // четвёртое: можно ли брать отскоки из точек. В первом обходе после перемены света в точках ещё старый свет,
        // и белые стены гоняли бы его друг другу по кругу: он не успевал погаснуть
        set.Set(PgLiveKeys.Memory, new Vector4(frame, Math.Max(born, Math.Max(frame - Math.Max(Remember, lag), Math.Min(lit, frame - lag))), born, walks.All(w => w.Round) || bouncesKept ? 1 : 0));
        set.Set(PgLiveKeys.Lamps, lampBuffer!);
        set.Set(PgLiveKeys.Probes, light.Buffer);
        if (Walking)
            for (int i = 0; i < light.Layers.Count; i++) Run(context, i, known);
        else if (moving) Around(context);      // свет сошёлся, двигаются только предметы: пересчитать точки возле них, остальные не трогать
        set.Set(PgLiveKeys.Area, Vector4.Zero);
        commands.ResourceBarrierTransition(light.Buffer, BarrierLayout.ShaderResource);
        frame++;
    }

    private void Run(RenderDrawContext context, int index, int knownLamps)
    {
        var (layer, walk, set) = (light.Layers[index], walks[index], shader!.Parameters);
        set.Set(PgLiveKeys.Grid, new Vector4(layer.Start.ToStride(), layer.Step));
        set.Set(PgLiveKeys.Counts, new Vector4(layer.X, layer.Y, layer.Z, rays));
        set.Set(PgLiveKeys.First, new Vector4(layer.FirstX, layer.FirstY, layer.FirstZ, light.RowOf(index)));
        set.Set(PgLiveKeys.Scene, new Vector4(volumes.Length, Math.Min(index, volumes.Length - 1), MostLamps * LampRows, knownLamps));
        // Каждый обход — ещё один отскок света. В закрытой светлой комнате их нужен не один десяток, поэтому первые обходы после
        // перемены заменяют свет целиком (отскоки набираются полностью), а следующие уже сглаживают шум. Раньше со второго обхода
        // брали лишь долю — свет не досчитывался и «дорастал» при каждом движении камеры (её жалоба 09.12, замер 10.12)
        long rounds = walk.Done / Math.Max(1, layer.Count);
        float part = rounds < FullRounds ? 1 : Math.Clamp(Slowing / (rounds - FullRounds + 1f), Calm, Fresh);
        set.Set(PgLiveKeys.Turn, new Vector4(frame % 4096, walk.First, part, index));
        int groups = (Math.Min(Share(index), layer.Count) + GroupSize - 1) / GroupSize, count = groups * GroupSize;
        shader.ThreadGroupCounts = new Int3(groups, 1, 1);
        using (GpuParts.Measure(context, GpuParts.Plasma)) shader.Draw(context);
        walk.Done += count;
        walk.Owed = Math.Max(0, walk.Owed - count);
        walk.Round |= walk.Done >= layer.Count;      // все точки с последней перемены, а не «дошли до конца списка»: обход мог начаться с середины
        walk.First = (walk.First + count) % layer.Count;
    }

    /// <summary>Слой уже обошли пару раз с последней перемены: дальше только копим среднее.</summary>
    private bool Calming(int index) => walks[index].Round && walks[index].Owed == 0 && walks[index].Done >= 2L * light.Layers[index].Count;

    /// <summary>Сколько точек слоя обновить за этот кадр: ближнему — половина.</summary>
    private int Share(int index) =>         // пока что-то меняется — понемногу, чтобы кадр не проседал; успокоилось — добираем среднее быстрее
        light.Layers[index].Count / (light.Layers.Count == 1 ? Frames : Calming(index) ? FramesCalm : FramesFar) + 1;

    private readonly List<(System.Numerics.Vector3 Low, System.Numerics.Vector3 High)> areas = [], areasBefore = [];
    private int nextArea;
    private readonly Vector4[] areaRows = new Vector4[MostMovers * 2];               // с какого предмета начать в этом кадре: не влезли все — остальные в следующих

    /// <summary>
    /// Точки вокруг движущихся предметов — одна коробка на предмет: где он сейчас и где был кадр назад (там тень и отсвет уходят).
    /// Дальние точки не пересчитываются: их свет уже готов. Точек за кадр — немного (AreaFrames); не влезли — по очереди.
    /// </summary>
    private void Around(RenderDrawContext context)
    {
        areas.Clear();
        for (int m = 0; m < movers.Count; m++)
        {
            var now = Bounds(movers[m].Place);
            if (m < areasBefore.Count) now = (System.Numerics.Vector3.Min(now.Low, areasBefore[m].Low), System.Numerics.Vector3.Max(now.High, areasBefore[m].High));
            areas.Add(now);
        }
        var set = shader!.Parameters;
        for (int i = 0; i < light.Layers.Count; i++)
        {
            var layer = light.Layers[i];
            set.Set(PgLiveKeys.Grid, new Vector4(layer.Start.ToStride(), layer.Step));
            set.Set(PgLiveKeys.Counts, new Vector4(layer.X, layer.Y, layer.Z, Math.Max(4, rays / AreaRays)));     // мало точек — видеокарта ждёт самую долгую: лучей меньше
            set.Set(PgLiveKeys.First, new Vector4(layer.FirstX, layer.FirstY, layer.FirstZ, light.RowOf(i)));
            set.Set(PgLiveKeys.Scene, new Vector4(volumes.Length, Math.Min(i, volumes.Length - 1), MostLamps * LampRows, Math.Min(MostLamps, lamps.Count)));
            set.Set(PgLiveKeys.Turn, new Vector4(frame % 4096, 0, Fresh, i));
            int budget = layer.Count / AreaFrames + 1, total = 0, boxes = 0;
            var margin = new System.Numerics.Vector3(AreaMargin);
            for (int n = 0; n < areas.Count && total < budget && boxes < MostMovers; n++)
            {
                var (low, high) = areas[(nextArea + n) % areas.Count];
                var from = System.Numerics.Vector3.Max(Floor((low - margin - layer.Start) / layer.Step), System.Numerics.Vector3.Zero);
                var to = System.Numerics.Vector3.Min(Floor((high + margin - layer.Start) / layer.Step) + System.Numerics.Vector3.One, new System.Numerics.Vector3(layer.X, layer.Y, layer.Z));
                var size = to - from;
                if (size.X < 1 || size.Y < 1 || size.Z < 1) continue;
                // коробка — две строки: откуда (и с какого номера потока она начинается) и какого размера
                (areaRows[boxes * 2], areaRows[boxes * 2 + 1]) = (new Vector4(from.X, from.Y, from.Z, total), new Vector4(size.X, size.Y, size.Z, 0));
                total += (int)(size.X * size.Y * size.Z);
                boxes++;
            }
            if (boxes == 0) continue;
            set.Set(PgLiveKeys.Area, new Vector4(boxes, total, 0, 1));
            set.Set(PgLiveKeys.AreaBoxes, areaRows);
            shader.ThreadGroupCounts = new Int3((total + GroupSize - 1) / GroupSize, 1, 1);
            using (GpuParts.Measure(context, GpuParts.Plasma)) shader.Draw(context);       // один запуск на слой: запуск дорог сам по себе
        }
        nextArea = areas.Count == 0 ? 0 : (nextArea + 1) % areas.Count;
        areasBefore.Clear();
        for (int m = 0; m < movers.Count; m++) areasBefore.Add(Bounds(movers[m].Place));
    }

    private static System.Numerics.Vector3 Floor(System.Numerics.Vector3 v) => new(MathF.Floor(v.X), MathF.Floor(v.Y), MathF.Floor(v.Z));

    /// <summary>Куб предмета [−1, 1] в мире → коробка по осям.</summary>
    private static (System.Numerics.Vector3 Low, System.Numerics.Vector3 High) Bounds(System.Numerics.Matrix4x4 place)
    {
        var (low, high) = (new System.Numerics.Vector3(float.MaxValue), new System.Numerics.Vector3(float.MinValue));
        for (int c = 0; c < 8; c++)
        {
            var corner = System.Numerics.Vector3.Transform(new System.Numerics.Vector3((c & 1) * 2 - 1, (c >> 1 & 1) * 2 - 1, (c >> 2 & 1) * 2 - 1), place);
            (low, high) = (System.Numerics.Vector3.Min(low, corner), System.Numerics.Vector3.Max(high, corner));
        }
        return (low, high);
    }

    /// <summary>Что-то поменялось — свет снова должен догонять быстро. Слой переехал — посчитать новые точки.</summary>
    private void Watch()
    {
        var now = light.Layers;
        if (walks.Length != now.Count || !seen.Zip(now).All(p => p.First.SameLattice(p.Second)))
        {
            walks = now.Select(_ => new Walk()).ToArray();
            bouncesKept = false;            // решётка другая: в точках чужой свет
        }
        else if (changedCells && seen.SequenceEqual(now) || !lamps.SequenceEqual(lampsBefore) || !light.Sky.SequenceEqual(skyBefore))
        {
            // Лампы и небо те же — просто переложили кубики (отъехала камера): отскоки в точках верные, их и брать.
            // Без этого первые кадры после переезда шли одним прямым светом, и комната проваливалась в темноту (её жалоба 10.12)
            bouncesKept = lamps.SequenceEqual(lampsBefore) && light.Sky.SequenceEqual(skyBefore);
            lit = frame;
            // свет стал другим: первый обход заменяет старый целиком, дальше — снова копим. Иначе прежний свет вымывался бы долями и оставался тенью
            foreach (var walk in walks) (walk.Done, walk.Round) = (0, false);
        }
        else
            for (int i = 0; i < walks.Length; i++)
                if (seen[i] != now[i] || changedCells) walks[i].Owed = (long)now[i].Count * Rounds / 2;       // прежних точек это не касается: у каждой свой возраст
        // сдвинулся предмет — весь свет не пересчитываем: только точки возле него (Around)
        stirred = false;
        changedCells = false;
        seen = [.. now];
        lampsBefore.Clear();
        lampsBefore.AddRange(lamps);
        for (int i = 0; i < skyBefore.Length; i++) skyBefore[i] = light.Sky[i];
    }

    /// <summary>Лампы и где лежат кубики каждого слоя. Возвращает, сколько ламп.</summary>
    private int SendLamps(CommandList commands)
    {
        const int Total = MoversAt + MostMovers * LightMover.Rows;
        int known = Math.Min(MostLamps, lamps.Count);
        lampBuffer ??= Buffer.New<Row>(device, Total, BufferFlags.ShaderResource | BufferFlags.StructuredBuffer, GraphicsResourceUsage.Dynamic);
        Span<Row> rows = stackalloc Row[Total];
        for (int i = 0; i < known; i++)
        {
            var l = lamps[i];
            (rows[i * 3], rows[i * 3 + 1], rows[i * 3 + 2]) = (new Row(l.Place, Math.Max(0, l.Range)), new Row(l.Way, l.CosOuter), new Row(l.Color, l.CosInner));
        }
        for (int i = 0; i < volumes.Length; i++)
        {
            var v = volumes[i];
            int at = MostLamps * LampRows + i * VolumeRows;
            (rows[at], rows[at + 1]) = (new Row(v.Start, v.Size), new Row(v.X, v.Y, v.Z, boxes!.Starts[i].Cells));
            rows[at + 2] = new Row(BoxScene.Across(v.X), BoxScene.Across(v.Y), BoxScene.Across(v.Z), boxes.Starts[i].Blocks);
        }
        int moving = 0;
        foreach (var mover in movers)
            if (mover.Write(rows[(MoversAt + moving * LightMover.Rows)..])) moving++;
        shownMovers = moving;
        lampBuffer.SetData(commands, (ReadOnlySpan<Row>)rows);
        return known;
    }

    private int shownMovers;

    private static Vector4 Dim(Row c) => new(c.X * Views.SkyView.LightPower, c.Y * Views.SkyView.LightPower, c.Z * Views.SkyView.LightPower, 0);
}
