using PG.Settings;
using Xunit;

namespace PG.Game.Tests;

/// <summary>Настройки игрока из меню игры (её «Настройки» из World without Time, 18.12): что они меняют.</summary>
public class PlayerOptionsTests
{
    [Fact]
    public void Render_scale_picks_the_upscaling_mode()
    {
        PlayerOptions.Reset();
        PlayerOptions.SetRenderScale(1.25f);
        Assert.Equal("Off", PlayerOptions.Quality["Upscaling"]);
        PlayerOptions.SetRenderScale(.7f);
        Assert.Equal("Quality", PlayerOptions.Quality["Upscaling"]);
        PlayerOptions.SetRenderScale(.3f);
        Assert.Equal("Performance", PlayerOptions.Quality["Upscaling"]);
    }

    [Fact]
    public void Post_processing_off_turns_off_heavy_effects_and_reset_forgets()
    {
        PlayerOptions.Reset();
        int told = 0;
        void Count() => told++;
        PlayerOptions.QualityChanged += Count;
        PlayerOptions.SetPostProcessing(false);
        PlayerOptions.QualityChanged -= Count;
        Assert.Equal(1, told);
        Assert.Equal(false, PlayerOptions.Quality["PostProcessing"]);     // общий выключатель: уровни отражений и тумана помнятся
        Assert.False(PlayerOptions.Quality.ContainsKey("Reflections"));
        PlayerOptions.Reset();
        Assert.Empty(PlayerOptions.Quality);
        Assert.Null(PlayerOptions.Fullscreen);
    }

    [Fact]
    public void Shadow_distance_is_kept_in_range()
    {
        PlayerOptions.Reset();
        PlayerOptions.SetShadowDistance(5);
        Assert.Equal(10f, PlayerOptions.Quality["ShadowDistance"]);
        PlayerOptions.Reset();
    }

    [Fact]
    public void Quality_rows_of_her_settings_menu_become_quality_values()
    {
        // 18.12 её просьба: в настройках не было отражений, травы, воды, тумана, освещения Plasma
        PlayerOptions.Reset();
        PlayerOptions.SetReflections(0);
        Assert.Equal((false, "Low"), ((bool)PlayerOptions.Quality["Reflections"], (string)PlayerOptions.Quality["ReflectionLevel"]));
        PlayerOptions.SetReflections(2);
        Assert.Equal((true, "Half"), ((bool)PlayerOptions.Quality["Reflections"], (string)PlayerOptions.Quality["ReflectionLevel"]));
        PlayerOptions.SetGrass(0);
        Assert.Equal(0f, PlayerOptions.Quality["Grass"]);
        PlayerOptions.SetGrass(3);
        Assert.Equal(1f, PlayerOptions.Quality["Grass"]);
        PlayerOptions.SetWater(0);
        Assert.Equal("Low", PlayerOptions.Quality["Water"]);
        PlayerOptions.SetFog(1);
        Assert.Equal("Low", PlayerOptions.Quality["FogRays"]);
        PlayerOptions.SetLighting(0);
        Assert.Equal("Low", PlayerOptions.Quality["PlasmaDetail"]);
        PlayerOptions.Reset();
    }
}
