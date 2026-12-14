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
    public static readonly ValueParameterKey<Vector4> Denoise = ParameterKeys.NewValue<Vector4>();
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
    private const int Remember = 16;                             // столько кадров грань верит отскокам, если лампы не менялись
    // сколько нового берём за раз: меньше — ровнее, больше — быстрее. Пока что-то меняется — Fresh, дальше всё меньше, до Calm: иначе свет дрожал бы
    private const float Fresh = .15f, Calm = .005f, Slowing = 3f, QuickFresh = .3f;
    // дошлифовка: свет устоялся — ещё столько обходов, в каждом в PolishRays раз больше лучей и во столько же раз меньше точек за кадр.
    // Кадр стоит столько же, а итог — как при 256 лучах: при 32 лучах стены шли пятнами и были темнее (замер на её комнате 10.12)
    private const int PolishRounds = 4, PolishRays = 8;
    private const int QuickRounds = 12, CalmRounds = 40, QuickFrames = 2, QuickFramesFar = 16;         // редактор: сколько раз обойти все точки и за сколько кадров один обход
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

    /// <summary>Сила шумоподавителя из настроек Light Probes: 0 — выключен, 1 — сильнее всего.</summary>
    public float Denoise { get; set; } = .5f;

    /// <summary>Догонять перемены быстро, за несколько кадров: в редакторе они рисуются не подряд.</summary>
    public bool Quick { get; set; }

    /// <summary>Свет ещё меняется: нужны новые кадры.</summary>
    public bool Unsettled => On && (MoversOnly ? stirred || settling > 0 : changedCells || stirred || Walking || HasSlabs);

    private const int SettleFrames = 60;                // столько кадров после движения точки возле предметов ещё досчитываются
    private int settling;

    /// <summary>
    /// Общий живой свет (Realtime, её решение 10.12): неподвижный мир светят кластеры, а лучи считают только точки возле
    /// движущихся предметов. Обходов всего слоя нет: свет в точках уже есть, и отскоки берутся из него.
    /// </summary>
    public bool MoversOnly { get; set; }

    /// <summary>Обходим слои: после перемены света, кубиков или переезда слоя. Не обходим — свет посчитан и лежит готовый.</summary>
    private bool Walking => walks.Length != light.Layers.Count || walks.Where((w, i) => w.Owed > 0 || w.Done < (long)light.Layers[i].Count * (Rounds + PolishRounds)).Any();

    /// <summary>Свет ещё догоняет перемену: обходы по обычному числу лучей.</summary>
    private bool Catching => walks.Length != light.Layers.Count || walks.Where((w, i) => w.Owed > 0 || w.Done < (long)light.Layers[i].Count * Rounds).Any();

    private int Rounds => Quick ? QuickRounds : CalmRounds;

    /// <summary>Сцена кубиками, по одному набору на слой.</summary>
    /// <remarks>lagFrames — на сколько кадров можно опоздать, пока лампы движутся: 0 — нисколько.</remarks>
    public void Show(ColorCells[] scene, BoxScene made, int raysEach, int probesPerFrame, int lagFrames)
    {
        (volumes, boxes, rays, perFrame, lag) = (scene, made, raysEach, probesPerFrame, lagFrames);
        cellBuffer = Fill(cellBuffer, made.Cells);
        blockBuffer = Fill(blockBuffer, made.Blocks);
        lookBuffer = Fill(lookBuffer, made.Looks);
        int numbers = lookBuffer.ElementCount / 2 * NumbersPerBox;
        if (shineBuffer is null || shineBuffer.ElementCount != numbers)
            Freed.Swap(ref shineBuffer, Buffer.Structured.New(device, new uint[numbers], true));
        born = frame;
        changedCells = true;
    }

    private bool changedCells;

    private Buffer Fill(Buffer? now, uint[] all)
    {
        if (now is not null && now.ElementCount >= all.Length && now.ElementCount <= Math.Max(Least, all.Length * 4L))
            pending.Add((now, all));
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
    private bool calmBefore;            // до последней перемены свет долго стоял: перемена разовая
    private const int SteadyFrames = 10, ReplaceRays = 4;
    private const int AreaFrames = 256;                           // предметы: точек за кадр — не больше 1/256 слоя (отсвет от пони — тонкая поправка; замер 10.12: 1/64 — 1,6 мс)
    private const int AreaRays = 4;                              // во столько раз меньше лучей у точек возле предметов
    private const float AreaMargin = .75f;                       // вокруг движущегося предмета пересчитываем точки ещё на столько метров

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
        if (stirred || changedCells) settling = SettleFrames;
        bool moving = stirred || MoversOnly && settling-- > 0;      // запомнить до Watch: он это сбрасывает; у общего света — и после остановки, пока свет не накопится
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
        set.Set(PgLiveKeys.Memory, new Vector4(frame, Math.Max(born, Math.Max(frame - Math.Max(Remember, lag), Math.Min(lit, frame - lag))), born, MoversOnly || walks.All(w => w.Round) ? 1 : 0));
        set.Set(PgLiveKeys.Lamps, lampBuffer!);
        set.Set(PgLiveKeys.Probes, light.Buffer);
        set.Set(PgLiveKeys.Denoise, new Vector4(Denoise, PG.Core.Baking.ProbeDenoise.SelfWeight(Denoise), 0, 0));
        if (!MoversOnly)
        {
            NewSlabs(context);
            if (Walking)
                for (int i = 0; i < light.Layers.Count; i++) Run(context, i, known);
        }
        if (moving && (MoversOnly || !Catching)) Around(context);   // свет посчитан, двигаются только предметы: точки возле них, остальные не трогать   // свет посчитан, двигаются только предметы: точки возле них, остальные не трогать
        commands.ResourceBarrierTransition(light.Buffer, BarrierLayout.ShaderResource);
        frame++;
    }

    private void Run(RenderDrawContext context, int index, int knownLamps)
    {
        var (layer, walk, set) = (light.Layers[index], walks[index], shader!.Parameters);
        set.Set(PgLiveKeys.Grid, new Vector4(layer.Start.ToStride(), layer.Step));
        // первый обход после разовой перемены заменяет свет целиком одной оценкой: лучей больше, чтобы стены не шли пятнами (её снимок 10.12)
        long main = (long)layer.Count * Rounds;
        bool polish = walk.Owed == 0 && walk.Done >= main;
        set.Set(PgLiveKeys.Counts, new Vector4(layer.X, layer.Y, layer.Z, polish ? rays * PolishRays : !walk.Round && calmBefore ? rays * ReplaceRays : rays));
        set.Set(PgLiveKeys.First, new Vector4(layer.FirstX, layer.FirstY, layer.FirstZ, light.RowOf(index)));
        set.Set(PgLiveKeys.Scene, new Vector4(volumes.Length, Math.Min(index, volumes.Length - 1), MostLamps * LampRows, knownLamps));
        // дошлифовка: первый обход заменяет накопленное (одна оценка в 256 лучей лучше), дальше честное среднее: половина, треть, четверть
        float part = polish ? 1f / ((walk.Done - main) / layer.Count + 1) : walk.Round ? Math.Clamp(Slowing * layer.Count / Math.Max(1, walk.Done), Calm, Quick ? QuickFresh : Fresh) : 1;
        set.Set(PgLiveKeys.Turn, new Vector4(frame % 4096, walk.First, part, index));
        int groups = (Math.Min(Share(index) / (polish ? PolishRays : 1) + 1, layer.Count) + GroupSize - 1) / GroupSize, count = groups * GroupSize;
        shader.ThreadGroupCounts = new Int3(groups, 1, 1);
        using (GpuParts.Measure(context, GpuParts.Plasma)) shader.Draw(context);
        walk.Done += count;
        walk.Owed = Math.Max(0, walk.Owed - count);
        walk.Round |= walk.Done >= layer.Count;      // все точки с последней перемены, а не «дошли до конца списка»: обход мог начаться с середины
        walk.First = (walk.First + count) % layer.Count;
    }

    /// <summary>Сколько точек слоя обновить за этот кадр: ближнему — половина.</summary>
    private int Share(int index)
    {
        if (Quick)
            return light.Layers[index].Count / (light.Layers.Count == 1 ? QuickFrames : QuickFramesFar) + 1;
        int all = Math.Max(perFrame, light.Layers.Count == 1 ? 0 : light.Layers.Sum(c => c.Count) / RoundFrames);
        return light.Layers.Count == 1 ? all : index == 0 ? all / 2 : all / 2 / (light.Layers.Count - 1);
    }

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
            if (m < areasBefore.Count)
                now = (System.Numerics.Vector3.Min(now.Low, areasBefore[m].Low), System.Numerics.Vector3.Max(now.High, areasBefore[m].High));
            areas.Add(now);
        }
        var margin = new System.Numerics.Vector3(AreaMargin);
        for (int i = 0; i < light.Layers.Count; i++)
        {
            var layer = light.Layers[i];
            boxList.Clear();
            int budget = layer.Count / AreaFrames + 1, total = 0;
            for (int n = 0; n < areas.Count && total < budget && boxList.Count < MostMovers; n++)
            {
                var (low, high) = areas[(nextArea + n) % areas.Count];
                var from = System.Numerics.Vector3.Max(Floor((low - margin - layer.Start) / layer.Step), System.Numerics.Vector3.Zero);
                var to = System.Numerics.Vector3.Min(Floor((high + margin - layer.Start) / layer.Step) + System.Numerics.Vector3.One, new System.Numerics.Vector3(layer.X, layer.Y, layer.Z));
                var size = to - from;
                if (size.X < 1 || size.Y < 1 || size.Z < 1) continue;
                boxList.Add((from, size));
                total += (int)(size.X * size.Y * size.Z);
            }
            Boxes(context, i, boxList, Math.Max(4, rays / AreaRays));      // мало точек — видеокарта ждёт самую долгую: лучей меньше
        }
        nextArea = areas.Count == 0 ? 0 : (nextArea + 1) % areas.Count;
        areasBefore.Clear();
        for (int m = 0; m < movers.Count; m++) areasBefore.Add(Bounds(movers[m].Place));
    }

    private readonly List<(System.Numerics.Vector3 From, System.Numerics.Vector3 Size)> boxList = [];
    private readonly List<(System.Numerics.Vector3 From, System.Numerics.Vector3 Size)>[] slabs = [.. Enumerable.Range(0, 8).Select(_ => new List<(System.Numerics.Vector3, System.Numerics.Vector3)>())];

    /// <summary>
    /// Слой сдвинулся за камерой на клетку: новые — только точки у края, полосой; остальные посчитаны и лежат готовые.
    /// Раньше после каждого сдвига весь слой обходился шесть раз — в игре, где камера идёт за героем, это не кончалось (её жалоба 10.12).
    /// </summary>
    private void AddSlabs(int index, Cascade before, Cascade now)
    {
        if (index >= slabs.Length) return;
        var (count, shift) = (new System.Numerics.Vector3(now.X, now.Y, now.Z), new System.Numerics.Vector3(now.FirstX - before.FirstX, now.FirstY - before.FirstY, now.FirstZ - before.FirstZ));
        for (int axis = 0; axis < 3; axis++)
        {
            float moved = axis == 0 ? shift.X : axis == 1 ? shift.Y : shift.Z, across = axis == 0 ? count.X : axis == 1 ? count.Y : count.Z;
            if (moved == 0) continue;
            float n = Math.Min(Math.Abs(moved), across), start = moved > 0 ? across - n : 0;
            var from = new System.Numerics.Vector3(axis == 0 ? start : 0, axis == 1 ? start : 0, axis == 2 ? start : 0);
            var size = new System.Numerics.Vector3(axis == 0 ? n : count.X, axis == 1 ? n : count.Y, axis == 2 ? n : count.Z);
            slabs[index].Add((from, size));
        }
    }

    /// <summary>Новые полосы слоёв: по запуску на слой.</summary>
    private void NewSlabs(RenderDrawContext context)
    {
        for (int i = 0; i < light.Layers.Count && i < slabs.Length; i++)
        {
            if (slabs[i].Count == 0) continue;
            boxList.Clear();
            boxList.AddRange(slabs[i].Take(MostMovers));
            slabs[i].RemoveRange(0, boxList.Count);
            Boxes(context, i, boxList, rays);       // точки новые: шейдер сам даст им больше лучей
        }
    }

    private bool HasSlabs => slabs.Any(s => s.Count > 0);

    /// <summary>Пересчитать коробки точек слоя index одним запуском: запуск дорог сам по себе.</summary>
    private void Boxes(RenderDrawContext context, int index, List<(System.Numerics.Vector3 From, System.Numerics.Vector3 Size)> list, int traced)
    {
        if (list.Count == 0) return;
        var (layer, set) = (light.Layers[index], shader!.Parameters);
        int total = 0;
        for (int b = 0; b < list.Count; b++)
        {
            var (from, size) = list[b];
            // коробка — две строки: откуда (и с какого номера потока она начинается) и какого размера
            (areaRows[b * 2], areaRows[b * 2 + 1]) = (new Vector4(from.X, from.Y, from.Z, total), new Vector4(size.X, size.Y, size.Z, 0));
            total += (int)(size.X * size.Y * size.Z);
        }
        set.Set(PgLiveKeys.Grid, new Vector4(layer.Start.ToStride(), layer.Step));
        set.Set(PgLiveKeys.Counts, new Vector4(layer.X, layer.Y, layer.Z, traced));
        set.Set(PgLiveKeys.First, new Vector4(layer.FirstX, layer.FirstY, layer.FirstZ, light.RowOf(index)));
        set.Set(PgLiveKeys.Scene, new Vector4(volumes.Length, Math.Min(index, volumes.Length - 1), MostLamps * LampRows, Math.Min(MostLamps, lamps.Count)));
        set.Set(PgLiveKeys.Turn, new Vector4(frame % 4096, 0, Quick ? QuickFresh : Fresh, index));
        set.Set(PgLiveKeys.Area, new Vector4(list.Count, total, 0, 1));
        set.Set(PgLiveKeys.AreaBoxes, areaRows);
        shader.ThreadGroupCounts = new Int3((total + GroupSize - 1) / GroupSize, 1, 1);
        using (GpuParts.Measure(context, GpuParts.Plasma)) shader.Draw(context);
        set.Set(PgLiveKeys.Area, Vector4.Zero);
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
            foreach (var list in slabs) list.Clear();          // решётка другая: обойдём всё
        }
        else if (changedCells && seen.SequenceEqual(now) || !lamps.SequenceEqual(lampsBefore) || !light.Sky.SequenceEqual(skyBefore))
        {
            calmBefore = frame - lit > SteadyFrames;     // разовая перемена, а не лампа, которая движется всё время
            lit = frame;
            // свет стал другим: первый обход заменяет старый целиком, дальше — снова копим. Иначе прежний свет вымывался бы долями и оставался тенью.
            // Но лампу крутят или двигают каждый кадр — тогда замена каждый кадр одной шумной оценкой и есть пятна (её снимок 10.12, вращение прожектора):
            // новое подмешивается самой большой долей, как гистерезис в DDGI, и шум усредняется за несколько кадров
            for (int i = 0; i < walks.Length; i++)
                (walks[i].Done, walks[i].Round) = calmBefore ? (0, false) : (Math.Min(walks[i].Done, (long)(Slowing * now[i].Count / (Quick ? QuickFresh : Fresh))), true);
        }
        else
            for (int i = 0; i < walks.Length; i++)
                if (changedCells) walks[i].Owed = (long)now[i].Count * QuickRounds / 2;       // кубики переложены: прежних точек это не касается, у каждой свой возраст
                else if (seen[i] != now[i]) AddSlabs(i, seen[i], now[i]);                       // слой сдвинулся: считать только новую полосу
        // сдвинулся предмет — лучи нужны, но пересчитывать быстро надо только точки возле него: это решает сам шейдер
        // сдвинулся предмет — весь свет не обходим заново: точки возле него пересчитывает Around (в игре было 1,37 мс всегда)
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
