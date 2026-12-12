using System.Numerics;

namespace Husbandry.Tests;

/// <summary>
/// The pairing at a post (docs/husbandry.md "Breeding"): a female and a male try only when both are off their own cooldowns, each male tries once
/// per pass, and the best-fed free male goes first (Matthew 2026-12-06, Husbandry #169: the cooldown is per animal and keeps running).
/// </summary>
public sealed class BreedingTests
{
    /// <summary>
    /// An animal of a group with its serial and hunger.
    /// </summary>
    static Breeder B(int index, uint serial, float hunger = 3) => new(index, serial, hunger);

    /// <summary>
    /// A female and a male both off cooldown pair at once: there is no wait after hitching. Catches the old "first try a period after pairing".
    /// </summary>
    [Fact]
    public void A_fresh_pair_tries_at_once()
    {
        var pairs = Breeding.Match([B(0, 1)], [B(1, 2)], new Dictionary<uint, double>());

        Assert.Equal(new List<(int, int)> { (0, 0) }, pairs);
    }

    /// <summary>
    /// Either one on cooldown stops the try. Catches a cooldown read for the female only.
    /// </summary>
    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    public void One_on_cooldown_stops_the_try(uint cooling)
    {
        var pairs = Breeding.Match([B(0, 1)], [B(1, 2)], new Dictionary<uint, double> { [cooling] = 100 });

        Assert.Empty(pairs);
    }

    /// <summary>
    /// A female on cooldown is skipped and the next one takes the male; a male tries with one female only. Catches a cooling female holding the
    /// male, or one male fathering every female in a pass.
    /// </summary>
    [Fact]
    public void A_free_female_takes_the_male_a_cooling_one_cannot()
    {
        var females = new List<Breeder> { B(0, 1), B(1, 2), B(2, 3) };
        var pairs = Breeding.Match(females, [B(3, 9)], new Dictionary<uint, double> { [1] = 100 });

        Assert.Equal(new List<(int, int)> { (1, 0) }, pairs);
    }

    /// <summary>
    /// The best-fed free male goes to the first female, the next to the second, and a cooling male is passed over even when he is the best fed.
    /// </summary>
    [Fact]
    public void Females_take_the_best_fed_free_males_in_turn()
    {
        var males = new List<Breeder> { B(2, 10, 1.5f), B(3, 11, 3f), B(4, 12, 2.5f) };
        var pairs = Breeding.Match([B(0, 1), B(1, 2)], males, new Dictionary<uint, double> { [11] = 100 });

        Assert.Equal(new List<(int, int)> { (0, 2), (1, 0) }, pairs);
    }

    /// <summary>
    /// Try breeding now (no cooldowns given) pairs everyone that can pair.
    /// </summary>
    [Fact]
    public void Try_now_ignores_cooldowns()
    {
        var pairs = Breeding.Match([B(0, 1)], [B(1, 2)], null);

        Assert.Equal(new List<(int, int)> { (0, 0) }, pairs);
    }

    /// <summary>
    /// An animal inside the pen counts, one on the road beyond it does not, and height is ignored as the pen ignores it. Catches hitched parents
    /// breeding while they follow the squad, whose pup is then born far from the post and walks there alone (Husbandry #175).
    /// </summary>
    [Theory]
    [InlineData(0f, 0f, 0f, true)]
    [InlineData(60f, 300f, 80f, true)]
    [InlineData(100f, 0f, 0f, true)]
    [InlineData(100.5f, 0f, 0f, false)]
    [InlineData(4000f, 0f, -2500f, false)]
    public void Only_animals_in_the_pen_try(float dx, float dy, float dz, bool inPen)
    {
        var post = new Vector3(13325, 1033, 64575);

        Assert.Equal(inPen, Breeding.InPen(post + new Vector3(dx, dy, dz), post, 100));
    }
}
