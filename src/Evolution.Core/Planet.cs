namespace Evolution.Core;

public sealed record PlanetConfig(
    ulong Seed, int Width, int Height, float MeanTemperature, float PolarDrop, float AxialTilt,
    float WaterFraction, float Gravity, float Rainfall, float ClimateSwing, int ClimatePeriod)
{
    /// <summary>A random planet. Some are deliberately harsh: not every world has to work.</summary>
    public static PlanetConfig Random(ulong seed)
    {
        var r = new Rng(seed ^ 0xA5A5_0001UL);
        int h = 32 + 8 * r.Int(5);
        return new PlanetConfig(seed, h * 2, h,
            MeanTemperature: r.Range(4, 26),
            PolarDrop: r.Range(20, 50),
            AxialTilt: r.Range(0, 40),
            WaterFraction: r.Range(0.15f, 0.8f),
            Gravity: r.Range(0.5f, 1.8f),
            Rainfall: r.Range(0.5f, 1.4f),
            ClimateSwing: r.Range(0, 5),
            ClimatePeriod: 8000 + r.Int(16000));
    }
}

/// <summary>The map: terrain, climate and plants. Wraps east-west, ends at the poles.</summary>
public sealed class Planet
{
    public const int Grass = 0, Leaves = 1, Algae = 2, Foods = 3;
    public const int YearLength = 60;

    public PlanetConfig Config { get; }
    public int Width { get; }
    public int Height { get; }
    public int Tiles { get; }

    public readonly bool[] Water;
    public readonly float[] Elevation, Moisture, BaseTemperature, Temperature;
    /// <summary>Food per tile, laid out tile * Foods + kind.</summary>
    public readonly float[] Food, Capacity;
    public readonly float[] Carrion;
    private readonly float[] _latitude;

    public Planet(PlanetConfig config)
    {
        Config = config; Width = config.Width; Height = config.Height; Tiles = Width * Height;
        Water = new bool[Tiles];
        Elevation = new float[Tiles]; Moisture = new float[Tiles];
        BaseTemperature = new float[Tiles]; Temperature = new float[Tiles];
        Food = new float[Tiles * Foods]; Capacity = new float[Tiles * Foods];
        Carrion = new float[Tiles]; _latitude = new float[Height];

        var rng = new Rng(config.Seed ^ 0xA5A5_0002UL);
        float[] height = Noise(rng, 4), wet = Noise(rng, 5);
        float[] sorted = (float[])height.Clone();
        Array.Sort(sorted);
        float sea = sorted[Math.Clamp((int)(config.WaterFraction * Tiles), 0, Tiles - 1)];
        float top = sorted[^1], floor = sorted[0];

        for (int y = 0; y < Height; y++)
        {
            float lat = _latitude[y] = 2f * (y + 0.5f) / Height - 1f;
            // Wet at the equator and mid-latitudes, dry around 30 degrees and at the poles.
            float belt = 0.15f * MathF.Cos(lat * MathF.PI * 3f);
            for (int x = 0; x < Width; x++)
            {
                int t = y * Width + x;
                Water[t] = height[t] < sea;
                Elevation[t] = Water[t] ? -(sea - height[t]) / (sea - floor + 1e-6f)
                                        : (height[t] - sea) / (top - sea + 1e-6f);
                Moisture[t] = Math.Clamp((wet[t] + belt) * config.Rainfall, 0, 1);
                BaseTemperature[t] = config.MeanTemperature + config.PolarDrop * (1f / 3f - lat * lat)
                                     - (Water[t] ? 0 : 18f * Elevation[t] * Elevation[t]);
            }
        }
        UpdateClimate(0);
        for (int i = 0; i < Food.Length; i++) Food[i] = Capacity[i] * 0.5f;
    }

    /// <summary>Seasons plus a slow ice-age cycle, then what each tile can grow in that weather.</summary>
    public void UpdateClimate(int tick)
    {
        float season = MathF.Sin(2 * MathF.PI * tick / YearLength);
        float drift = Config.ClimateSwing * MathF.Sin(2 * MathF.PI * tick / Config.ClimatePeriod);
        float tilt = Config.AxialTilt * 0.5f;
        for (int y = 0; y < Height; y++)
        {
            float swing = tilt * _latitude[y] * season;
            for (int x = 0; x < Width; x++)
            {
                int t = y * Width + x;
                // Water stores heat, so seasons are milder there.
                float temp = Temperature[t] = BaseTemperature[t] + drift + swing * (Water[t] ? 0.4f : 1f);
                int f = t * Foods;
                if (Water[t])
                {
                    float shallow = 1f + 0.8f * Elevation[t];
                    Capacity[f + Algae] = 26f * MathF.Max(0.15f, shallow) * Bell(temp, 16, 16);
                }
                else
                {
                    float m = Moisture[t];
                    Capacity[f + Grass] = 34f * MathF.Min(1, m * 2.5f) * (1.1f - 0.6f * m) * Bell(temp, 16, 14);
                    Capacity[f + Leaves] = 46f * MathF.Max(0, m - 0.3f) / 0.7f * Bell(temp, 21, 13);
                }
            }
        }
    }

    public void GrowPlants()
    {
        for (int t = 0; t < Tiles; t++)
        {
            int f = t * Foods;
            for (int k = 0; k < Foods; k++)
            {
                float cap = Capacity[f + k], food = Food[f + k];
                if (cap <= 0.01f) { Food[f + k] = food * 0.95f; continue; }
                // Logistic growth from a seed bank, so grazed tiles recover.
                float rate = k == Leaves ? 0.05f : 0.08f;
                Food[f + k] = food > cap ? food - (food - cap) * 0.05f
                                         : food + rate * (food + 0.08f * cap) * (1 - food / cap);
            }
            Carrion[t] *= 0.96f;
        }
    }

    private static float Bell(float x, float mid, float width)
    {
        float d = (x - mid) / width;
        return MathF.Max(0, MathF.Exp(-d * d) - 0.02f);
    }

    /// <summary>Smooth fractal noise in roughly [0, 1] that joins up at the east-west edge.</summary>
    private float[] Noise(Rng rng, int cells)
    {
        var sum = new float[Tiles];
        float amp = 1, total = 0;
        for (int octave = 0; octave < 4; octave++, cells *= 2, amp *= 0.5f)
        {
            int cw = cells * 2, ch = cells + 1;
            var grid = new float[cw * ch];
            for (int i = 0; i < grid.Length; i++) grid[i] = rng.Next();
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                float gx = (float)x / Width * cw, gy = (float)y / Height * cells;
                int x0 = (int)gx, y0 = (int)gy, x1 = (x0 + 1) % cw, y1 = Math.Min(y0 + 1, ch - 1);
                float fx = Smooth(gx - x0), fy = Smooth(gy - y0);
                float a = grid[y0 * cw + x0] * (1 - fx) + grid[y0 * cw + x1] * fx;
                float b = grid[y1 * cw + x0] * (1 - fx) + grid[y1 * cw + x1] * fx;
                sum[y * Width + x] += amp * (a * (1 - fy) + b * fy);
            }
            total += amp;
        }
        for (int i = 0; i < sum.Length; i++) sum[i] /= total;
        return sum;
        static float Smooth(float v) => v * v * (3 - 2 * v);
    }
}
