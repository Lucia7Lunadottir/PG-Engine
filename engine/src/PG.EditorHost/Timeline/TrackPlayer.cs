using PG.Core.Timeline;

namespace PG.EditorHost.Timeline;

/// <summary>
/// Кадр одного Director для дорожек. Time — где мы сейчас, Previous — где были в прошлом кадре (для сигналов),
/// Playing — идёт ли (на паузе звук молчит, а поза держится). Target — кто на самом деле стоит за дорожкой (Bindings у Director).
/// </summary>
public readonly record struct TrackFrame(string Director, float Time, float Previous, bool Playing, float Delta, Func<TimelineTrack, string> Target);

/// <summary>Проигрывает дорожки одного вида. Новый вид дорожки — новый класс, остальное не меняется.</summary>
public interface ITrackPlayer
{
    bool Fits(TimelineTrack track);

    void Play(TimelineTrack track, in TrackFrame frame);

    /// <summary>Director остановили или убрали: вернуть то, что дорожка держала (позу, субтитры, звук).</summary>
    void Stop(TimelineTrack track, string director, string target);
}

/// <summary>Основа для проигрывателя дорожек одного вида: проверка вида уже сделана.</summary>
public abstract class TrackPlayer<T> : ITrackPlayer where T : TimelineTrack
{
    public bool Fits(TimelineTrack track) => track is T;

    public void Play(TimelineTrack track, in TrackFrame frame) => Play((T)track, frame);

    public void Stop(TimelineTrack track, string director, string target) => Stop((T)track, director, target);

    protected abstract void Play(T track, in TrackFrame frame);

    protected virtual void Stop(T track, string director, string target) { }

    /// <summary>Свой ключ для каждой пары Director и дорожка: один Timeline может идти у двух Director сразу.</summary>
    protected static string KeyOf(string director, TimelineTrack track) => director + "/" + track.Id;
}
