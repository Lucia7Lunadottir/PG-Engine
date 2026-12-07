using System.Text;
using System.Text.Json;

namespace PG.EditorHost;

/// <summary>Console.WriteLine расширения становится сообщением редактору и не портит разговор с ним.</summary>
public sealed class ConsoleToEditor(TextWriter answers) : TextWriter
{
    private readonly StringBuilder line = new();

    public override Encoding Encoding => Encoding.UTF8;

    public override void Write(char value)
    {
        if (value == '\r') return;
        if (value != '\n')
        {
            line.Append(value);
            return;
        }
        answers.WriteLine(JsonSerializer.Serialize(new { type = "log", text = line.ToString() }));
        answers.Flush();
        line.Clear();
    }
}
