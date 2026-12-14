namespace PG;

/// <summary>
/// Звук — файл wav, mp3, ogg, flac. Поле в скрипте: <c>public AudioClipLink Hit;</c> — в «Свойствах» выбор файла;
/// сыграть: <c>Audio.Play(Hit, transform.Position);</c> или <c>sound.Play(Hit);</c>.
/// </summary>
[AssetFiles("wav", "mp3", "ogg", "flac")]
public readonly struct AudioClipLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
