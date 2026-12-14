using System.Numerics;
using PG.Core.Animation;
using PG.Rendering.Animation;
using PG.Rendering.Assets;

namespace PG.EditorHost;

/// <summary>
/// Персонаж с контроллером анимаций. Обычно позу считает видеокарта (до трёх клипов разом); если клипов больше или поверх играют
/// ещё слои с костями, позу по костям смешивает процессор — таких персонажей бывает немного.
/// </summary>
public sealed class ControllerActor
{
    private const int OnCard = 3;               // столько клипов смешивает видеокарта

    private readonly AssetLibrary assets;
    private readonly ControllerPlayer player;
    private readonly List<MotionSample> samples = [];
    private readonly List<MixLayer> mix = [];
    private readonly Dictionary<string, Clip?> clips = [];
    private Matrix4x4[] bones = [];
    private bool wasGrounded = true, wasDashing;

    public ControllerActor(Controller controller, AssetLibrary assets)
    {
        this.assets = assets;
        player = new ControllerPlayer(controller, name => ClipOf(name) is { } clip ? (clip.Length, clip.Loop) : (1, true)) { EventsOf = name => ClipOf(name)?.Events ?? [] };
    }

    public ControllerPlayer Player => player;

    /// <summary>Скрипты состояний; null — в этом контроллере их нет.</summary>
    public StateScripts? Scripts { get; private set; }

    /// <summary>Подготовить скрипты состояний и рассказать о себе компоненту Animator.</summary>
    public void Attach(AnimatorParameters parameters, ObjectLink owner, GameCode code, Action<string> missing, Action<string, Exception> failed)
    {
        parameters.Attach(owner, player.Controller.Layers.Select(l => l.Name).ToList(), player.Weights);
        var scripts = new StateScripts(player, code.Behaviours, missing);
        if (!scripts.Any) return;
        scripts.Failed += failed;
        Scripts = scripts;
    }

    private Clip? ClipOf(string name) => clips.TryGetValue(name, out var clip) ? clip : clips[name] = assets.Clip(name);

    /// <summary>Клипы готовятся заранее, чтобы игра не вздрогнула на первом ударе.</summary>
    public void Prepare(PoseBank bank, Action<string, string> problem)
    {
        foreach (var name in player.Controller.Clips)
        {
            if (ClipOf(name) is not { } clip) problem("anim.missing", name);
            else if (bank.Matches(clip) > 0) bank.Get(clip);
            else if (clip.Shapes.Count == 0 && clip.Tracks.Count > 0) problem("anim.other_bones", name);
        }
    }

    // --- параметры --------------------------------------------------------------------------------
    /// <summary>Герой сам сообщает контроллеру очевидное: скорость, землю, прыжок, нажатые кнопки.</summary>
    public void Feed(AnimatorParameters parameters, Friflo.Engine.ECS.Entity entity, InputActions input)
    {
        if (entity.HasComponent<Movement>() && entity.HasComponent<CharacterController>())
        {
            FeedHero(entity.GetComponent<Movement>(), entity.GetComponent<CharacterController>(), entity.HasComponent<DashController>() && entity.GetComponent<DashController>().IsDashing);
            if (entity.HasComponent<FlyController>()) FeedFly(entity.GetComponent<FlyController>());
            foreach (var p in player.Controller.Parameters)
                if (p.Kind == ParameterKind.Trigger && input.Button(p.Name).Performed) player.Set(p.Name, 1);
        }
        else if (entity.HasComponent<NavAgent>())
        {
            ref readonly var agent = ref entity.GetComponent<NavAgent>();
            float speed = new Vector2(agent.Velocity.X, agent.Velocity.Z).Length();
            SetAll(agent.Speed > 0 ? Math.Min(1, speed / agent.Speed) : 0, "Move");
            SetAll(speed, "Speed", "MoveSpeed");
        }
        parameters.Take(player.Set);
    }

    private void FeedHero(in Movement hero, in CharacterController body, bool dashing)
    {
        float speed = new Vector2(body.Velocity.X, body.Velocity.Z).Length();
        SetAll(hero.AnimationMove < .01f ? 0 : hero.AnimationMove, "Move");
        SetAll(speed, "Speed", "MoveSpeed");
        SetAll(body.Velocity.Y, "VelocityY", "FallSpeed");
        SetAll(body.IsGrounded ? 1 : 0, "Ground", "Grounded", "IsGrounded");
        SetAll(hero.IsRunning ? 1 : 0, "Running", "IsRunning");
        if (wasGrounded && !body.IsGrounded && body.Velocity.Y > 1) SetAll(1, "Jump");
        if (dashing && !wasDashing) SetAll(1, "Dash", "Dodge");
        (wasGrounded, wasDashing) = (body.IsGrounded, dashing);
    }

    /// <summary>Полёт: параметры, как у AnimationFlyModule в WWT (FlyController.Animation).</summary>
    private void FeedFly(in FlyController fly)
    {
        foreach (var (value, names) in fly.Animation) SetAll(value, names);
    }

    private void SetAll(float value, params ReadOnlySpan<string> names)
    {
        foreach (var name in names) player.Set(name, value);
    }

    // --- поза ------------------------------------------------------------------------------------------
    /// <summary>correct — поправить позу: ноги на земле, взгляд. null — не надо.</summary>
    /// <summary>over — слои поверх контроллера (Override-дорожки Timeline); пусто — нет.</summary>
    public void Step(BatchedModel model, AnimatorParameters parameters, float delta, Action<BonePose>? correct, IReadOnlyList<MixLayer>? over = null)
    {
        player.Step(delta);
        for (int i = 0; i < player.Controller.Parameters.Count; i++)
            parameters.Remember(player.Controller.Parameters[i].Name, player.Values[i]);
        if (player.Controller.Layers.Count == 0) return;
        if (player.StateOf(0) >= 0)
            parameters.State = player.Controller.Layers[0].States[player.StateOf(0)].Name;
        Collect(model.Pose.Bank.Rig);
        if (over is { Count: > 0 }) mix.AddRange(over);
        if (correct is not null || mix.Count > 1 || mix[0].Clips.Count > OnCard) Mixed(model.Pose, correct);
        else Simple(model.Pose);
        ShowFace(model);
    }

    /// <summary>Слои, которые сейчас двигают кости. Первый — основной, он есть всегда.</summary>
    private void Collect(Rig rig)
    {
        mix.Clear();
        faces.Clear();
        for (int i = 0; i < player.Controller.Layers.Count; i++)
        {
            float weight = player.Weights[i];
            if (weight <= 0 && i > 0) continue;
            player.Samples(i, samples);
            var layer = new MixLayer { Weight = weight, Mask = player.Controller.Layers[i].Mask };
            foreach (var s in samples)
            {
                if (ClipOf(s.Clip) is not { } clip) continue;
                if (rig.MovesBones(clip)) layer.Clips.Add((clip, s.Part, s.Weight));
                if (clip.Shapes.Count > 0) faces.Add((clip, s.Part, s.Weight * weight));
            }
            if (i == 0 || layer.Clips.Count > 0) mix.Add(layer);
        }
    }

    private void Simple(SkinPose pose)
    {
        var (frames, weights, left) = (Vector4.Zero, Vector4.Zero, 1f);
        int n = 0;
        foreach (var (clip, part, weight) in mix[0].Clips.OrderByDescending(c => c.Weight).Take(OnCard))
        {
            var range = pose.Bank.Get(clip);
            (frames[n], weights[n]) = (range.First + part * (range.Frames - 1), weight);
            left -= weight;
            n++;
        }
        if (n == 0) (frames.X, weights.X, left) = (0, 1, 0);
        if (left > .001f) (frames[3], weights[3], frames[2], weights[2]) = (0, left, weights[2] > 0 ? frames[2] : 0, Math.Max(weights[2], 1e-5f));    // недостающее — исходная поза
        (pose.Frames, pose.FrameWeights) = (frames, weights);
    }

    private void Mixed(SkinPose pose, Action<BonePose>? correct)
    {
        if (bones.Length != pose.Bank.Bones) bones = new Matrix4x4[pose.Bank.Bones];
        pose.Bank.Rig.Mix(mix, bones, correct);
        pose.ShowMixed(bones);
    }

    private readonly List<(Clip Clip, float Part, float Weight)> faces = [];
    private readonly Dictionary<string, float> face = [];

    private void ShowFace(BatchedModel model)
    {
        if (faces.Count == 0 && face.Count == 0) return;
        face.Clear();
        foreach (var (clip, part, weight) in faces)
            foreach (var (name, frames) in clip.Shapes)
            {
                float value = frames[Math.Clamp((int)(part * (frames.Length - 1)), 0, frames.Length - 1)];
                face[name] = face.GetValueOrDefault(name) * (1 - weight) + value * weight;
            }
        model.ShowFace(face);
    }
}
