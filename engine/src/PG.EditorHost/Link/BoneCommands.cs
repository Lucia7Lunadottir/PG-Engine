using System.Numerics;
using PG.Core;
using PG.Core.Animation;
using PG.Rendering;
using PG.Rendering.Animation;
using PG.Rendering.Assets;

namespace PG.EditorHost;

/// <summary>
/// Кости в «Сцене», как в Unity (её 10.12): редактор спрашивает скелет выделенной модели в позе клипа — рисует кости и даёт
/// их выделить; гизмо крутит или двигает кость — движок отвечает, какой Turn или Place записать в ключ (математика —
/// <see cref="BoneHandles"/>). Сообщения: skeleton → skeleton, bone_turn и bone_move → bone_key. См. docs/PROTOCOL.md.
/// </summary>
public sealed class BoneCommands(AssetLibrary assets, SceneView view, Messages messages)
{
    public void AddTo(Commands commands)
    {
        commands.On("skeleton", m => Skeleton(new ComponentReader(m)));
        commands.On("bone_turn", m => Key(new ComponentReader(m), "Turn"));
        commands.On("bone_move", m => Key(new ComponentReader(m), "Place"));
        commands.On("bone_reach", m => Reach(new ComponentReader(m)));
    }

    private (Rig Rig, Clip? Clip, int Frame, Matrix4x4 Place)? Pose(ComponentReader request)
    {
        if (view.Find(request.Text("id", ""))?.Get<BatchedModel>() is not { } model) return null;
        var clip = assets.Clip(request.Text("clip", ""));
        int frame = clip is null ? 0 : (int)MathF.Round(Math.Clamp(request.Float("time", 0) / clip.Length, 0, 1) * (clip.Frames - 1));
        model.Entity.Transform.UpdateWorldMatrix();
        return (model.Pose.Bank.Rig, clip, frame, model.Entity.Transform.WorldMatrix.ToNumerics());
    }

    private BoneLook[]? Look(ComponentReader request) => Pose(request) is { } p ? p.Rig.Look(p.Clip, p.Frame, p.Place) : null;

    /// <summary>Auto IK: кость тянут к точке, поворачиваются её родители (<see cref="Rig.Reach"/>) — ключ Turn каждому.</summary>
    private void Reach(ComponentReader request)
    {
        if (Pose(request) is not { } p) return;
        Vector3? hint = request.Json("hint").ValueKind == System.Text.Json.JsonValueKind.Array ? request.Vector("hint", Vector3.Zero) : null;      // куда сгибать колено (Hint)
        var turns = p.Rig.Reach(p.Clip, p.Frame, p.Place, request.Text("bone", ""), request.Vector("target", Vector3.Zero), (int)request.Float("chain", 2), hint);
        messages.Send(new
        {
            type = "bone_keys", id = request.Text("id", ""), gesture = request.Text("gesture", ""),
            keys = turns.Select(t => new { bone = t.Name, value = new[] { t.Turn.X, t.Turn.Y, t.Turn.Z } }),
        });
    }

    private void Skeleton(ComponentReader request)
    {
        var look = Look(request) ?? [];
        static float[] Of(Vector3 v) => [v.X, v.Y, v.Z];
        messages.Send(new
        {
            type = "skeleton", id = request.Text("id", ""),
            bones = look.Select(b => new
            {
                name = b.Name, parent = b.Parent, joint = b.Joint, at = Of(b.World.Translation),
                axes = new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ }.Select(a => Of(Vector3.Normalize(Vector3.TransformNormal(a, b.World)))),
            }),
        });
    }

    private void Key(ComponentReader request, string kind)
    {
        var name = request.Text("bone", "");
        if (Look(request)?.FirstOrDefault(b => b.Name == name) is not { Name: not null } bone) return;
        var start = request.Vector("start", Vector3.Zero);
        var value = kind == "Turn"
            ? BoneHandles.Rotated(bone, start, request.Vector("axis", Vector3.UnitY), request.Float("angle", 0))
            : BoneHandles.Moved(bone, start, request.Vector("shift", Vector3.Zero));
        messages.Send(new { type = "bone_key", id = request.Text("id", ""), kind, bone = name, gesture = request.Text("gesture", ""), value = new[] { value.X, value.Y, value.Z } });
    }
}
