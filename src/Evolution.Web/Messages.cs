using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using Evolution.Core;

namespace Evolution.Web;

/// <summary>What the browser receives. Big, frequent things are binary; the rest is JSON.</summary>
public static class Messages
{
    public const uint FrameKind = 1, GroundKind = 2;
    public const int HeaderSize = 16;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Header: kind, tick, creature count (uint32) and mean generation (float32).
    /// Then one array per field: id (uint32), tile (uint16), species (uint16), mass (uint8, logarithmic).
    /// </summary>
    public static byte[] Frame(World w)
    {
        int n = w.Count;
        var data = new byte[HeaderSize + n * 9];
        Header(data, FrameKind, w.Tick, n, (float)w.MeanGeneration());
        var ids = MemoryMarshal.Cast<byte, uint>(data.AsSpan(HeaderSize, n * 4));
        var tiles = MemoryMarshal.Cast<byte, ushort>(data.AsSpan(HeaderSize + n * 4, n * 2));
        var species = MemoryMarshal.Cast<byte, ushort>(data.AsSpan(HeaderSize + n * 6, n * 2));
        var mass = data.AsSpan(HeaderSize + n * 8, n);
        for (int i = 0; i < n; i++)
        {
            ref var c = ref w.Creatures[i];
            ids[i] = (uint)c.Id; tiles[i] = (ushort)c.Tile; species[i] = (ushort)c.Species;
            mass[i] = PackMass(c.Mass);
        }
        return data;
    }

    /// <summary>0.01 to 100 on a logarithmic scale. The browser unpacks it with 10^(v / 255 * 4 - 2).</summary>
    public static byte PackMass(float mass) =>
        (byte)Math.Clamp(MathF.Round((MathF.Log10(MathF.Max(mass, 0.01f)) + 2) / 4 * 255), 0, 255);

    /// <summary>Per tile: grass or algae, leaves (0-255) and temperature (°C + 100).</summary>
    public static byte[] Ground(World w)
    {
        var p = w.Planet;
        int n = p.Tiles;
        var data = new byte[HeaderSize + n * 3];
        Header(data, GroundKind, w.Tick, n, 0);
        for (int t = 0; t < n; t++)
        {
            int f = t * Planet.Foods;
            data[HeaderSize + t] = Share(p.Water[t] ? p.Food[f + Planet.Algae] / 26f : p.Food[f + Planet.Grass] / 34f);
            data[HeaderSize + n + t] = Share(p.Food[f + Planet.Leaves] / 46f);
            data[HeaderSize + 2 * n + t] = (byte)Math.Clamp(p.Temperature[t] + 100, 0, 255);
        }
        return data;
        static byte Share(float v) => (byte)Math.Clamp(v * 255, 0, 255);
    }

    private static void Header(Span<byte> data, uint kind, int tick, int count, float value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(data, kind);
        BinaryPrimitives.WriteInt32LittleEndian(data[4..], tick);
        BinaryPrimitives.WriteInt32LittleEndian(data[8..], count);
        BinaryPrimitives.WriteSingleLittleEndian(data[12..], value);
    }

    public static byte[] PlanetInfo(World w)
    {
        var (p, c) = (w.Planet, w.Planet.Config);
        return Pack(new
        {
            type = "planet", seed = c.Seed, width = p.Width, height = p.Height, yearLength = Planet.YearLength,
            temperature = c.MeanTemperature, water = c.WaterFraction, gravity = c.Gravity, tilt = c.AxialTilt, rain = c.Rainfall,
            elevation = p.Elevation.Select(e => (int)MathF.Round(e * 1000)),
        });
    }

    public static byte[] State(int speed, int ticksPerSecond, bool paused) => Pack(new { type = "state", speed, ticksPerSecond, paused });

    public static byte[] SpeciesList(World w, SpeciesNames names)
    {
        var all = w.Species.All;
        return Pack(new
        {
            type = "species",
            list = Observer.Look(w, minPopulation: 1).Top.Select(s => new
            {
                id = s.Id, name = names[all[s.Id], all],
                parent = all[s.Id].Parent >= 0 ? names[all[all[s.Id].Parent], all] : null,
                bornYear = all[s.Id].BornTick / Planet.YearLength,
                count = s.Population, niche = s.Niche, home = s.Temperature,
                comfort = Genes.ComfortTemperature(s.Average[(int)Gene.Insulation], s.Average[(int)Gene.Size]),
                mass = Genes.AdultMass(s.Average[(int)Gene.Size]), genes = s.Average.Select(g => MathF.Round(g, 3)),
            }),
        });
    }

    /// <summary>One creature up close, or just its id and "dead" when it is no longer there.</summary>
    public static byte[] CreatureInfo(World w, int id)
    {
        int i = Array.FindIndex(w.Creatures, 0, w.Count, c => c.Id == id);
        if (i < 0) return Pack(new { type = "creature", id, dead = true });
        var c = w.Creatures[i];
        return Pack(new
        {
            type = "creature", id, dead = false, species = c.Species, age = c.Age, generation = c.Generation,
            mass = c.Mass, adultMass = c.Body.AdultMass, energy = Math.Clamp(c.Energy / (6f * c.Mass), 0, 1),
            temperature = w.Planet.Temperature[c.Tile], comfort = c.Body.Comfort, comfortWidth = c.Body.ComfortWidth,
            water = w.Planet.Water[c.Tile], genes = w.GenesOf(i).ToArray(),
        });
    }

    private static byte[] Pack(object o) => JsonSerializer.SerializeToUtf8Bytes(o, Json);
}
