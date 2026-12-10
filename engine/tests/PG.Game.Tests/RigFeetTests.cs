using Friflo.Engine.ECS;
using PG.Core.Animation;
using Xunit;

namespace PG.Game.Tests;

/// <summary>Rig с галочкой FootIK ставит на землю ноги по типу скелета, без выбора костей (её слова 10.12: «автоматизации нет»).</summary>
public class RigFeetTests
{
    private static Entity With(params IComponent[] parts)
    {
        var entity = new EntityStore().CreateEntity();
        foreach (var part in parts)
            switch (part)
            {
                case CharacterRig rig: entity.AddComponent(rig); break;
                case FootIK foot: entity.AddComponent(foot); break;
            }
        return entity;
    }

    [Theory]
    [InlineData(RigMap.Pony, "LeftArm,RightArm,LeftLeg,RightLeg")]
    [InlineData(RigMap.Humanoid, "LeftLeg,RightLeg")]
    public void Feet_follow_the_skeleton_kind(string kind, string feet)
    {
        var found = BoneGoals.Grounding(With(new CharacterRig { Type = kind, FootIK = true, Reach = .4f }));
        Assert.Equal(feet, found?.Feet);
        Assert.Equal("Hips", found?.Hips);
    }

    [Fact]
    public void Off_or_absent_means_nothing_and_own_FootIK_wins()
    {
        Assert.Null(BoneGoals.Grounding(With(new CharacterRig { Type = RigMap.Pony, FootIK = false })));
        Assert.Null(BoneGoals.Grounding(With()));
        Assert.Equal("Hoof", BoneGoals.Grounding(With(new CharacterRig { Type = RigMap.Pony, FootIK = true }, new FootIK { Feet = "Hoof" }))?.Feet);
    }
}
