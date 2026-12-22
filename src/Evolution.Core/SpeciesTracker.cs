namespace Evolution.Core;

public sealed class SpeciesRecord
{
    public required int Id { get; init; }
    public required int Parent { get; init; }
    public required int BornTick { get; init; }
    public int? DiedTick { get; set; }
    /// <summary>If this species blended back into another one, that one's id.</summary>
    public int? MergedInto { get; set; }
    public int Population { get; set; }
    public int Peak { get; set; }
    public required float[] Average { get; set; }
}

/// <summary>
/// Names what evolution did; it never influences it. A species is a cluster of genomes.
/// A split needs a real gap between two groups, not just a wide spread within one.
/// </summary>
public sealed class SpeciesTracker(Rules rules)
{
    private const int F = Genes.Functional, G = Genes.Count;
    private const int MinGroup = 25;
    /// <summary>Ashman's D. Cutting one ordinary bell curve in half gives about 2.7, so 4 means a real gap.</summary>
    private const float MinSeparation = 4f;

    public List<SpeciesRecord> All { get; } = [];
    public IEnumerable<SpeciesRecord> Living => All.Where(s => s.DiedTick is null);

    public int Found(float[] average, int tick, int parent)
    {
        All.Add(new SpeciesRecord { Id = All.Count, Parent = parent, BornTick = tick, Average = (float[])average.Clone() });
        return All.Count - 1;
    }

    public void Update(World w)
    {
        var groups = Group(w);
        foreach (var (id, members) in groups) TrySplit(w, id, members);
        Refresh(w, Group(w));
        MergeBlended(w);
    }

    private static SortedDictionary<int, List<int>> Group(World w)
    {
        var groups = new SortedDictionary<int, List<int>>();
        for (int i = 0; i < w.Count; i++)
        {
            int s = w.Creatures[i].Species;
            if (!groups.TryGetValue(s, out var list)) groups[s] = list = [];
            list.Add(i);
        }
        return groups;
    }

    private void Refresh(World w, SortedDictionary<int, List<int>> groups)
    {
        foreach (var s in All)
        {
            if (s.DiedTick is not null) continue;
            if (!groups.TryGetValue(s.Id, out var m)) { s.DiedTick = w.Tick; s.Population = 0; continue; }
            s.Population = m.Count; s.Peak = Math.Max(s.Peak, m.Count);
            s.Average = Mean(w, m);
        }
    }

    private static float[] Mean(World w, List<int> members)
    {
        var sum = new double[G];
        foreach (int i in members) { var g = w.GenesOf(i); for (int k = 0; k < G; k++) sum[k] += g[k]; }
        return Array.ConvertAll(sum, v => (float)(v / members.Count));
    }

    private void TrySplit(World w, int id, List<int> members)
    {
        if (members.Count < 2 * MinGroup) return;
        // Two-means clustering, started from two creatures that are far apart.
        var centre = Mean(w, members);
        int a = Farthest(w, members, centre), b = Farthest(w, members, w.GenesOf(a).ToArray());
        float[] ca = w.GenesOf(a).ToArray(), cb = w.GenesOf(b).ToArray();
        List<int> ga = [], gb = [];
        for (int round = 0; round < 8; round++)
        {
            ga.Clear(); gb.Clear();
            foreach (int i in members)
                (Genes.Distance(w.GenesOf(i), ca) <= Genes.Distance(w.GenesOf(i), cb) ? ga : gb).Add(i);
            if (ga.Count < MinGroup || gb.Count < MinGroup) return;
            ca = Mean(w, ga); cb = Mean(w, gb);
        }
        float gap = Genes.Distance(ca, cb);
        if (gap < rules.SplitDistance) return;
        var axis = new float[F];
        for (int k = 0; k < F; k++) axis[k] = (cb[k] - ca[k]) / gap;
        double spread = Math.Sqrt((Variance(w, ga, axis) + Variance(w, gb, axis)) / 2);
        if (gap / Math.Max(spread, 1e-6) < MinSeparation) return;

        var (small, avg) = ga.Count < gb.Count ? (ga, ca) : (gb, cb);
        int child = Found(avg, w.Tick, id);
        foreach (int i in small) w.Creatures[i].Species = child;
    }

    private static int Farthest(World w, List<int> members, float[] from)
    {
        int best = members[0]; float far = -1;
        foreach (int i in members)
        {
            float d = Genes.Distance(w.GenesOf(i), from);
            if (d > far) { far = d; best = i; }
        }
        return best;
    }

    private static double Variance(World w, List<int> members, float[] axis)
    {
        double s = 0, q = 0;
        foreach (int i in members)
        {
            var g = w.GenesOf(i); double p = 0;
            for (int k = 0; k < F; k++) p += g[k] * axis[k];
            s += p; q += p * p;
        }
        s /= members.Count;
        return Math.Max(0, q / members.Count - s * s);
    }

    /// <summary>Two species that became near-identical are counted as one, so the count isn't inflated.</summary>
    private void MergeBlended(World w)
    {
        var living = Living.ToList();
        for (int i = 0; i < living.Count; i++)
        for (int j = i + 1; j < living.Count; j++)
        {
            var (a, b) = (living[i], living[j]);
            if (a.DiedTick is not null || b.DiedTick is not null) continue;
            if (Genes.Distance(a.Average, b.Average) >= rules.MergeDistance) continue;
            for (int k = 0; k < w.Count; k++) if (w.Creatures[k].Species == b.Id) w.Creatures[k].Species = a.Id;
            float t = (float)b.Population / Math.Max(1, a.Population + b.Population);
            for (int k = 0; k < G; k++) a.Average[k] += (b.Average[k] - a.Average[k]) * t;
            a.Population += b.Population; a.Peak = Math.Max(a.Peak, a.Population);
            b.DiedTick = w.Tick; b.MergedInto = a.Id; b.Population = 0;
        }
    }
}
