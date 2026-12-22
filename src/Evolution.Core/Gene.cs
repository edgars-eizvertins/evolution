namespace Evolution.Core;

/// <summary>
/// Every gene is a number from 0 to 1. Functional genes always have a cost as well as a benefit.
/// The neutral markers do nothing: they are the built-in control for telling adaptation from drift.
/// </summary>
public enum Gene
{
    Size, Speed, Insulation, Tolerance, Diet, Browse, Aquatic, Attack, Armour, Sense,
    Litter, Investment, Lifespan, Fear, Herding, Roaming, Mutability,
    NeutralA, NeutralB,
}

public static class Genes
{
    public const int Count = 19;
    /// <summary>The first 17 genes affect the creature; only these count towards genetic distance.</summary>
    public const int Functional = 17;

    /// <summary>Adult body mass, 0.4 to 40.</summary>
    public static float AdultMass(float size) => 0.4f * MathF.Pow(100f, size);

    /// <summary>Air temperature (°C) at which this body is comfortable. Big bodies hold heat, so they prefer it cooler.</summary>
    public static float ComfortTemperature(float insulation, float size) => 38f - 48f * insulation - 8f * size;

    /// <summary>Degrees away from comfort that cost nothing.</summary>
    public static float ComfortWidth(float tolerance) => 3f + 12f * tolerance;

    /// <summary>A bigger gut digests tough plants better.</summary>
    public static float PlantEfficiency(float diet, float size) => MathF.Pow(1f - diet, 1.1f) * (0.75f + 0.35f * size);
    public static float MeatEfficiency(float diet) => MathF.Pow(diet, 1.1f);

    /// <summary>Amphibians are decent in both media, best in neither.</summary>
    public static float WaterFitness(float aquatic) => 1f - (1f - aquatic) * (1f - aquatic);
    public static float LandFitness(float aquatic) => 1f - aquatic * aquatic;

    public static float Distance(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        float s = 0;
        for (int i = 0; i < Functional; i++) { float d = a[i] - b[i]; s += d * d; }
        return MathF.Sqrt(s);
    }
}
