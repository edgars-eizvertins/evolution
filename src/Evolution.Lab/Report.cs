using System.Text.Json;
using Evolution.Core;

/// <summary>Turns a batch into one self-contained HTML page.</summary>
static class Report
{
    public static void Save(string path, IEnumerable<Run> runs)
    {
        using var stream = typeof(Report).Assembly.GetManifestResourceStream("report.html")!;
        string page = new StreamReader(stream).ReadToEnd();
        File.WriteAllText(path, page.Replace("/*DATA*/", JsonSerializer.Serialize(runs.Select(Slim))));
    }

    private static int DietGroup(float[] g) => g[(int)Gene.Diet] > 0.65f ? 2 : g[(int)Gene.Diet] > 0.35f ? 1 : 0;

    private static object Slim(Run r)
    {
        var last = r.Samples[^1];
        // Per tile, one bit per diet group present.
        var diet = r.Species.ToDictionary(s => s.Id, s => DietGroup(s.Average));
        var life = new int[r.Water.Length];
        foreach (var c in r.Creatures) life[c[0]] |= 1 << diet[c[1]];
        int step = Math.Max(1, r.Samples.Count / 80);
        return new
        {
            seed = r.Config.Seed, w = r.Config.Width, h = r.Config.Height, temp = r.Config.MeanTemperature,
            waterShare = r.Config.WaterFraction, gravity = r.Config.Gravity, tilt = r.Config.AxialTilt,
            strict = r.Passes, cap = r.HitCap, pass = r.Gate.Pass, finished = r.Gate.Finished, diverse = r.Gate.Diverse,
            adapted = r.Gate.Adapted, extinct = r.Extinct, match = r.Gate.ClimateMatch, neutral = r.Gate.NeutralMatch,
            foodWeb = r.Gate.FoodWebShare, births = r.Births, eaten = r.Eaten, starved = r.Starved,
            born = r.BornTotal, bornLate = r.BornLate,
            water = string.Concat(r.Water.Select(v => v ? '1' : '0')), life = string.Concat(life),
            samples = r.Samples.Where((_, i) => i % step == 0 || i == r.Samples.Count - 1).Select(s => new
            {
                g = Math.Round(s.Generation), n = s.Creatures, s = s.Species,
                d = Enumerable.Range(0, 3).Select(k => s.Top.Where(t => DietGroup(t.Average) == k).Sum(t => t.Population)),
            }),
            species = last.Top.Select(s => new
            {
                id = s.Id, niche = s.Niche, n = s.Population, home = Math.Round(s.Temperature, 1),
                comfort = Genes.ComfortTemperature(s.Average[(int)Gene.Insulation], s.Average[(int)Gene.Size]),
                mass = Genes.AdultMass(s.Average[(int)Gene.Size]), speed = s.Average[(int)Gene.Speed],
                armour = s.Average[(int)Gene.Armour], attack = s.Average[(int)Gene.Attack],
                sense = s.Average[(int)Gene.Sense], diet = s.Average[(int)Gene.Diet],
            }),
        };
    }
}
