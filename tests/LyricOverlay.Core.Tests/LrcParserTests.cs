using LyricOverlay.Core.Lyrics;

namespace LyricOverlay.Core.Tests;

public sealed class LrcParserTests
{
    [Fact]
    public void Parse_TimestampWithFraction_ProducesLineWithSeconds()
    {
        var lines = LrcParser.Parse("[01:23.45]海阔天空");

        var line = Assert.Single(lines);
        Assert.Equal(83.45, line.TimeSeconds, 3);
        Assert.Equal("海阔天空", line.Text);
        Assert.Null(line.Translation);
    }

    [Fact]
    public void Parse_TimestampWithoutFraction_StillParses()
    {
        var lines = LrcParser.Parse("[01:23]风雨中");

        var line = Assert.Single(lines);
        Assert.Equal(83, line.TimeSeconds, 3);
        Assert.Equal("风雨中", line.Text);
    }

    [Fact]
    public void Parse_TimestampWithMillisecondPrecision_Parses()
    {
        var lines = LrcParser.Parse("[00:01.123]text");

        Assert.Equal(1.123, Assert.Single(lines).TimeSeconds, 3);
    }

    [Fact]
    public void Parse_HourMinuteSecondTimestamp_Parses()
    {
        var lines = LrcParser.Parse("[01:02:03.50]text");

        Assert.Equal(3723.5, Assert.Single(lines).TimeSeconds, 3);
    }

    [Fact]
    public void Parse_MultipleTimestampsOnLine_ExpandsToOneLinePerTimestamp()
    {
        var lines = LrcParser.Parse("[00:10.00][00:20.00]副歌");

        Assert.Equal(2, lines.Count);
        Assert.Equal(10, lines[0].TimeSeconds, 3);
        Assert.Equal(20, lines[1].TimeSeconds, 3);
        Assert.All(lines, line => Assert.Equal("副歌", line.Text));
    }

    [Fact]
    public void Parse_PositiveOffset_ShiftsTimestampsForward()
    {
        var lines = LrcParser.Parse("[offset:+500]\n[00:10.00]text");

        Assert.Equal(10.5, Assert.Single(lines).TimeSeconds, 3);
    }

    [Fact]
    public void Parse_NegativeOffset_ShiftsTimestampsBackward()
    {
        var lines = LrcParser.Parse("[offset:-250]\n[00:10.00]text");

        Assert.Equal(9.75, Assert.Single(lines).TimeSeconds, 3);
    }

    [Fact]
    public void Parse_Offset_AppliesToAllLines()
    {
        var lines = LrcParser.Parse("[offset:+1000]\n[00:10.00]a\n[00:20.00]b");

        Assert.Equal(2, lines.Count);
        Assert.Equal(11, lines[0].TimeSeconds, 3);
        Assert.Equal(21, lines[1].TimeSeconds, 3);
    }

    [Fact]
    public void Parse_TranslationText_AlignedWithPrimaryByLineOrder()
    {
        var lines = LrcParser.Parse("[00:10.00]第一句\n[00:20.00]第二句", "[00:10.00]First line\n[00:20.00]Second line");

        Assert.Equal(2, lines.Count);
        Assert.Equal("第一句", lines[0].Text);
        Assert.Equal("First line", lines[0].Translation);
        Assert.Equal("第二句", lines[1].Text);
        Assert.Equal("Second line", lines[1].Translation);
    }

    [Fact]
    public void Parse_TranslationMatchedByTimestamp_WhenPrimaryHasExtraLeadingLines()
    {
        var lines = LrcParser.Parse(
            "[00:00.00]（前奏）\n[00:10.00]第一句\n[00:20.00]第二句",
            "[00:10.00]First line\n[00:20.00]Second line");

        Assert.Equal(3, lines.Count);
        Assert.Equal("（前奏）", lines[0].Text);
        Assert.Null(lines[0].Translation);
        Assert.Equal("First line", lines[1].Translation);
        Assert.Equal("Second line", lines[2].Translation);
    }

    [Fact]
    public void Parse_TranslationTimestampDrift_StillMatchesNearestLine()
    {
        var lines = LrcParser.Parse(
            "[00:10.00]第一句\n[00:20.00]第二句",
            "[00:10.30]First line\n[00:19.80]Second line");

        Assert.Equal("First line", lines[0].Translation);
        Assert.Equal("Second line", lines[1].Translation);
    }

    [Fact]
    public void Parse_TranslationFarOutsideTolerance_IsIgnored()
    {
        var lines = LrcParser.Parse(
            "[00:10.00]第一句\n[00:20.00]第二句",
            "[05:00.00]Way off");

        Assert.Equal(2, lines.Count);
        Assert.All(lines, line => Assert.Null(line.Translation));
    }

    [Fact]
    public void Parse_CreditLines_AreDropped()
    {
        var lines = LrcParser.Parse(
            "[00:00.00]作词：周杰伦\n[00:00.00]作曲 : 周杰伦\n[00:00.00]编曲：某某\n[00:10.00]text");

        var line = Assert.Single(lines);
        Assert.Equal("text", line.Text);
    }

    [Fact]
    public void Parse_TranslationFewerLinesThanPrimary_LeavesRemainingNull()
    {
        var lines = LrcParser.Parse("[00:10.00]a\n[00:20.00]b", "[00:10.00]A");

        Assert.Equal(2, lines.Count);
        Assert.Equal("A", lines[0].Translation);
        Assert.Null(lines[1].Translation);
    }

    [Fact]
    public void Parse_EmptyLrcText_ReturnsNoLines()
    {
        Assert.Empty(LrcParser.Parse(""));
        Assert.Empty(LrcParser.Parse(null));
    }

    [Fact]
    public void Parse_MalformedTimestampLines_AreIgnoredWithoutCrashing()
    {
        var lines = LrcParser.Parse("plain text\n[00:00]\n[]no time\n[abc]bad\n[00:10.00[broken\n[00:10.00");

        Assert.Empty(lines);
    }

    [Fact]
    public void Parse_UnsortedLines_AreSortedByTime()
    {
        var lines = LrcParser.Parse("[00:30.00]c\n[00:10.00]a\n[00:20.00]b");

        Assert.Equal(new[] { 10.0, 20.0, 30.0 }, lines.Select(l => l.TimeSeconds));
        Assert.Equal(new[] { "a", "b", "c" }, lines.Select(l => l.Text));
    }

    [Fact]
    public void Parse_MetadataTagsWithoutTimestamp_AreIgnored()
    {
        var lines = LrcParser.Parse("[ti:标题]\n[ar:歌手]\n[al:专辑]\n[00:10.00]text");

        var line = Assert.Single(lines);
        Assert.Equal("text", line.Text);
    }

    [Fact]
    public void Parse_BlankLines_AreSkipped()
    {
        var lines = LrcParser.Parse("[00:10.00]\n[00:20.00]a\n   \n[00:30.00]b");

        Assert.Equal(2, lines.Count);
        Assert.Equal(new[] { "a", "b" }, lines.Select(l => l.Text));
    }
}
