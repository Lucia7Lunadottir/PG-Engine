using PG.Editor.Inspector;

namespace PG.Editor.Timeline;

/// <summary>
/// Меню окна Timeline по правой кнопке: у клипа, у дорожки, у пустого места — и меню «＋» с видами дорожек.
/// Сами действия делает окно (<see cref="TimelineWindow"/>); здесь — только какие пункты когда показать.
/// </summary>
public static class TimelineMenus
{
    private static string W(string key) => EditorWords.Of(key);

    /// <summary>Меню «добавить дорожку»: все виды дорожек.</summary>
    public static PopupMenu Tracks(TimelineWindow window)
    {
        var menu = new PopupMenu();
        AddKinds(menu, window);
        return menu;
    }

    private static void AddKinds(PopupMenu menu, TimelineWindow window)
    {
        foreach (var kind in TimelineDocument.Kinds)
            menu.Add(W($"timeline.track_{kind.ToLowerInvariant()}"), () => window.AddTrack(kind));
    }

    /// <summary>Меню для того, что под мышью: клип (track и item), дорожка (item меньше нуля) или пустое место (track меньше нуля).</summary>
    public static PopupMenu For(TimelineWindow window, int track, int item, double time)
    {
        if (track < 0) return Tracks(window);
        var doc = window.Document;
        var data = doc.Track(track);
        bool locked = data["locked"]?.GetValue<bool>() == true;
        bool muted = data["muted"]?.GetValue<bool>() == true;
        var menu = new PopupMenu();
        if (item >= 0)
        {
            var clip = TimelineDocument.Spots(data)[item]!;
            menu.Add(W("timeline.duplicate"), () => window.Duplicate(track, item), !locked);
            if (TimelineDocument.HasClips(data))
            {
                bool inside = TimelineEdits.CanSplit(doc, track, item, window.Strip.Time);
                menu.Add(W("timeline.split"), () => window.Split(track, item), inside && !locked);
                bool blended = TimelineDocument.Number(clip, "blendIn") > 0 || TimelineDocument.Number(clip, "blendOut") > 0;
                if (blended) menu.Add(W("timeline.clear_blend"), () => window.ClearBlend(track, item), !locked);
            }
            menu.Add(W("timeline.delete_clip"), () => window.Remove(track, item), !locked);
            menu.AddSeparator();
        }
        menu.Add(W("timeline.add_clip_here"), () => window.AddItem(track, time), !locked);
        menu.AddSeparator();
        bool main = TimelineDocument.KindOf(data) == "Animation" && data["override"]?.GetValue<bool>() != true;
        if (main) menu.Add(W("timeline.add_override"), () => window.AddOverride(track));
        menu.Add(W(muted ? "timeline.unmute" : "timeline.mute"), () => window.ToggleFlag(track, "muted"));
        menu.Add(W(locked ? "timeline.unlock" : "timeline.lock"), () => window.ToggleFlag(track, "locked"));
        menu.AddSeparator();
        menu.Add(W("timeline.duplicate_track"), () => window.DuplicateTrack(track));
        menu.Add(W("timeline.track_up"), () => window.MoveTrack(track, -1), track > 0);
        menu.Add(W("timeline.track_down"), () => window.MoveTrack(track, 1), track + 1 < doc.Tracks.Count);
        menu.AddSeparator();
        menu.Add(W("timeline.delete_track"), () => window.Remove(track, -1));
        return menu;
    }
}
