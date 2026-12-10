using System.Text.Json;
using PG.Core;
using PG.Rendering;
using PG.Rendering.Assets;
using PG.Sounds;
using Stride.Core.Mathematics;
using Entity = Friflo.Engine.ECS.Entity;

namespace PG.EditorHost;

/// <summary>Звук идущей игры.</summary>
public sealed class PlaySound : IDisposable
{
    private const float TellEvery = .066f;

    private readonly AudioPlayer player;
    private readonly Messages messages;
    private bool watched;
    private float wait;

    public PlaySound(World world, SceneView view, AssetLibrary assets, Messages messages)
    {
        this.messages = messages;
        string? Find(string name)
        {
            var files = new ProjectFiles();
            if (assets.Folder is { } home) files.Open(home);
            var found = files.Find(name);
            return found is not null && VideoFiles.IsVideo(name) ? VideoFiles.AudioOf(found) : found;      // ролик в Clip — его звук
        }
        System.Numerics.Matrix4x4? Where(string id)
        {
            if (view.Find(id) is not { } entity) return null;
            entity.Transform.UpdateWorldMatrix();
            var m = entity.Transform.WorldMatrix;
            return new(m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44);
        }
        player = new AudioPlayer(world, Find, Where, Environment.GetEnvironmentVariable("PG_SILENT") == "1");
        player.Missing += file => messages.Send(new { type = "error", key = "play.no_sound", text = file });
        world.Sound = player;
    }

    public void UseMixer(JsonElement groups)
    {
        if (groups.ValueKind == JsonValueKind.Array && groups.GetArrayLength() > 0) player.Use(groups.EnumerateArray().Select(MixGroup.Read).ToList());
    }

    public bool Muted { set => player.Muted = value; }

    /// <summary>Открыт «Микшер»: ему нужны полоски громкости.</summary>
    public bool Watched { set => watched = value; }

    /// <summary>hero — за кем следит камера: уши у него, а не у камеры. null — слушает камера.</summary>
    public void Step(Matrix view, Entity? hero, float delta, bool run)
    {
        var eye = Matrix.Invert(view);
        var at = new System.Numerics.Vector3(eye.M41, eye.M42, eye.M43);
        if (hero is { IsNull: false } h && h.HasComponent<PG.Transform>())
        {
            at = h.GetComponent<PG.Transform>().Position;
            if (h.HasComponent<CharacterBody>()) at.Y += h.GetComponent<CharacterBody>().Feet + h.GetComponent<CharacterBody>().Height * .9f;
        }
        player.Step(new Listener(at, System.Numerics.Vector3.Normalize(new(eye.M11, eye.M12, eye.M13)), hero ?? default), delta, run);
        wait -= delta;
        if (!watched || wait > 0 || player.Mixer is not { } mixer) return;
        wait = TellEvery;
        messages.Send(new { type = "levels", levels = mixer.Names.ToDictionary(n => n, mixer.Level) });
    }

    public void Dispose() => player.Dispose();
}
