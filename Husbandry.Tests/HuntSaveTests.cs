using System.Numerics;
using AnimalBehaviors;
using Husbandry.Training;
using Meitou.Simulation;
using static Husbandry.Tests.HungryAnimalTests;

namespace Husbandry.Tests;

/// <summary>
/// docs/husbandry.md "Save data": the Bone Pile hunters' legs are saved, and the table keeps only animals that hold the job. Catches every hunter
/// dropping its run and starting its whole rest again at each load (a hunt lost, up to 8 game hours of rest repeated), and a table that grows
/// with every hunter that ever died or left the job.
/// </summary>
public sealed class HuntSaveTests
{
    /// <summary>
    /// The pens as the tests keep them: no grazing.
    /// </summary>
    static readonly AnimalSettings Pens = new() { Grazing = false };

    /// <summary>
    /// A hunter out on a run is saved and loaded: it hashes the same and, standing free, turns for home at the next check as it would have
    /// without the load, rather than resting at the pile again.
    /// </summary>
    [Fact]
    public void A_hunter_out_on_a_run_is_still_out_after_a_load()
    {
        using var world = Empty();
        var pile = Pile(world);
        Hunter(world, pile, pile.Position + new Vector3(30, 0, 0));
        var saved = Hunting();
        saved.Run(world, Pens, Sexes.Purpose, false);
        world.GameHours += Training.Hunting.CycleHours;
        saved.Run(world, Pens, Sexes.Purpose, false);
        Assert.Equal("Out hunting", Assert.Single(saved.Views).Doing);

        var loaded = Hunting();
        using (var stream = new MemoryStream())
        {
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) saved.Write(w);
            stream.Position = 0;
            using var r = new BinaryReader(stream);
            loaded.Read(r);
        }

        Assert.Equal(Hash(saved), Hash(loaded));
        loaded.Run(world, Pens, Sexes.Purpose, false);
        Assert.Equal("Coming back", Assert.Single(loaded.Views).Doing);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hunter_that_leaves_the_job_or_dies_leaves_the_table(bool dies)
    {
        using var world = Empty();
        var pile = Pile(world);
        int slot = Hunter(world, pile, pile.Position + new Vector3(30, 0, 0));
        var hunting = Hunting();
        hunting.Run(world, Pens, Sexes.Purpose, false);
        Assert.NotEqual(Hash(Hunting()), Hash(hunting));

        var cold = world.Characters.Cold(slot)!;
        if (dies) cold.DiedTick = world.Tick;
        else cold.Jobs.Clear();
        hunting.Run(world, Pens, Sexes.Purpose, false);

        Assert.Equal(Hash(Hunting()), Hash(hunting));
    }

    /// <summary>
    /// The hunts' state hash.
    /// </summary>
    static ulong Hash(Hunting hunting)
    {
        var hasher = new StateHasher();
        hunting.Hash(ref hasher);
        return hasher.Value;
    }
}
