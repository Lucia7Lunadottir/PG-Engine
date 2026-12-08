using System.Text.Json;
using PG.Core;
using PG.Rendering;
using PG.Rendering.Assets;
using PG.Sounds;
using Stride.Core.Mathematics;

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
            return files.Find(name);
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

    public void Step(Matrix view, float delta, bool run)
    {
        var eye = Matrix.Invert(view);
        static System.Numerics.Vector3 To(Vector3 v) => new(v.X, v.Y, v.Z);
        player.Step(new Listener(To(eye.TranslationVector), To(-new Vector3(eye.M31, eye.M32, eye.M33)), To(new Vector3(eye.M21, eye.M22, eye.M23))), delta, run);
        wait -= delta;
        if (!watched || wait > 0 || player.Mixer is not { } mixer) return;
        wait = TellEvery;
        messages.Send(new { type = "levels", levels = mixer.Names.ToDictionary(n => n, mixer.Level) });
    }

    public void Dispose() => player.Dispose();
}
