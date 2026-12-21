namespace Husbandry.Tests;

/// <summary>
/// Another mod taking the Beastmaster away from the bar (<see cref="Beastmaster.AwayTag"/>, docs/husbandry.md "Taking him for a walk").
/// </summary>
public sealed class BeastmasterAwayTests
{
    [Fact]
    public void He_is_away_while_a_mod_tags_him_and_back_once_the_tag_is_gone()
    {
        var tags = new Dictionary<string, string> { ["other.mod"] = Beastmaster.AwayTag };
        double? since = null;

        Assert.True(Beastmaster.Away(tags, 10, ref since));
        Assert.True(Beastmaster.Away(tags, 11, ref since));
        tags.Clear();
        Assert.False(Beastmaster.Away(tags, 11.5, ref since));
        Assert.Null(since);
    }

    [Fact]
    public void After_the_longest_walk_the_tags_come_off_and_he_goes_back()
    {
        var tags = new Dictionary<string, string> { ["other.mod"] = Beastmaster.AwayTag, ["third.mod"] = "something else" };
        double? since = null;

        Assert.True(Beastmaster.Away(tags, 10, ref since));
        Assert.False(Beastmaster.Away(tags, 10 + Beastmaster.AwayHours, ref since));
        Assert.Equal(["third.mod"], tags.Keys);
    }

    [Fact]
    public void Another_tag_does_not_take_him_away()
    {
        double? since = null;

        Assert.False(Beastmaster.Away(new Dictionary<string, string> { ["other.mod"] = "husbandry" }, 0, ref since));
    }
}
