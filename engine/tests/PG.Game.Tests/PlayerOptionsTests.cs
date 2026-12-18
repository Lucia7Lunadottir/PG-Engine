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
        Assert.Equal(false, PlayerOptions.Quality["Reflections"]);
        Assert.Equal("Off", PlayerOptions.Quality["FogRays"]);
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
}
