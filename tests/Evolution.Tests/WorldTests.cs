using Evolution.Core;

namespace Evolution.Tests;

// xUnit runs classes at the same time but tests within a class one by one, so the slow ones are split up.
static class Sim
{
    public static World Run(ulong seed, int ticks, Rules? rules = null)
    {
        var w = new World(PlanetConfig.Random(seed), rules);
        for (int i = 0; i < ticks; i++) w.Step();
        return w;
    }
}

public class StartOfLifeTests
{
    [Fact]
    public void Life_starts_with_a_few_creatures_in_one_place_and_spreads()
    {
        var w = new World(PlanetConfig.Random(7));
        Assert.Equal(10, w.Count);
        Assert.True(w.Creatures.Take(w.Count).Select(c => c.Tile).Distinct().Count() <= 3);
        for (int i = 0; i < 15 * Planet.YearLength; i++) w.Step();
        Assert.True(w.Count > 500, $"only {w.Count} creatures after 15 years");
    }
}

public class RepeatabilityTests
{
    [Fact]
    public void Same_seed_gives_the_same_history()
    {
        World a = Sim.Run(7, 1500), b = Sim.Run(7, 1500);
        Assert.Equal(a.Count, b.Count);
        Assert.Equal(a.Births, b.Births);
        Assert.Equal(a.Genome.Take(a.Count * Genes.Count), b.Genome.Take(b.Count * Genes.Count));
    }

    [Fact]
    public void Different_seeds_give_different_histories() => Assert.NotEqual(Sim.Run(7, 500).Births, Sim.Run(8, 500).Births);
}

public class EnergyTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Life_never_holds_more_energy_than_it_took_in(ulong seed)
    {
        var w = new World(PlanetConfig.Random(seed));
        for (int i = 0; i < 1500; i++)
        {
            w.Step();
            Assert.True(w.EnergyHeld() <= w.EnergyIn * 1.001, $"tick {i}: holds {w.EnergyHeld()}, took in {w.EnergyIn}");
        }
    }
}

public class RangeTests
{
    [Fact]
    public void Genes_and_positions_stay_in_range()
    {
        var w = Sim.Run(5, 2000);
        Assert.True(w.Count > 0);
        for (int i = 0; i < w.Count; i++)
        {
            Assert.InRange(w.Creatures[i].Tile, 0, w.Planet.Tiles - 1);
            Assert.True(w.Creatures[i].Energy > 0 && w.Creatures[i].Mass > 0);
            foreach (float g in w.GenesOf(i)) Assert.InRange(g, 0f, 1f);
        }
    }

    [Fact]
    public void Food_never_goes_negative()
    {
        var w = Sim.Run(4, 1000);
        Assert.All(w.Planet.Food, f => Assert.True(f >= 0));
        Assert.All(w.Planet.Carrion, f => Assert.True(f >= 0));
    }
}

public class PlanetTests
{
    [Fact]
    public void Poles_are_colder_than_the_equator()
    {
        var p = new Planet(PlanetConfig.Random(3) with { PolarDrop = 40 });
        double Row(int y) => Enumerable.Range(0, p.Width).Average(x => p.BaseTemperature[y * p.Width + x]);
        Assert.True(Row(p.Height / 2) > Row(0) + 15);
        Assert.True(Row(p.Height / 2) > Row(p.Height - 1) + 15);
    }

    [Theory]
    [InlineData(0.2f)]
    [InlineData(0.7f)]
    public void Water_fraction_is_respected(float water)
    {
        var p = new Planet(PlanetConfig.Random(3) with { WaterFraction = water });
        Assert.Equal(water, p.Water.Count(v => v) / (double)p.Tiles, 0.02);
    }

    [Fact]
    public void Hemispheres_have_opposite_seasons()
    {
        var p = new Planet(PlanetConfig.Random(3) with { AxialTilt = 40, ClimateSwing = 0 });
        p.UpdateClimate(Planet.YearLength / 4);
        Assert.True(p.Temperature[0] < p.BaseTemperature[0]);
        Assert.True(p.Temperature[p.Tiles - 1] > p.BaseTemperature[p.Tiles - 1]);
    }
}

public class SpeciesTests
{
    private static readonly PlanetConfig Config = PlanetConfig.Random(1);

    /// <summary>Overwrites the founders' genes with exactly the groups a test needs.</summary>
    private static World WithGenes(Func<int, Rng, float> gene)
    {
        var w = new World(Config, new Rules { Founders = 300 });
        var rng = new Rng(1);
        for (int i = 0; i < w.Count; i++)
        for (int k = 0; k < Genes.Functional; k++)
            w.Genome[i * Genes.Count + k] = Math.Clamp(gene(i, rng), 0, 1);
        return w;
    }

    [Fact]
    public void One_wide_group_is_not_split()
    {
        var w = WithGenes((_, r) => 0.5f + 0.08f * r.Gaussian());
        w.Species.Update(w);
        Assert.Single(w.Species.Living);
    }

    [Fact]
    public void Two_separate_groups_are_split_and_remember_their_parent()
    {
        var w = WithGenes((i, r) => (i % 3 == 0 ? 0.35f : 0.6f) + 0.03f * r.Gaussian());
        w.Species.Update(w);
        var living = w.Species.Living.ToList();
        Assert.Equal(2, living.Count);
        Assert.Equal(0, living[1].Parent);
        Assert.Equal(300, living.Sum(s => s.Population));
    }

    [Fact]
    public void Species_that_become_the_same_are_merged()
    {
        var w = WithGenes((i, r) => (i % 3 == 0 ? 0.35f : 0.6f) + 0.03f * r.Gaussian());
        w.Species.Update(w);
        var rng = new Rng(2);
        for (int i = 0; i < w.Genome.Length; i++) w.Genome[i] = 0.5f + 0.01f * rng.Gaussian();
        w.Species.Update(w);
        Assert.Single(w.Species.Living);
    }
}

public class GateTests
{
    private static List<Sample> History(int species, double match, double neutral, int last = 1200) =>
        Enumerable.Range(0, last / 10 + 1).Select(i => new Sample(i, i * 10, 1000, species, 1, match, neutral, [])).ToList();

    [Fact] public void Diverse_and_adapted_passes() => Assert.True(Gate.Judge(History(3, 0.7, 0.2)).Pass);
    [Fact] public void Two_species_fail() => Assert.False(Gate.Judge(History(2, 0.7, 0.2)).Pass);
    [Fact] public void Traits_no_better_than_chance_fail() => Assert.False(Gate.Judge(History(5, 0.5, 0.45)).Pass);
    [Fact] public void Stopping_early_fails() => Assert.False(Gate.Judge(History(5, 0.7, 0.2, last: 900)).Pass);
    [Fact] public void Only_tiny_plant_eaters_fail_the_strict_rule() => Assert.False(Gate.Judge(History(5, 0.7, 0.2)).StrictPass);
    [Fact] public void Extinction_fails() =>
        Assert.False(Gate.Judge([.. History(5, 0.7, 0.2), new Sample(9999, 0, 0, 0, 0, 0, 0, [])]).Pass);
}
