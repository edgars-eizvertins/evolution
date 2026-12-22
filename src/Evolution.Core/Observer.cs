namespace Evolution.Core;

public sealed record SpeciesSnapshot(int Id, int Population, float[] Average, double Temperature, double WaterShare, string Niche);

public sealed record Sample(
    int Tick, double Generation, int Creatures, int Species, int Niches,
    double ClimateMatch, double NeutralMatch, List<SpeciesSnapshot> Top);

/// <summary>
/// The pass rule, written before the first run:
/// from generation 200 to 1200, at least three species (25+ creatures each) in 95% of samples,
/// and body warmth that follows local climate clearly better than genes that do nothing.
/// </summary>
public static class Gate
{
    /// <summary>
    /// Added after the first run, which passed with nothing but tiny plant eaters. In the second half of the window
    /// a planet also needs a living meat-eating or omnivorous species and a threefold range of body mass in 90% of samples.
    /// </summary>
    public const int FoodWebFrom = 700;
    public const double FoodWebShare = 0.9, MassRange = 3;

    public static double FoodWeb(IReadOnlyList<Sample> samples)
    {
        var late = samples.Where(s => s.Generation is >= FoodWebFrom and <= ToGeneration).ToList();
        return late.Count == 0 ? 0 : (double)late.Count(HasFoodWeb) / late.Count;
    }

    private static bool HasFoodWeb(Sample s)
    {
        if (!s.Top.Any(t => t.Average[(int)Gene.Diet] > 0.35f)) return false;
        var mass = s.Top.Select(t => Genes.AdultMass(t.Average[(int)Gene.Size])).ToList();
        return mass.Max() >= MassRange * mass.Min();
    }

    public const int FromGeneration = 200, ToGeneration = 1200;
    public const int MinPopulation = 25, MinSpecies = 3;
    public const double MinShare = 0.95, MinMatch = 0.4, MinLead = 0.2;

    public sealed record Result(bool Finished, double DiverseShare, double ClimateMatch, double NeutralMatch, double FoodWebShare)
    {
        public bool Diverse => Finished && DiverseShare >= MinShare;
        public bool Adapted => Finished && ClimateMatch >= MinMatch && ClimateMatch - NeutralMatch >= MinLead;
        public bool Pass => Diverse && Adapted;
        public bool HasFoodWeb => Finished && FoodWebShare >= Gate.FoodWebShare;
        /// <summary>The original rule plus the food web check.</summary>
        public bool StrictPass => Pass && HasFoodWeb;
    }

    public static Result Judge(IReadOnlyList<Sample> samples)
    {
        var window = samples.Where(s => s.Generation is >= FromGeneration and <= ToGeneration && s.Creatures > 0).ToList();
        bool finished = samples.Count > 0 && samples[^1].Generation >= ToGeneration && samples[^1].Creatures > 0;
        if (window.Count == 0) return new(false, 0, 0, 0, 0);
        return new(finished,
            (double)window.Count(s => s.Species >= MinSpecies) / window.Count,
            window.Average(s => s.ClimateMatch), window.Average(s => s.NeutralMatch), FoodWeb(samples));
    }
}

public static class Observer
{
    public static Sample Look(World w, int minPopulation = Gate.MinPopulation)
    {
        var p = w.Planet;
        var top = new List<SpeciesSnapshot>();
        foreach (var group in Enumerable.Range(0, w.Count).GroupBy(i => w.Creatures[i].Species))
        {
            int n = group.Count();
            if (n < minPopulation) continue;
            var avg = new float[Genes.Count];
            double temp = 0, water = 0;
            foreach (int i in group)
            {
                var g = w.GenesOf(i);
                for (int k = 0; k < avg.Length; k++) avg[k] += g[k] / n;
                int t = w.Creatures[i].Tile;
                temp += p.BaseTemperature[t] / n;
                if (p.Water[t]) water += 1.0 / n;
            }
            top.Add(new(group.Key, n, avg, temp, water, Niche(avg, water)));
        }
        top.Sort((a, b) => b.Population != a.Population ? b.Population - a.Population : a.Id - b.Id);

        double match = Correlation(w, i => Genes.ComfortTemperature(w.GeneOf(i, Gene.Insulation), w.GeneOf(i, Gene.Size)));
        double neutral = (Math.Abs(Correlation(w, i => w.GeneOf(i, Gene.NeutralA)))
                        + Math.Abs(Correlation(w, i => w.GeneOf(i, Gene.NeutralB)))) / 2;
        return new(w.Tick, w.MeanGeneration(), w.Count, top.Count, top.Select(s => s.Niche).Distinct().Count(), match, neutral, top);
    }

    /// <summary>A plain-words job description, such as "land grazer" or "water hunter".</summary>
    public static string Niche(float[] g, double water)
    {
        string where = water > 0.8 ? "water" : water < 0.2 ? "land" : "shore";
        float diet = g[(int)Gene.Diet], browse = g[(int)Gene.Browse];
        string what = diet > 0.65f ? "meat eater" : diet > 0.35f ? "omnivore"
            : where == "water" ? "algae eater" : browse > 0.6f ? "leaf eater" : browse < 0.4f ? "grazer" : "plant eater";
        return $"{where} {what}";
    }

    /// <summary>Correlation, across all creatures, between a trait and the yearly temperature where they live.</summary>
    private static double Correlation(World w, Func<int, double> trait)
    {
        int n = w.Count;
        if (n < 10) return 0;
        double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
        for (int i = 0; i < n; i++)
        {
            double x = trait(i), y = w.Planet.BaseTemperature[w.Creatures[i].Tile];
            sx += x; sy += y; sxx += x * x; syy += y * y; sxy += x * y;
        }
        double vx = sxx - sx * sx / n, vy = syy - sy * sy / n;
        return vx < 1e-9 || vy < 1e-9 ? 0 : (sxy - sx * sy / n) / Math.Sqrt(vx * vy);
    }
}
