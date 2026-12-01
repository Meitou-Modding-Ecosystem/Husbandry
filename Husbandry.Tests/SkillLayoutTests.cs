using Husbandry.Training;
using Meitou.Simulation.Bodies;

namespace Husbandry.Tests;

/// <summary>
/// Where Husbandry's skills sit on the stats window (docs/husbandry.md "Training"): together in one column, under a "-Beasts-" heading where Meitou
/// has skill groups.
/// </summary>
public sealed class SkillLayoutTests
{
    /// <summary>
    /// The lines the Thievery column has past the game's rows (18 minus its 8, MeitouClient docs/modding.md "Skills").
    /// </summary>
    const int ThieveryRoom = 10;

    /// <summary>
    /// Every Husbandry skill.
    /// </summary>
    static ModSkill[] Skills => [.. AnimalSkills.All, Trainers.Handling];

    /// <summary>
    /// All seven skills share one column, with room for the group heading and one more line for another mod. Catches a skill left behind in
    /// another column, scattered from the rest, or a column so full that a second mod's skill is refused.
    /// </summary>
    [Fact]
    public void Every_skill_is_in_one_column_with_room_to_spare()
    {
        Assert.All(Skills, skill => Assert.Equal(SkillColumn.Thievery, skill.Column));
        Assert.True(Skills.Length + 1 < ThieveryRoom);
    }

    /// <summary>
    /// Where the engine has <c>ModSkill.Group</c>, every skill names the Beasts group; where it has none, the mod still builds its skills. Catches
    /// a skill without the heading, or the reflection throwing on an older Meitou.
    /// </summary>
    [Fact]
    public void Skills_name_the_beasts_group_where_the_engine_has_groups()
    {
        var group = typeof(ModSkill).GetProperty("Group", typeof(string));

        var fresh = AnimalSkills.Grouped(new ModSkill("test.skill", "Test", AnimalSkills.Column));

        Assert.Equal("test.skill", fresh.Id);
        if (group is null) return;

        Assert.All([.. Skills, fresh], skill => Assert.Equal(AnimalSkills.Group, group.GetValue(skill)));
    }
}
