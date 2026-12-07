using PG.EditorHost;
using Stride.Games;

// Аргумент: файл общей памяти для картинки. Команды — через stdin, ответы — через stdout.
var answers = Console.Out;
Console.SetOut(Console.Error);      // сообщения библиотек не должны попасть в разговор с редактором

using var memory = new FrameMemory(args[0]);
using var game = new EditorGame(new Messages(Console.In, answers), memory);
game.Run(new GameContextHeadless(1280, 720));
