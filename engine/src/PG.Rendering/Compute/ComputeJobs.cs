using System.Diagnostics;
using PG.Core;
using PG.Core.Meshes;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.ComputeEffect;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Compute;

/// <summary>
/// Вычисления кода игры (ComputeShader, файлы .pgcompute) — перед кадром, в начале сборки кадра.
/// Файл переводится один раз; буферы живут на видеокарте, данные уходят только после SetData,
/// посчитанное возвращается через пару кадров (копия → чтение), чтобы кадр не ждал видеокарту.
/// </summary>
public sealed class ComputeJobs : SceneRendererBase
{
    private const int ReadDelay = 2;           // через столько кадров копия уже точно готова

    /// <summary>Переведённый файл: его шейдер и ключи полей.</summary>
    private sealed class Program(ComputeProgram code, ComputeEffectShader shader)
    {
        public ComputeProgram Code { get; } = code;
        public ComputeEffectShader Shader { get; } = shader;
        public ValueParameterKey<Vector4> Clock { get; } = ParameterKeys.NewValue<Vector4>(default, $"{code.Id}.PgClock");
        public Dictionary<string, ValueParameterKey<Vector4>> Values { get; } =
            code.Values.ToDictionary(v => v.Name, v => ParameterKeys.NewValue<Vector4>(default, $"{code.Id}.{ComputeCode.ValueField(v.Name)}"));
        public Dictionary<string, ObjectParameterKey<Buffer>> Buffers { get; } =
            code.Buffers.ToDictionary(b => b, b => ParameterKeys.NewObject<Buffer>(null!, $"{code.Id}.{b}"));
    }

    /// <summary>Буфер на видеокарте и его копия для чтения.</summary>
    private sealed class GpuBuffer(Buffer data, Buffer staging)
    {
        public Buffer Data { get; } = data;
        public Buffer Staging { get; } = staging;
        public int Sent = -1;
        public long CopiedAt = -1;
        public System.Numerics.Vector4[] Scratch = [];
    }

    /// <summary>Пустой конструктор требует Stride.</summary>
    public ComputeJobs() { }

    private readonly ShaderSources? shaders;
    private readonly Func<string, string?> read = static _ => null;
    private readonly Dictionary<string, Program?> programs = [];
    private readonly Dictionary<RuntimeComputeBuffer, GpuBuffer> buffers = [];
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private double last;
    private long frame;

    /// <summary>read — текст файла проекта по имени; null — нет такого.</summary>
    public ComputeJobs(ShaderSources? shaders, Func<string, string?> read) => (this.shaders, this.read) = (shaders, read);

    protected override void CollectCore(RenderContext context) { }

    protected override void DrawCore(RenderContext context, RenderDrawContext drawContext)
    {
        frame++;
        double now = clock.Elapsed.TotalSeconds;
        float delta = (float)(now - last);
        last = now;
        foreach (var job in RuntimeCompute.Jobs)
        {
            if (job.Pending <= 0) continue;
            if (Load(job.File, context) is not { } program) continue;
            lock (job)
            {
                Run(drawContext, job, program, new Vector4((float)(now % 3600), delta, job.Pending, 0));
                job.Pending = 0;
            }
        }
        ReadBack(drawContext.CommandList);
    }

    private void Run(RenderDrawContext context, RuntimeComputeJob job, Program program, Vector4 time)
    {
        var commands = context.CommandList;
        var to = program.Shader.Parameters;
        to.Set(program.Clock, time);
        foreach (var value in program.Code.Values)
        {
            var given = job.Values.TryGetValue(value.Name, out var v) ? v : new System.Numerics.Vector4(value.Usual.X, value.Usual.Y, value.Usual.Z, value.Usual.W);
            to.Set(program.Values[value.Name], new Vector4(given.X, given.Y, given.Z, given.W));
        }
        var used = new List<GpuBuffer>(program.Code.Buffers.Count);
        foreach (var name in program.Code.Buffers)
        {
            if (!job.Buffers.TryGetValue(name, out var shared)) return;         // буфер не дали — запускать не с чем
            var gpu = Gpu(shared, commands);
            to.Set(program.Buffers[name], gpu.Data);
            used.Add(gpu);
        }
        program.Shader.ThreadGroupCounts = new Int3((job.Pending + program.Code.Group - 1) / program.Code.Group, 1, 1);
        using (GpuParts.Measure(context, GpuParts.Particles)) program.Shader.Draw(context);
        foreach (var (name, gpu) in program.Code.Buffers.Zip(used))
            if (job.Buffers[name].Wanted && gpu.CopiedAt < 0)
            {
                commands.Copy(gpu.Data, gpu.Staging);
                gpu.CopiedAt = frame;
            }
    }

    /// <summary>Буфер на видеокарте; данные — только когда код положил новые.</summary>
    private GpuBuffer Gpu(RuntimeComputeBuffer shared, CommandList commands)
    {
        if (!buffers.TryGetValue(shared, out var gpu))
        {
            var data = Buffer.Structured.New(GraphicsDevice, new System.Numerics.Vector4[shared.Count], true);
            buffers[shared] = gpu = new GpuBuffer(data, data.ToStaging());
        }
        lock (shared)
        {
            if (gpu.Sent != shared.Version)
            {
                gpu.Data.SetData(commands, (ReadOnlySpan<System.Numerics.Vector4>)shared.Data);
                gpu.Sent = shared.Version;
            }
        }
        return gpu;
    }

    /// <summary>Копии, которым уже пара кадров, — прочитать и отдать коду.</summary>
    private void ReadBack(CommandList commands)
    {
        foreach (var (shared, gpu) in buffers)
        {
            if (gpu.CopiedAt < 0 || frame - gpu.CopiedAt < ReadDelay) continue;
            if (gpu.Scratch.Length != shared.Count) gpu.Scratch = new System.Numerics.Vector4[shared.Count];
            gpu.Staging.GetData(commands, gpu.Scratch);
            shared.Arrived(gpu.Scratch);
            gpu.CopiedAt = -1;
        }
    }

    /// <summary>Перевести файл один раз. Ошибка — строка в «Консоли», и файл больше не пробуем.</summary>
    private Program? Load(string file, RenderContext context)
    {
        if (programs.TryGetValue(file, out var known)) return known;
        programs[file] = null;
        if (shaders is null || read(file) is not { } text)
        {
            Console.WriteLine($"[Error] {file}: файла вычисления нет");
            return null;
        }
        var problems = new List<string>();
        var code = ComputeCode.Read(text, problems);
        foreach (var problem in problems) Console.WriteLine($"[Error] {file}:{problem}");
        if (code is null)
        {
            Console.WriteLine($"[Error] {file}: нет блока Kernel");
            return null;
        }
        shaders.Add(code.Id, code.Source);
        if (shaders.Check(code.Id) is { } error)
        {
            Console.WriteLine($"[Error] {file}: {error}");
            return null;
        }
        var shader = new ComputeEffectShader(context) { ShaderSourceName = code.Id, ThreadNumbers = new Int3(code.Group, 1, 1) };
        return programs[file] = new Program(code, shader);
    }
}
