namespace Evolution.Core;

public struct Creature
{
    public int Tile, Species, Age, Generation, Id;
    /// <summary>Body built so far. Grows towards the adult mass set by the Size gene.</summary>
    public float Mass;
    /// <summary>Stored energy. Zero means starvation.</summary>
    public float Energy;
    public bool Dead;
    public Body Body;
}

/// <summary>What the genes add up to. Worked out once at birth, because it is needed many times a tick.</summary>
public struct Body
{
    public float AdultMass, PlantEfficiency, MeatEfficiency, GrassReach, LeafReach;
    public float WaterFitness, LandFitness, Comfort, ComfortWidth, Upkeep, Span, BaseRisk;

    public Body(ReadOnlySpan<float> g, float gravity)
    {
        float size = g[(int)Gene.Size], diet = g[(int)Gene.Diet], browse = g[(int)Gene.Browse], speed = g[(int)Gene.Speed];
        AdultMass = Genes.AdultMass(size);
        PlantEfficiency = Genes.PlantEfficiency(diet, size);
        MeatEfficiency = Genes.MeatEfficiency(diet);
        GrassReach = MathF.Pow(1 - browse, 1.2f); LeafReach = MathF.Pow(browse, 1.2f);
        WaterFitness = Genes.WaterFitness(g[(int)Gene.Aquatic]); LandFitness = Genes.LandFitness(g[(int)Gene.Aquatic]);
        Comfort = Genes.ComfortTemperature(g[(int)Gene.Insulation], size);
        ComfortWidth = Genes.ComfortWidth(g[(int)Gene.Tolerance]);
        Upkeep = 0.55f
            + 0.45f * speed * speed * gravity + 0.40f * g[(int)Gene.Armour] * gravity
            + 0.30f * g[(int)Gene.Attack] + 0.22f * g[(int)Gene.Sense] + 0.25f * g[(int)Gene.Tolerance]
            + 0.35f * g[(int)Gene.Lifespan] + 0.10f * g[(int)Gene.Fear];
        // Big bodies live slower: later death from age, and fewer accidents.
        Span = (40f + 120f * g[(int)Gene.Lifespan]) * MathF.Pow(AdultMass, 0.25f);
        BaseRisk = 0.002f * MathF.Pow(AdultMass, -0.25f);
    }
}

/// <summary>Settings that are the same on every planet. These are the knobs that tuning may change.</summary>
public sealed record Rules
{
    /// <summary>Energy locked in one unit of body mass.</summary>
    public float BodyEnergy { get; init; } = 4f;
    public float Metabolism { get; init; } = 0.10f;
    public float Appetite { get; init; } = 0.62f;
    public float MateDistance { get; init; } = 0.55f;
    public float SplitDistance { get; init; } = 0.45f;
    public float MergeDistance { get; init; } = 0.25f;
    public float MutationStep { get; init; } = 0.045f;
    public float HuntChance { get; init; } = 0.30f;
    /// <summary>Control experiment: climate no longer affects creatures, so climate traits can only drift.</summary>
    public bool ClimateMatters { get; init; } = true;
    public int MaxCreatures { get; init; } = 40000;
    /// <summary>How many creatures the planet starts with. They all begin in the same small patch of water.</summary>
    public int Founders { get; init; } = 10;
}

/// <summary>One planet with its life. Nothing here scores creatures: they eat, breed and die.</summary>
public sealed class World
{
    private const int G = Genes.Count;

    public Planet Planet { get; }
    public Rules Rules { get; }
    public SpeciesTracker Species { get; }
    public int Tick { get; private set; }
    public int Count { get; private set; }
    public Creature[] Creatures = new Creature[4096];
    /// <summary>Genes of creature i start at i * Genes.Count.</summary>
    public float[] Genome = new float[4096 * G];
    public long Births { get; private set; }
    public long Starved { get; private set; }
    public long Eaten { get; private set; }
    public long DiedOfAge { get; private set; }
    /// <summary>All plant energy ever eaten (after digestion) plus the founders' energy: the only income life has.</summary>
    public double EnergyIn { get; private set; }
    /// <summary>True if the safety cap was ever hit, which would make the run unreliable.</summary>
    public bool HitCap { get; private set; }

    private readonly Rng _rng;
    private readonly int[] _start;
    private int[] _members = new int[4096];
    private readonly float[] _threat, _prey;
    private readonly float[] _child = new float[G];
    private int _nextId;

    public World(PlanetConfig config, Rules? rules = null)
    {
        Rules = rules ?? new Rules();
        Planet = new Planet(config);
        Species = new SpeciesTracker(Rules);
        _rng = new Rng(config.Seed ^ 0xA5A5_0003UL);
        _start = new int[Planet.Tiles + 1];
        _threat = new float[Planet.Tiles];
        _prey = new float[Planet.Tiles];
        SeedLife(Rules.Founders);
    }

    public ReadOnlySpan<float> GenesOf(int i) => Genome.AsSpan(i * G, G);
    public float GeneOf(int i, Gene g) => Genome[i * G + (int)g];

    /// <summary>One founding species: a small, unspecialised plant eater living in the most comfortable water.</summary>
    private void SeedLife(int n)
    {
        var g = new float[G];
        Array.Fill(g, 0.3f);
        g[(int)Gene.Size] = 0.25f; g[(int)Gene.Diet] = 0.15f; g[(int)Gene.Aquatic] = 0.7f;
        g[(int)Gene.Attack] = 0.1f; g[(int)Gene.Armour] = 0.1f; g[(int)Gene.Tolerance] = 0.5f;
        g[(int)Gene.NeutralA] = g[(int)Gene.NeutralB] = 0.5f;
        g[(int)Gene.Mutability] = 0.5f;

        // Life starts in one place: the richest spot of the largest sea and, for many founders, the water around it.
        // In a small lake it could stay trapped for good.
        var water = LargestSea();
        int cradle = water.OrderByDescending(t => Planet.Capacity[t * Planet.Foods + Planet.Algae]).ThenBy(t => t).First();
        var tiles = water.OrderBy(t => Steps(t, cradle)).ThenBy(t => t).Take(1 + n / 5).ToArray();
        // The founders are given a body suited to where life starts.
        float home = tiles.Average(t => Planet.BaseTemperature[t]);
        g[(int)Gene.Insulation] = Math.Clamp((38f - 8f * 0.25f - home) / 48f, 0, 1);

        int species = Species.Found(g, 0, -1);
        for (int i = 0; i < n; i++)
        {
            for (int k = 0; k < G; k++) _child[k] = Math.Clamp(g[k] + 0.02f * _rng.Gaussian(), 0, 1);
            float mass = 0.6f * Genes.AdultMass(_child[0]);
            Add(tiles[_rng.Int(tiles.Length)], species, 0, mass, mass * 1.5f);
            EnergyIn += mass * (Rules.BodyEnergy + 1.5f);
        }
    }

    private int[] LargestSea()
    {
        int w = Planet.Width;
        var seen = new bool[Planet.Tiles];
        var largest = new List<int>();
        for (int first = 0; first < Planet.Tiles; first++)
        {
            if (seen[first] || !Planet.Water[first]) continue;
            var sea = new List<int> { first };
            seen[first] = true;
            for (int k = 0; k < sea.Count; k++)
            {
                int t = sea[k], x = t % w, row = t - x;
                foreach (int next in (int[])[row + (x + 1) % w, row + (x + w - 1) % w, t - w, t + w])
                {
                    if (next < 0 || next >= Planet.Tiles || seen[next] || !Planet.Water[next]) continue;
                    seen[next] = true;
                    sea.Add(next);
                }
            }
            if (sea.Count > largest.Count) largest = sea;
        }
        return [.. largest];
    }

    /// <summary>Squared distance between two tiles, the short way round the planet.</summary>
    private int Steps(int a, int b)
    {
        int w = Planet.Width, dx = Math.Abs(a % w - b % w), dy = a / w - b / w;
        dx = Math.Min(dx, w - dx);
        return dx * dx + dy * dy;
    }

    private void Add(int tile, int species, int generation, float mass, float energy)
    {
        if (Count == Creatures.Length)
        {
            Array.Resize(ref Creatures, Count * 2);
            Array.Resize(ref Genome, Count * 2 * G);
            Array.Resize(ref _members, Count * 2);
        }
        Creatures[Count] = new Creature
            { Tile = tile, Species = species, Generation = generation, Mass = mass, Energy = energy, Id = _nextId++,
              Body = new Body(_child, Planet.Config.Gravity) };
        _child.CopyTo(Genome, Count * G);
        Count++;
    }

    public void Step()
    {
        if (Tick % 5 == 0) Planet.UpdateClimate(Tick);
        Planet.GrowPlants();
        IndexTiles();
        int alive = Count;                       // newborns act from the next tick
        for (int i = 0; i < alive; i++)
        {
            if (Creatures[i].Dead) continue;
            Move(i);
            Eat(i);
            Live(i);
            if (!Creatures[i].Dead) TryBreed(i);
        }
        RemoveDead();
        Tick++;
        if (Tick % 200 == 0) Species.Update(this);
    }

    /// <summary>Lists who is where, and what each tile smells like: danger and possible prey.</summary>
    private void IndexTiles()
    {
        Array.Clear(_start); Array.Clear(_threat); Array.Clear(_prey);
        for (int i = 0; i < Count; i++)
        {
            ref var c = ref Creatures[i];
            _start[c.Tile + 1]++;
            float diet = Genome[i * G + (int)Gene.Diet];
            if (diet > 0.35f) _threat[c.Tile] += diet * Genome[i * G + (int)Gene.Attack] * MathF.Sqrt(c.Mass);
            _prey[c.Tile] += c.Mass;
        }
        for (int t = 0; t < Planet.Tiles; t++) _start[t + 1] += _start[t];
        // Counting sort: each tile's creatures end up next to each other in _members.
        Span<int> next = new int[Planet.Tiles];
        for (int i = 0; i < Count; i++)
        {
            int t = Creatures[i].Tile;
            _members[_start[t] + next[t]++] = i;
        }
    }

    private int Neighbours(int t) => _start[t + 1] - _start[t];

    private float ThermalStress(in Body b, int tile)
    {
        if (!Rules.ClimateMatters) return 0;
        float off = MathF.Abs(Planet.Temperature[tile] - b.Comfort);
        return MathF.Max(0, off - b.ComfortWidth);
    }

    private float MediumFitness(in Body b, int tile) => Planet.Water[tile] ? b.WaterFitness : b.LandFitness;

    /// <summary>Plant food this body could use in a tile.</summary>
    private float Forage(ReadOnlySpan<float> g, int tile)
    {
        int f = tile * Planet.Foods;
        if (Planet.Water[tile]) return Planet.Food[f + Planet.Algae];
        float b = g[(int)Gene.Browse];
        return Planet.Food[f + Planet.Grass] * (1 - b) + Planet.Food[f + Planet.Leaves] * b;
    }

    private float Appeal(int i, ReadOnlySpan<float> g, int tile)
    {
        ref readonly var body = ref Creatures[i].Body;
        float diet = g[(int)Gene.Diet], mass = Creatures[i].Mass, medium = MediumFitness(body, tile);
        int crowd = Neighbours(tile);
        float share = 1f / (1f + 0.35f * crowd);
        float plants = body.PlantEfficiency * Forage(g, tile) * share;
        float meat = body.MeatEfficiency * (0.35f * _prey[tile] + 1.5f * Planet.Carrion[tile] * share);
        float food = plants + meat;
        float score = MathF.Log(0.3f + food) * medium;
        score -= 0.16f * ThermalStress(body, tile);
        score -= 1.6f * (1 - medium);
        score -= 1.5f * g[(int)Gene.Fear] * (1 - diet) * _threat[tile] / (1f + _threat[tile] + 0.5f * MathF.Sqrt(mass));
        score += 0.5f * (g[(int)Gene.Herding] - 0.3f) * MathF.Min(crowd, 8) / 8f;
        return score;
    }

    private void Move(int i)
    {
        var g = GenesOf(i);
        ref var c = ref Creatures[i];
        // Fast or restless creatures reconsider where to be more often.
        if (_rng.Next() > 0.15f + 0.45f * g[(int)Gene.Speed] + 0.4f * g[(int)Gene.Roaming]) return;
        float noise = 1.4f * (1 - g[(int)Gene.Sense]) + 0.15f;
        int reach = 1 + (int)(2.99f * g[(int)Gene.Speed] * (0.4f + 0.6f * g[(int)Gene.Sense]));
        int x = c.Tile % Planet.Width, y = c.Tile / Planet.Width;
        int best = c.Tile;
        float bestScore = Appeal(i, g, c.Tile) + noise * _rng.Next() + 0.25f - 0.5f * g[(int)Gene.Roaming];
        int looks = 3 + (int)(4.99f * g[(int)Gene.Sense]);
        for (int k = 0; k < looks; k++)
        {
            int nx = x + _rng.Int(2 * reach + 1) - reach, ny = y + _rng.Int(2 * reach + 1) - reach;
            if (ny < 0 || ny >= Planet.Height) continue;
            nx = (nx + Planet.Width) % Planet.Width;
            int t = ny * Planet.Width + nx;
            float s = Appeal(i, g, t) + noise * _rng.Next();
            if (s > bestScore) { bestScore = s; best = t; }
        }
        if (best != c.Tile)
        {
            c.Tile = best;
            c.Energy -= 0.03f * Pow34(c.Mass) * Planet.Config.Gravity;
        }
    }

    private void Eat(int i)
    {
        var g = GenesOf(i);
        ref var c = ref Creatures[i];
        float room = 6f * c.Mass - c.Energy;
        if (room <= 0) return;
        float diet = g[(int)Gene.Diet], medium = MediumFitness(c.Body, c.Tile);
        float appetite = Rules.Appetite * Pow34(c.Mass) * medium;

        // Plants: the emptier the tile, the slower the feeding.
        float eff = c.Body.PlantEfficiency;
        if (eff > 0.05f)
        {
            int f = c.Tile * Planet.Foods;
            if (Planet.Water[c.Tile]) Graze(ref c, ref Planet.Food[f + Planet.Algae], appetite, eff);
            else
            {
                Graze(ref c, ref Planet.Food[f + Planet.Grass], appetite * c.Body.GrassReach, eff);
                Graze(ref c, ref Planet.Food[f + Planet.Leaves], appetite * c.Body.LeafReach, eff);
            }
        }

        float meat = c.Body.MeatEfficiency;
        if (meat < 0.03f) return;
        ref float carrion = ref Planet.Carrion[c.Tile];
        float scraps = MathF.Min(1.6f * appetite * carrion / (carrion + 1f), carrion);
        carrion -= scraps;
        c.Energy += scraps * meat;
        if (diet > 0.2f && c.Energy < 4f * c.Mass) Hunt(i, g, meat, medium);
    }

    private void Graze(ref Creature c, ref float food, float appetite, float eff)
    {
        float bite = MathF.Min(appetite * food / (food + 5f), food);
        food -= bite;
        c.Energy += bite * eff;
        EnergyIn += bite * eff;
    }

    private void Hunt(int i, ReadOnlySpan<float> g, float meat, float medium)
    {
        ref var c = ref Creatures[i];
        int start = _start[c.Tile], n = Neighbours(c.Tile);
        // Scarce prey is hard to find, which keeps hunters from wiping it out.
        if (n < 2 || _rng.Next() > n / (n + 2f)) return;
        int j = _members[start + _rng.Int(n)];
        ref var p = ref Creatures[j];
        if (j == i || p.Dead || p.Tile != c.Tile) return;
        var h = GenesOf(j);
        if (Genes.Distance(g, h) < Rules.MateDistance) return;    // own kind

        float strength = g[(int)Gene.Attack] * 2.2f + 0.9f * MathF.Log(c.Mass / p.Mass) + g[(int)Gene.Speed] * 1.2f;
        float defence = h[(int)Gene.Armour] * 2.2f + h[(int)Gene.Speed] * 1.2f + 0.7f * h[(int)Gene.Attack]
                      + 0.5f * h[(int)Gene.Fear] + 0.5f * h[(int)Gene.Sense] + 0.5f * h[(int)Gene.Herding] * MathF.Min(1, n / 10f);
        float odds = Rules.HuntChance * 2f / (1f + MathF.Exp(-2f * (strength - defence))) * medium;
        c.Energy -= 0.02f * Pow34(c.Mass);
        if (_rng.Next() > odds) return;

        float body = p.Mass * Rules.BodyEnergy + MathF.Max(0, p.Energy) * 0.7f;
        float want = MathF.Min(body, (6f * c.Mass - c.Energy) / meat);
        if (want < 0) want = 0;
        c.Energy += want * meat;
        Planet.Carrion[c.Tile] += body - want;
        p.Dead = true; p.Mass = 0; p.Energy = 0;                    // body already shared out
        Eaten++;
    }

    /// <summary>Pay the running costs of this body, grow, and maybe die.</summary>
    private void Live(int i)
    {
        ref var c = ref Creatures[i];
        // Heavy bodies suffer on heavy planets.
        float upkeep = c.Body.Upkeep + 0.05f * Planet.Config.Gravity * MathF.Sqrt(c.Mass);
        float stress = ThermalStress(c.Body, c.Tile);
        upkeep += 0.09f * stress;
        upkeep += 1.2f * (1 - MediumFitness(c.Body, c.Tile));
        c.Energy -= Rules.Metabolism * Pow34(c.Mass) * upkeep;
        c.Age++;

        float adult = c.Body.AdultMass;
        if (c.Mass < adult && c.Energy > 0.8f * c.Mass)
        {
            float grow = MathF.Min(0.12f * Pow34(c.Mass), MathF.Min(adult - c.Mass, 0.3f * c.Energy / Rules.BodyEnergy));
            c.Mass += grow; c.Energy -= grow * Rules.BodyEnergy;
        }

        if (c.Energy <= 0) { c.Energy = 0; Starved++; Die(ref c); return; }
        float old = c.Age / c.Body.Span; old *= old * old;
        float risk = c.Body.BaseRisk + 0.0008f * stress + 0.08f * old * old;
        if (_rng.Next() < risk) { DiedOfAge++; Die(ref c); }
    }

    private void Die(ref Creature c)
    {
        Planet.Carrion[c.Tile] += c.Mass * Rules.BodyEnergy + c.Energy;
        c.Dead = true; c.Mass = 0; c.Energy = 0;
    }

    private void TryBreed(int i)
    {
        var g = GenesOf(i);
        ref var c = ref Creatures[i];
        float adult = c.Body.AdultMass;
        if (c.Mass < 0.85f * adult || c.Energy < 2.6f * c.Mass) return;
        if (Count >= Rules.MaxCreatures) { HitCap = true; return; }

        // Look for a compatible partner nearby; with none around, self-fertilise.
        int mate = i, start = _start[c.Tile], n = Neighbours(c.Tile);
        for (int k = 0; k < 6 && n > 0; k++)
        {
            int j = _members[start + _rng.Int(n)];
            if (j == i || Creatures[j].Dead) continue;
            if (Genes.Distance(g, GenesOf(j)) < Rules.MateDistance) { mate = j; break; }
        }

        int litter = 1 + (int)(5.99f * g[(int)Gene.Litter]);
        float birthMass = adult * (0.06f + 0.3f * g[(int)Gene.Investment]);
        float cost = birthMass * (Rules.BodyEnergy + 1.2f);
        float budget = c.Energy - 0.8f * c.Mass;
        int generation = Math.Max(c.Generation, Creatures[mate].Generation) + 1;
        int species = c.Species, tile = c.Tile;
        for (int b = 0; b < litter && budget >= cost; b++)
        {
            budget -= cost;
            Creatures[i].Energy -= cost;
            MakeGenes(i, mate);
            Add(tile, species, generation, birthMass, birthMass * 1.2f);
            Births++;
        }
    }

    private void MakeGenes(int mother, int father)
    {
        float rate = 0.02f + 0.16f * GeneOf(mother, Gene.Mutability);
        for (int k = 0; k < G; k++)
        {
            float v = Genome[(_rng.Next() < 0.5f ? mother : father) * G + k];
            if (_rng.Next() < rate)
            {
                // Rarely, a gene changes a lot at once.
                v += Rules.MutationStep * _rng.Gaussian() * (_rng.Next() < 0.02f ? 5f : 1f);
                v = Math.Clamp(v < 0 ? -v : v > 1 ? 2 - v : v, 0, 1);                // reflect, so genes don't pile up at the ends
            }
            _child[k] = v;
        }
    }

    private void RemoveDead()
    {
        int w = 0;
        for (int i = 0; i < Count; i++)
        {
            if (Creatures[i].Dead) continue;
            if (w != i)
            {
                Creatures[w] = Creatures[i];
                Array.Copy(Genome, i * G, Genome, w * G, G);
            }
            w++;
        }
        Count = w;
    }

    public double MeanGeneration()
    {
        if (Count == 0) return 0;
        long s = 0;
        for (int i = 0; i < Count; i++) s += Creatures[i].Generation;
        return (double)s / Count;
    }

    /// <summary>Energy held by bodies and stores right now.</summary>
    public double EnergyHeld()
    {
        double s = 0;
        for (int i = 0; i < Count; i++) s += Creatures[i].Mass * Rules.BodyEnergy + Creatures[i].Energy;
        foreach (float c in Planet.Carrion) s += c;
        return s;
    }

    private static float Pow34(float m) { float r = MathF.Sqrt(m); return r * MathF.Sqrt(r); }
}
