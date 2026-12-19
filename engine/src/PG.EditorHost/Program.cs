using System.Reflection;
using PG;
using PG.EditorHost;
using Stride.Games;

// PG.EditorHost <файл картинки>                 — мир режима редактирования: «Сцена» и окно Game
// PG.EditorHost <файл картинки> --play <игра>   — запустить игру
// PG.EditorHost --describe <игра>               — перечислить компоненты игры
// PG.EditorHost --editor <расширения> <проект> — расширения редактора на C#
// PG.EditorHost --pages                         — раскладывать страницы HTML для дизайнера
// PG.EditorHost --sound                         — послушать файл звука
// PG.EditorHost --player <папка Data> [--check] — собранная игра; без слов тоже, если Data рядом
// PG.EditorHost --pack                          — зашифровать файлы игры для сборки
// PG.EditorHost --gamepads                      — следить за геймпадами
// PG.EditorHost --pganim <файл .anim> <.pganim>  — перевести клип Unity в свой, чтобы его править
// PG.EditorHost --logic                       — собирать графы «Логики» в C# (строка JSON на граф)
// Разговор — через stdin и stdout, журнал — в stderr. См. docs/PROTOCOL.md.
var answers = PG.EditorHost.EditorPipes.Output();
var requests = PG.EditorHost.EditorPipes.Input();
Console.SetOut(Console.Error);      // Console.WriteLine игры и библиотек не должен попасть в разговор

static GameCode LoadGame(string path, GameCode? code = null) =>
    File.Exists(path) ? GameCode.Load(Assembly.LoadFrom(Path.GetFullPath(path)), code) : code ?? new GameCode();

static GameCode LoadBuilt(byte[]? dll) => dll is null ? Engine() : GameCode.Load(Assembly.Load(dll), Engine());

static GameCode Scripts()
{
    var code = new GameCode();
    code.AddBehaviour<MovementEnableBehaviour>();
    return code;
}

static GameCode Engine()
{
    var code = new GameCode();
    Characters.AddTo(code);
    Animators.AddTo(code);
    AudioComponents.AddTo(code);
    PG.UI.CanvasComponents.AddTo(code);
    NavComponents.AddTo(code);
    BehaviourComponents.AddTo(code);
    DialogueComponents.AddTo(code);
    code.AddGraphKind<ShaderNodeGraph>();         // Shader Graph: узлы на общем API графов, вкладка Shader Graph
    LanguageComponents.AddTo(code);
    Video.AddTo(code);
    Particles.AddTo(code);
    Vfx.AddTo(code);
    Application.AddTo(code);
    TurnComponents.AddTo(code);
    PG.Cameras.CameraComponents.AddTo(code);
    WheelComponents.AddTo(code);
    SpriteAnimationComponents.AddTo(code);
    EdgeComponents.AddTo(code);
    Movement2DComponents.AddTo(code);
    NavAgent2DComponents.AddTo(code);
    RagdollComponents.AddTo(code);
    return code;
}

switch (args)
{
    case ["--nodes", var path]:
        // встроенные узлы «Логики» (PG.Game/Logic/Nodes) → файл для редактора; зовёт engine/build.sh
        var nodeProblems = new List<string>();
        File.WriteAllText(path, PG.EditorHost.BuiltinNodes.Describe(nodeProblems) + "\n");
        foreach (var problem in nodeProblems)
            Console.Error.WriteLine($"[LogicNode] {problem}");
        return nodeProblems.Count == 0 ? 0 : 1;
    case ["--assets", var path]:
        // виды ассетов (struct с IAssetLink) → для «Логики» и событий редактора; зовёт engine/build.sh
        File.WriteAllText(path, PG.EditorHost.Assets.Describe() + "\n");
        return 0;
    case ["--groups", var path]:
        // группы меню «Добавить компонент» ([AddComponentMenu("render")]) → для редактора; зовёт engine/build.sh
        File.WriteAllText(path, PG.EditorHost.BuiltinComponents.Groups() + "\n");
        return 0;
    case ["--model", var source, var target]:
        // модель → .glb (engine/src/PG.Import/Models.cs): FBX без костей — свой код, остальное — Blender. Зовёт редактор
        var how = PG.Import.Models.Convert(source, target);
        using (var said = new StreamWriter(Console.OpenStandardOutput())) said.WriteLine(how);
        return how.Length > 0 ? 0 : PG.Import.Blender.Program() is null ? 2 : 1;     // 2 — нужен Blender, а его нет
    case ["--unity", var source, var project, var folder, var generated]:
        // перенос префаба или сцены Unity (engine/src/PG.Import); зовёт редактор (app/unity.py) и ждёт ответ строкой JSON
        var brought = PG.Import.Unity.UnityImport.Bring(project, source, folder, generated);
        // ответ — в настоящий stdout: Console у движка уведён в stderr (stdout — разговор с редактором)
        using (var answer = new StreamWriter(Console.OpenStandardOutput()))
            answer.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { target = brought.Target, lost = brought.Lost, error = brought.Error }));
        return 0;
    case ["--settings", var path]:
        // страницы настроек ([SettingsPage]: материал, модель, проект) → поля «Свойств»; зовёт engine/build.sh
        var pageProblems = new List<string>();
        File.WriteAllText(path, PG.EditorHost.BuiltinComponents.Pages(pageProblems) + "\n");
        foreach (var problem in pageProblems)
            Console.Error.WriteLine($"[SettingsPage] {problem}");
        return pageProblems.Count == 0 ? 0 : 1;
    case ["--needs", var path]:
        // что добавляется вместе с компонентом ([RequireComponent]) → для редактора; зовёт engine/build.sh
        File.WriteAllText(path, PG.EditorHost.BuiltinComponents.Needs() + "\n");
        return 0;
    case ["--meshes", var path]:
        // готовые формы и их размеры (PG.Rendering/Primitives.cs) → для редактора; зовёт engine/build.sh
        var meshes = PG.Rendering.Primitives.Names.ToDictionary(n => n, n => new[] { PG.Rendering.Primitives.SizeOf(n).X, PG.Rendering.Primitives.SizeOf(n).Y, PG.Rendering.Primitives.SizeOf(n).Z });
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(meshes) + "\n");
        return 0;
    case ["--presets", var path]:
        // готовые наборы значений компонентов ([ComponentPreset]) → кнопки в «Свойствах»; зовёт engine/build.sh
        File.WriteAllText(path, PG.EditorHost.BuiltinComponents.Presets() + "\n");
        return 0;
    case ["--controls", var path]:
        // устройства управления и их кнопки (PG.Game/Inputs/InputControls.cs) → вкладка «Управление»; зовёт engine/build.sh
        var naming = new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase, WriteIndented = true };
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new { devices = PG.InputControls.Devices }, naming) + "\n");
        return 0;
    case ["--logic"]:
        // сборщик графов «Логики»: строка JSON на граф → строка с кодом C# (PG.LogicGraph); держит редактор
        return PG.EditorHost.LogicServer.Run(requests, answers);
    case ["--constructs", var path]:
        // узлы-конструкции «Логики» (PG.LogicGraph/Constructs: Branch, ForEach, события…) → для редактора; зовёт engine/build.sh
        File.WriteAllText(path, PG.LogicGraph.ConstructCatalog.Describe() + "\n");
        return 0;
    case ["--graph-kinds", var path]:
        // свои виды графов движка ([GraphKind] в PG.Game) → для редактора; зовёт engine/build.sh
        var kinds = Engine().GraphKinds.ToDictionary(pair => pair.Key, pair => PG.EditorHost.GraphKindDescriber.Describe(pair.Value));
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(kinds, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n");
        return 0;
    case ["--graph-nodes", var graph, var path]:
        // узлы VFX Graph (PG.LogicGraph/Vfx) → для редактора; зовёт engine/build.sh. Shader Graph — в --graph-kinds
        File.WriteAllText(path, PG.LogicGraph.ConstructCatalog.Describe(graph) + "\n");
        return 0;
    case ["--components", var path]:
        // встроенные компоненты (struct с [AddComponentMenu]) → поля «Свойств» для редактора; зовёт engine/build.sh
        var fieldProblems = new List<string>();
        File.WriteAllText(path, PG.EditorHost.BuiltinComponents.Describe(fieldProblems) + "\n");
        foreach (var problem in fieldProblems)
            Console.Error.WriteLine($"[AddComponentMenu] {problem}");
        return fieldProblems.Count == 0 ? 0 : 1;
    case ["--describe", var path]:
        answers.WriteLine(Describer.Describe(LoadGame(path, Scripts())));
        return 0;
    case ["--editor", var path, var folder]:
        Console.SetOut(new ConsoleToEditor(answers));       // Console.WriteLine расширения — в «Консоль»
        // "-" или нет файла: расширений у проекта нет, работают встроенные окна («Свойства»)
        new PG.Editor.ExtensionHost(File.Exists(path) ? PG.Editor.ExtensionHost.Load(path) : null, new PG.Editor.Bridge(requests, answers), Path.GetFullPath(folder),
            new PG.EditorHost.PageServer.ExtensionPainter(Path.GetFullPath(folder))).Run();
        return 0;
    case ["--pganim", var from, var to]:
        try
        {
            var clip = PG.Core.Animation.UnityClipToPg.Convert(File.ReadLines(from));
            File.WriteAllText(to, clip.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or InvalidDataException)
        {
            Console.Error.WriteLine($"error: {e.Message}");
            return 1;
        }
    case ["--pages"]:
        PageServer.Run(requests, answers);
        return 0;
    case ["--pack"]:
        return PackCommand.Run(requests);
    case ["--sound"]:
        SoundServer.Run(requests, answers);
        return 0;
    case ["--lod-shots", var model, var folder, ..var rest]:          // снимки уровней подробности модели: LodShots
        return LodShots.Run(model, folder, rest.Length > 0 ? rest[0] : "");
    case ["--gamepads"]:
        GamepadWatch.Run(requests, answers);
        return 0;
    case [] when PlayerSetup.Find() is { } built:
        return PlayerRun.Play(built, LoadBuilt(built.Code));
    case ["--bench"] when PlayerSetup.Find() is { } built:          // собранная игра: «./Игра --bench» — замер на Steam Deck
        return PlayerRun.Bench(built, LoadBuilt(built.Code));
    case ["--player", var data] when PlayerSetup.Find(data) is { } built:
        return PlayerRun.Play(built, LoadBuilt(built.Code));
    case ["--player", var data, "--bench"] when PlayerSetup.Find(data) is { } built:
        return PlayerRun.Bench(built, LoadBuilt(built.Code));
    case ["--player", var data, "--check"] when PlayerSetup.Find(data) is { } built:
        return PlayerRun.Check(built, LoadBuilt(built.Code));
    case [var frame]:
        Run(new FrameMemory(frame), m => new PlayGame(new Messages(requests, answers), m, Engine(), preview: true));        // «Сцена» и Game — один мир
        return 0;
    case [var frame, "--code", var path]:
        // «Сцена» с кодом игры: видны его OnDrawGizmos. Схема компонентов ECS строится один раз при старте процесса,
        // поэтому после новой сборки редактор перезапускает этот процесс (engine/link.py), а не подгружает код на ходу
        Run(new FrameMemory(frame), m => new PlayGame(new Messages(requests, answers), m, LoadGame(path, Engine()), preview: true));
        return 0;
    case [var frame, "--play", var path]:
        Run(new FrameMemory(frame), m => new PlayGame(new Messages(requests, answers), m, LoadGame(path, Engine()), preview: false));
        return 0;
    default:
        Console.Error.WriteLine("usage: PG.EditorHost <frame file> [--play <game.dll>] | --describe <game.dll> | --gamepads");
        return 2;
}

static void Run(FrameMemory memory, Func<FrameMemory, HostGame> create)
{
    ShaderCache.Use(null);
    using (memory)
    using (var game = create(memory))
        game.Run(new GameContextHeadless(1280, 720));
    ShaderCache.Share();
}
