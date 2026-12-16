using System.Text;

namespace PG;

/// <summary>Таблица переводов: файл CSV (или TSV), первый столбец — key, остальные — языки. Общая у игры и редактора (TextTables).</summary>
public sealed class LocalizationTable
{
    public const string KeyHeader = "key";

    public List<string> Languages { get; } = [];
    public List<(string Key, string[] Values)> Rows { get; } = [];

    /// <summary>Чем разделены столбцы: запятая (CSV) или табуляция (TSV) — редактор пишет файл обратно тем же.</summary>
    public char Mark { get; private set; } = ',';

    /// <summary>null — это не таблица переводов.</summary>
    public static LocalizationTable? Parse(string text)
    {
        int end = text.IndexOfAny(['\r', '\n']);
        bool tabs = (end < 0 ? text : text[..end]).Contains('\t');
        var lines = Split(text.TrimStart('﻿'), tabs ? '\t' : ',');
        if (lines.Count == 0 || !lines[0][0].Trim().Equals(KeyHeader, StringComparison.OrdinalIgnoreCase))
            return null;
        var table = new LocalizationTable { Mark = tabs ? '\t' : ',' };
        table.Languages.AddRange(lines[0].Skip(1).Select(l => l.Trim()));
        foreach (var line in lines.Skip(1).Where(l => l[0].Trim().Length > 0))
            table.Rows.Add((line[0].Trim(), [.. Enumerable.Range(1, table.Languages.Count).Select(i => i < line.Count ? line[i] : "")]));
        return table;
    }

    /// <summary>В кавычках бывает что угодно, кавычка удваивается. Без кавычек запятая с пробелом — часть текста: «Привет, мир».</summary>
    private static List<List<string>> Split(string text, char mark)
    {
        var lines = new List<List<string>>();
        var line = new List<string>();
        var field = new StringBuilder();
        bool inside = false, quoted = false;
        void EndField()
        {
            line.Add(quoted ? field.ToString() : field.ToString().Trim());
            field.Clear();
            quoted = false;
        }
        void EndLine()
        {
            EndField();
            if (line.Exists(f => f.Length > 0)) lines.Add(line);
            line = [];
        }
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i], next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (inside)
            {
                if (c != '"') field.Append(c);
                else if (next == '"')
                {
                    field.Append(c);
                    i++;
                }
                else if (next == mark || next is '\r' or '\n' or '\0') inside = false;
                else field.Append(c);           // одинокая кавычка внутри текста
            }
            else if (c == '"' && string.IsNullOrWhiteSpace(field.ToString()))
            {
                (inside, quoted) = (true, true);
                field.Clear();
            }
            else if (c == mark && (mark == '\t' || next != ' ')) EndField();
            else if (c == '\n') EndLine();
            else if (c != '\r') field.Append(c);
        }
        if (field.Length > 0 || line.Count > 0) EndLine();
        return lines;
    }
}
