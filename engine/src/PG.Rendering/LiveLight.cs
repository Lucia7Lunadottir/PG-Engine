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
    private const int QuickRemember = 2;                         // редактор: грани обновляют отскоки чаще — свет досчитывается за секунды
    private const int Remember = 16;                             // столько кадров грань верит отскокам, если лампы не менялись
    // сколько нового берём за раз: меньше — ровнее, больше — быстрее. Пока что-то меняется — Fresh, дальше всё меньше, до Calm: иначе свет дрожал бы
    private const float Fresh = .15f, Calm = .005f, Slowing = 3f, QuickFresh = .3f;
    private const int FullRounds = 96;                           // редактор: столько обходов после перемены свет заменяется целиком — отскоки
    // редактор: сколько раз обойти все точки и за сколько кадров один обход. Обходов много, потому что свет — среднее всех обходов:
    // после 12 (было) в тёмных углах оставался шум, и каждый пересчёт застывал с другими пятнами (её жалоба 09.12)
    private const int QuickRounds = 144, CalmRounds = 64, AfterMove = 3, QuickFrames = 2, QuickFramesFar = 16, QuickFramesCalm = 1;
    private const int RoundFrames = 32;                          // игра: за сколько кадров обойти все слои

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

    /// <summary>Догонять перемены быстро, за несколько кадров: в редакторе они рисуются не подряд.</summary>
    public bool Quick { get; set; }

    /// <summary>Свет ещё меняется: нужны новые кадры.</summary>
    public bool Unsettled => On && (changedCells || stirred || walks.Length != light.Layers.Count || walks.Where((w, i) => w.Owed > 0 || w.Done < (long)light.Layers[i].Count * (Quick ? QuickRounds : CalmRounds)).Any());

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
        Watch();
        if (!Unsettled) return;             // ничего не движется: свет уже посчитан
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
        set.Set(PgLiveKeys.Memory, new Vector4(frame, Math.Max(born, Math.Max(frame - Math.Max(Quick ? QuickRemember : Remember, lag), Math.Min(lit, frame - lag))), born, walks.All(w => w.Round) ? 1 : 0));
        set.Set(PgLiveKeys.Lamps, lampBuffer!);
        set.Set(PgLiveKeys.Probes, light.Buffer);
        for (int i = 0; i < light.Layers.Count; i++) Run(context, i, known);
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
        int full = Quick ? FullRounds : 1;                       // игра: как раньше — там обход длинный, полные замены мерцали бы
        float part = rounds < full ? 1 : Math.Clamp(Slowing / (rounds - full + 1f), Calm, Quick ? QuickFresh : Fresh);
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
    private int Share(int index)
    {
        if (Quick)                      // пока что-то меняется — понемногу, чтобы редактор не лагал; успокоилось — добираем среднее быстрее
            return light.Layers[index].Count / (light.Layers.Count == 1 ? QuickFrames : Calming(index) ? QuickFramesCalm : QuickFramesFar) + 1;
        int all = Math.Max(perFrame, light.Layers.Count == 1 ? 0 : light.Layers.Sum(c => c.Count) / RoundFrames);
        return light.Layers.Count == 1 ? all : index == 0 ? all / 2 : all / 2 / (light.Layers.Count - 1);
    }

    /// <summary>Что-то поменялось — свет снова должен догонять быстро. Слой переехал — посчитать новые точки.</summary>
    private void Watch()
    {
        var now = light.Layers;
        if (walks.Length != now.Count || !seen.Zip(now).All(p => p.First.SameLattice(p.Second))) walks = now.Select(_ => new Walk()).ToArray();
        else if (changedCells && seen.SequenceEqual(now) || !lamps.SequenceEqual(lampsBefore) || !light.Sky.SequenceEqual(skyBefore))
        {
            lit = frame;
            // свет стал другим: первый обход заменяет старый целиком, дальше — снова копим. Иначе прежний свет вымывался бы долями и оставался тенью
            foreach (var walk in walks) (walk.Done, walk.Round) = (0, false);
        }
        else
            for (int i = 0; i < walks.Length; i++)
                if (seen[i] != now[i] || changedCells) walks[i].Owed = (long)now[i].Count * QuickRounds / 2;       // прежних точек это не касается: у каждой свой возраст
        // сдвинулся предмет — лучи нужны, но пересчитывать быстро надо только точки возле него: это решает сам шейдер
        if (stirred)
            for (int i = 0; i < walks.Length; i++) walks[i].Owed = Math.Max(walks[i].Owed, (long)now[i].Count * AfterMove);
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
