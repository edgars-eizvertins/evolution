using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Evolution.Core;

// Usage: dotnet run -c Release --project src/Evolution.Lab -- [first seed] [planets] [output.json] [--no-climate] [--founders=N] [--ticks=N]
var plain = args.Where(a => !a.StartsWith("--")).ToArray();
ulong first = plain.Length > 0 ? ulong.Parse(plain[0]) : 1;
int planets = plain.Length > 1 ? int.Parse(plain[1]) : 24;
string? output = plain.Length > 2 ? plain[2] : null;
var rules = new Rules { ClimateMatters = !args.Contains("--no-climate") };
if (args.FirstOrDefault(a => a.StartsWith("--founders=")) is { } some) rules = rules with { Founders = int.Parse(some[11..]) };

int maxTicks = args.FirstOrDefault(a => a.StartsWith("--ticks=")) is { } limit ? int.Parse(limit[8..]) : 150_000;
var clock = Stopwatch.StartNew();
var runs = new Run[planets];
int done = 0;
Console.WriteLine($"Simulating {planets} planets. This can take a few minutes; Ctrl+C stops it without saving.");
Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, planets), EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) },
    i =>
    {
        var r = runs[i] = Play(PlanetConfig.Random(first + (ulong)i), rules, maxTicks);
        var end = r.Samples[^1];
        Console.WriteLine($"  [{Interlocked.Increment(ref done)}/{planets}] planet {r.Config.Seed}: generation {end.Generation:F0}, "
            + $"{end.Species} species, {clock.Elapsed.TotalSeconds:F0}s");
    });
Console.WriteLine();

Console.WriteLine("seed   gens  creat  spec(min) niches  >=3spec  climate neutral foodweb  maxdiet mass range  born/late  sec  result");
foreach (var r in runs)
{
    var last = r.Samples[^1];
    var window = r.Samples.Where(s => s.Generation >= Gate.FromGeneration).ToList();
    Console.WriteLine($"{r.Config.Seed,4} {last.Generation,6:F0} {last.Creatures,6} {last.Species,5} ({(window.Count > 0 ? window.Min(s => s.Species) : 0),2}) {last.Niches,6} "
        + $"{r.Gate.DiverseShare,8:P0} {r.Gate.ClimateMatch,8:F2} {r.Gate.NeutralMatch,7:F2} {r.Gate.FoodWebShare,7:P0} {last.Top.Select(t => t.Average[(int)Gene.Diet]).DefaultIfEmpty().Max(),8:F2} "
        + $"{last.Top.Select(t => Genes.AdultMass(t.Average[0])).DefaultIfEmpty().Min(),5:F1}-{last.Top.Select(t => Genes.AdultMass(t.Average[0])).DefaultIfEmpty().Max(),-5:F1} {r.BornTotal,6}/{r.BornLate,-4} {r.Seconds,4:F0}  "
        + (r.Passes ? "PASS" : r.HitCap ? "unreliable: too many creatures" : r.Gate.Pass ? "original rule only" : r.Extinct ? "extinct" : !r.Gate.Finished ? "unfinished" : !r.Gate.Diverse ? "too few species" : "not adapted"));
}
int passed = runs.Count(r => r.Gate.Pass);
Console.WriteLine($"\nStrict (with food web): {runs.Count(r => r.Passes)} of {planets}.");
Console.WriteLine($"Original rule: {passed} of {planets} planets pass ({(double)passed / planets:P0}); needed 50%. "
    + $"Diverse {runs.Count(r => r.Gate.Diverse)}, adapted {runs.Count(r => r.Gate.Adapted)}. {clock.Elapsed.TotalSeconds:F0}s.");
foreach (var g in runs.SelectMany(r => r.Samples[^1].Top).GroupBy(s => s.Niche).OrderByDescending(g => g.Count()))
    Console.WriteLine($"  {g.Key,-20} {g.Count(),4} species  mass {g.Average(s => Genes.AdultMass(s.Average[0])):F1}");

if (output is not null)
{
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
    File.WriteAllText(output, JsonSerializer.Serialize(runs, new JsonSerializerOptions
        { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    string page = Path.ChangeExtension(output, ".html");
    Report.Save(page, runs);
    Console.WriteLine($"Saved {output} and {page}");
}

static Run Play(PlanetConfig config, Rules rules, int maxTicks)
{
    var clock = Stopwatch.StartNew();
    var w = new World(config, rules);
    var samples = new List<Sample> { Observer.Look(w) };
    double next = 10;
    while (w.Count > 0 && w.Tick < maxTicks && samples[^1].Generation < Gate.ToGeneration)
    {
        w.Step();
        if (w.Tick % 20 != 0 || (w.Count > 0 && w.MeanGeneration() < next)) continue;
        samples.Add(Observer.Look(w));
        next = samples[^1].Generation + 10;
    }
    int half = samples.FirstOrDefault(s => s.Generation >= 700)?.Tick ?? int.MaxValue;
    var lasting = w.Species.All.Where(s => s.Peak >= Gate.MinPopulation && s.MergedInto is null).ToList();
    return new Run(config, samples, Gate.Judge(samples), w.Count == 0, w.HitCap,
        lasting.Count, lasting.Count(s => s.BornTick >= half), clock.Elapsed.TotalSeconds,
        w.Births, w.Starved, w.Eaten, w.DiedOfAge, w.Species.All,
        w.Planet.Water, w.Planet.BaseTemperature,
        w.Creatures.Take(w.Count).Select(c => new[] { c.Tile, c.Species }).ToArray());
}

sealed record Run(PlanetConfig Config, List<Sample> Samples, Gate.Result Gate, bool Extinct, bool HitCap,
    int BornTotal, int BornLate, double Seconds, long Births, long Starved, long Eaten, long DiedOfAge,
    List<SpeciesRecord> Species, bool[] Water, float[] Temperature, int[][] Creatures)
{
    /// <summary>A planet that hit the safety cap was not free to evolve, so it never counts as a pass.</summary>
    public bool Passes => Gate.StrictPass && !HitCap;
}
