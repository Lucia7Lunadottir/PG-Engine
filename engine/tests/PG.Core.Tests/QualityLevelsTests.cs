using PG.Core;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Что получит картинка, когда сцена просит одно качество, а игрок выбрал другое (её настройки 18.12).</summary>
public class QualityLevelsTests
{
    [Theory]
    [InlineData("Full", "Full", true, "Full")]
    [InlineData("Full", "Low", true, "Low")]           // игрок ограничил сверху
    [InlineData("Low", "Full", true, "Low")]           // выше, чем просит сцена, не бывает
    [InlineData("Off", "Full", true, "Off")]           // сцена отражений не просит
    [InlineData("Full", "Full", false, "Off")]         // отражения или постобработка выключены
    [InlineData("Half", "что-то", true, "Half")]       // испорченный предел — без предела
    [InlineData("что-то", "Full", true, "Off")]
    public void Reflections_are_what_the_scene_asks_but_no_more_than_the_player_allows(string scene, string most, bool on, string expected) =>
        Assert.Equal(expected, QualityLevels.Reflections(scene, most, on));

    [Fact]
    public void Fog_rays_need_post_processing()
    {
        Assert.Equal(16, QualityLevels.FogSteps("High", true));
        Assert.Equal(8, QualityLevels.FogSteps("Low", true));
        Assert.Equal(0, QualityLevels.FogSteps("Off", true));
        Assert.Equal(0, QualityLevels.FogSteps("High", false));
    }

    [Fact]
    public void Water_levels()
    {
        Assert.Equal((false, false), QualityLevels.Water("Low"));
        Assert.Equal((true, false), QualityLevels.Water("Medium"));
        Assert.Equal((true, true), QualityLevels.Water("High"));
    }
}
