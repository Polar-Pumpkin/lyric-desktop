using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Visibility;
using Xunit;

namespace LyricOverlay.Core.Tests.V3;

public sealed class VisibilityEngineTests
{
    private static readonly LayoutRect Box = new(100, 100, 200, 50);

    private static VisibilityRules Rules(Action<VisibilityRules>? edit = null)
    {
        var rules = new VisibilityRules
        {
            HoverDim = true,
            HoverOpacity = 0.2,
            Fullscreen = FullscreenAction.Hide,
            FadeWhenPaused = true,
            PausedFadeDelaySeconds = 5,
        };
        edit?.Invoke(rules);
        return rules;
    }

    private static VisibilitySnapshot Snap(
        string? process = "explorer",
        bool fullscreen = false,
        bool playing = true,
        double pausedFor = 0,
        (double X, double Y)? cursor = null)
        => new(process, fullscreen, playing, pausedFor, cursor, new[] { Box, new LayoutRect(500, 500, 100, 100) });

    [Fact]
    public void Nothing_matching_shows_everything()
    {
        var decision = VisibilityEngine.Evaluate(Rules(), Snap());

        Assert.Null(decision.LayoutId);
        Assert.Equal(1, decision.GlobalOpacity);
        Assert.All(decision.PerElementOpacity, o => Assert.Equal(1, o));
    }

    // Priority table: process list > fullscreen > paused fade > hover dim.
    [Theory]
    // process rule beats fullscreen (dim instead of hide)
    [InlineData(ProcessAction.Dim, true, true, 0.0, VisibilityEngine.ProcessDimOpacity, null)]
    // process hide wins even while playing
    [InlineData(ProcessAction.Hide, false, true, 0.0, 0.0, null)]
    // process dim shadows paused fade
    [InlineData(ProcessAction.Dim, false, false, 60.0, VisibilityEngine.ProcessDimOpacity, null)]
    // process layout switch beats fullscreen hide, paused fade still applies below it
    [InlineData(ProcessAction.SwitchLayout, true, false, 60.0, 0.0, "obs")]
    [InlineData(ProcessAction.SwitchLayout, true, true, 0.0, 1.0, "obs")]
    public void Process_rule_has_top_priority(
        ProcessAction action, bool fullscreen, bool playing, double pausedFor, double expectedOpacity, string? expectedLayout)
    {
        var rules = Rules(r => r.Processes.Add(new ProcessRule { ProcessName = "OBS64.exe", Action = action, LayoutId = "obs" }));

        var decision = VisibilityEngine.Evaluate(rules, Snap("obs64", fullscreen, playing, pausedFor));

        Assert.Equal(expectedOpacity, decision.GlobalOpacity);
        Assert.Equal(expectedLayout, decision.LayoutId);
    }

    [Fact]
    public void Fullscreen_hides_when_no_process_rule_matches()
    {
        var rules = Rules(r => r.Processes.Add(new ProcessRule { ProcessName = "obs64", Action = ProcessAction.Dim }));

        var decision = VisibilityEngine.Evaluate(rules, Snap("game", fullscreen: true));

        Assert.Equal(0, decision.GlobalOpacity);
    }

    [Fact]
    public void Fullscreen_layout_switch_leaves_paused_fade_in_effect()
    {
        var rules = Rules(r =>
        {
            r.Fullscreen = FullscreenAction.SwitchLayout;
            r.FullscreenLayoutId = "mini";
        });

        var playing = VisibilityEngine.Evaluate(rules, Snap(fullscreen: true));
        var paused = VisibilityEngine.Evaluate(rules, Snap(fullscreen: true, playing: false, pausedFor: 10));

        Assert.Equal("mini", playing.LayoutId);
        Assert.Equal(1, playing.GlobalOpacity);
        Assert.Equal("mini", paused.LayoutId);
        Assert.Equal(0, paused.GlobalOpacity);
    }

    [Fact]
    public void Fullscreen_none_does_nothing()
    {
        var decision = VisibilityEngine.Evaluate(Rules(r => r.Fullscreen = FullscreenAction.None), Snap(fullscreen: true));

        Assert.Equal(1, decision.GlobalOpacity);
        Assert.Null(decision.LayoutId);
    }

    [Fact]
    public void Fullscreen_switch_without_layout_is_ignored()
    {
        var rules = Rules(r => r.Fullscreen = FullscreenAction.SwitchLayout);

        var decision = VisibilityEngine.Evaluate(rules, Snap(fullscreen: true));

        Assert.Null(decision.LayoutId);
        Assert.Equal(1, decision.GlobalOpacity);
    }

    [Theory]
    [InlineData(true, 0.0, 1.0)]
    [InlineData(false, 4.9, 1.0)]
    [InlineData(false, 5.0, 0.0)]
    public void Paused_fade_waits_for_the_delay(bool playing, double pausedFor, double expected)
    {
        var decision = VisibilityEngine.Evaluate(Rules(), Snap(playing: playing, pausedFor: pausedFor));

        Assert.Equal(expected, decision.GlobalOpacity);
    }

    [Fact]
    public void Paused_fade_off_keeps_the_overlay()
    {
        var decision = VisibilityEngine.Evaluate(Rules(r => r.FadeWhenPaused = false), Snap(playing: false, pausedFor: 60));

        Assert.Equal(1, decision.GlobalOpacity);
    }

    [Fact]
    public void Hover_dims_only_the_hovered_element()
    {
        var decision = VisibilityEngine.Evaluate(Rules(), Snap(cursor: (150, 120)));

        Assert.Equal(1, decision.GlobalOpacity);
        Assert.Equal(0.2, decision.PerElementOpacity[0]);
        Assert.Equal(1, decision.PerElementOpacity[1]);
    }

    [Fact]
    public void Hover_counts_the_margin_around_an_element()
    {
        var near = VisibilityEngine.Evaluate(Rules(), Snap(cursor: (Box.Right + VisibilityEngine.HoverMargin - 1, 120)));
        var far = VisibilityEngine.Evaluate(Rules(), Snap(cursor: (Box.Right + VisibilityEngine.HoverMargin + 1, 120)));

        Assert.Equal(0.2, near.PerElementOpacity[0]);
        Assert.Equal(1, far.PerElementOpacity[0]);
    }

    [Fact]
    public void Hover_combines_with_a_dimming_rule_but_not_a_hiding_one()
    {
        var dimRules = Rules(r => r.Processes.Add(new ProcessRule { ProcessName = "obs64", Action = ProcessAction.Dim }));
        var dimmed = VisibilityEngine.Evaluate(dimRules, Snap("obs64", cursor: (150, 120)));
        var hidden = VisibilityEngine.Evaluate(Rules(), Snap(fullscreen: true, cursor: (150, 120)));

        Assert.Equal(VisibilityEngine.ProcessDimOpacity, dimmed.GlobalOpacity);
        Assert.Equal(0.2, dimmed.PerElementOpacity[0]);
        Assert.Equal(0, hidden.GlobalOpacity);
        Assert.Equal(1, hidden.PerElementOpacity[0]);
    }

    [Fact]
    public void Hover_off_or_no_cursor_never_dims()
    {
        var off = VisibilityEngine.Evaluate(Rules(r => r.HoverDim = false), Snap(cursor: (150, 120)));
        var noCursor = VisibilityEngine.Evaluate(Rules(), Snap());

        Assert.Equal(1, off.PerElementOpacity[0]);
        Assert.Equal(1, noCursor.PerElementOpacity[0]);
    }

    [Fact]
    public void Empty_bounds_are_never_hovered()
    {
        Assert.False(VisibilityEngine.IsHovered(default, (0, 0)));
    }

    [Theory]
    [InlineData("obs64.exe", "OBS64")]
    [InlineData("obs64", "obs64.EXE")]
    [InlineData(" Obs64.exe ", "obs64")]
    public void Process_names_match_ignoring_case_and_exe(string rule, string foreground)
    {
        var rules = new[] { new ProcessRule { ProcessName = rule } };

        Assert.NotNull(VisibilityEngine.MatchProcess(rules, foreground));
    }

    [Fact]
    public void First_matching_process_rule_wins_and_incomplete_switches_are_skipped()
    {
        var rules = new[]
        {
            new ProcessRule { ProcessName = "game", Action = ProcessAction.SwitchLayout, LayoutId = "" },
            new ProcessRule { ProcessName = "game", Action = ProcessAction.Dim },
            new ProcessRule { ProcessName = "game", Action = ProcessAction.Hide },
        };

        Assert.Equal(ProcessAction.Dim, VisibilityEngine.MatchProcess(rules, "game")!.Action);
        Assert.Null(VisibilityEngine.MatchProcess(rules, null));
        Assert.Null(VisibilityEngine.MatchProcess(rules, "other"));
    }
}

public sealed class VisibilityFaderTests
{
    private static VisibilityDecision Target(double global, params double[] elements) => new(null, global, elements);

    [Fact]
    public void Full_fade_takes_250ms()
    {
        var fader = new VisibilityFader();

        fader.Step(Target(0, 1), 0.125);
        Assert.Equal(0.5, fader.Global, 6);
        Assert.True(fader.Animating);

        fader.Step(Target(0, 1), 0.125);
        Assert.Equal(0, fader.Global, 6);
        Assert.False(fader.Animating);
    }

    [Fact]
    public void Elements_fade_independently_and_reset_on_count_change()
    {
        var fader = new VisibilityFader();
        fader.Step(Target(1, 0.2, 1), 1);
        Assert.Equal(0.2, fader.Elements[0], 6);
        Assert.Equal(1, fader.Elements[1]);

        fader.Step(Target(1, 0.2, 1, 1), 0);
        Assert.All(fader.Elements, e => Assert.Equal(1, e));
    }

    [Fact]
    public void Reset_jumps_back_to_shown()
    {
        var fader = new VisibilityFader();
        fader.Step(Target(0, 0), 1);

        fader.Reset();

        Assert.Equal(1, fader.Global);
        Assert.Equal(1, fader.Elements[0]);
        Assert.False(fader.Animating);
    }

    [Fact]
    public void Pause_timer_counts_from_the_first_paused_sample()
    {
        var timer = new PauseTimer();

        Assert.Equal(0, timer.Sample(true, 1000));
        Assert.Equal(0, timer.Sample(false, 2000));
        Assert.Equal(3, timer.Sample(false, 5000));
        Assert.Equal(0, timer.Sample(true, 6000));
        Assert.Equal(0, timer.Sample(false, 7000));
    }
}
