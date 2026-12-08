using System.Reflection;
using PG;
using PG.EditorHost;
using Stride.Games;

// PG.EditorHost <файл картинки>                 — рисовать сцену для редактора
// PG.EditorHost <файл картинки> --play <игра>   — запустить игру
// PG.EditorHost <файл картинки> --preview         — вид из камеры, игра стоит
// PG.EditorHost --describe <игра>               — перечислить компоненты игры
// PG.EditorHost --editor <расширения> <проект> — расширения редактора на C#
// PG.EditorHost --pages                         — раскладывать страницы HTML для дизайнера
// PG.EditorHost --sound                         — послушать файл звука
// PG.EditorHost --player <папка Data> [--check] — собранная игра; без слов тоже, если Data рядом
// PG.EditorHost --pack                          — зашифровать файлы игры для сборки
// PG.EditorHost --gamepads                      — следить за геймпадами
// Разговор — через stdin и stdout, журнал — в stderr. См. docs/PROTOCOL.md.
var answers = Console.Out;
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
    CanvasComponents.AddTo(code);
    NavComponents.AddTo(code);
    LanguageComponents.AddTo(code);
    Particles.AddTo(code);
    Vfx.AddTo(code);
    Application.AddTo(code);
    PG.Cameras.CameraComponents.AddTo(code);
    return code;
}

switch (args)
{
    case ["--describe", var path]:
        answers.WriteLine(Describer.Describe(LoadGame(path, Scripts())));
        return 0;
    case ["--editor", var path, var folder]:
        Console.SetOut(new ConsoleToEditor(answers));       // Console.WriteLine расширения — в «Консоль»
        new PG.Editor.ExtensionHost(PG.Editor.ExtensionHost.Load(path), new PG.Editor.Bridge(Console.In, answers), Path.GetFullPath(folder)).Run();
        return 0;
    case ["--pages"]:
        PageServer.Run(Console.In, answers);
        return 0;
    case ["--pack"]:
        return PackCommand.Run(Console.In);
    case ["--sound"]:
        SoundServer.Run(Console.In, answers);
        return 0;
    case ["--gamepads"]:
        GamepadWatch.Run(Console.In, answers);
        return 0;
    case [] when PlayerSetup.Find() is { } built:
        return PlayerRun.Play(built, LoadBuilt(built.Code));
    case ["--player", var data] when PlayerSetup.Find(data) is { } built:
        return PlayerRun.Play(built, LoadBuilt(built.Code));
    case ["--player", var data, "--bench"] when PlayerSetup.Find(data) is { } built:
        return PlayerRun.Bench(built, LoadBuilt(built.Code));
    case ["--player", var data, "--check"] when PlayerSetup.Find(data) is { } built:
        return PlayerRun.Check(built, LoadBuilt(built.Code));
    case [var frame]:
        Run(new FrameMemory(frame), m => new EditorGame(new Messages(Console.In, answers), m));
        return 0;
    case [var frame, "--preview"]:
        Run(new FrameMemory(frame), m => new PlayGame(new Messages(Console.In, answers), m, Engine(), preview: true));
        return 0;
    case [var frame, "--play", var path]:
        Run(new FrameMemory(frame), m => new PlayGame(new Messages(Console.In, answers), m, LoadGame(path, Engine()), preview: false));
        return 0;
    default:
        Console.Error.WriteLine("usage: PG.EditorHost <frame file> [--play <game.dll> | --preview] | --describe <game.dll> | --gamepads");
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
