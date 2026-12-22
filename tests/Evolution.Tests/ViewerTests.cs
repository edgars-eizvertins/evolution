using System.Text.Json;
using Evolution.Core;
using Evolution.Web;

namespace Evolution.Tests;

public class ViewerTests
{
    [Fact]
    public void Frame_carries_every_creature_in_id_order()
    {
        var w = Sim.Run(5, 300);
        byte[] f = Messages.Frame(w);
        Assert.Equal(Messages.HeaderSize + w.Count * 9, f.Length);
        Assert.Equal(Messages.FrameKind, BitConverter.ToUInt32(f, 0));
        Assert.Equal(300, BitConverter.ToInt32(f, 4));
        Assert.Equal(w.Count, BitConverter.ToInt32(f, 8));
        uint before = 0;
        for (int i = 0; i < w.Count; i++)
        {
            uint id = BitConverter.ToUInt32(f, 16 + i * 4);
            Assert.Equal((uint)w.Creatures[i].Id, id);
            Assert.True(i == 0 || id > before);                  // the page relies on this to match positions
            before = id;
            Assert.Equal(w.Creatures[i].Tile, BitConverter.ToUInt16(f, 16 + w.Count * 4 + i * 2));
        }
    }

    [Fact]
    public void Watching_does_not_change_history()
    {
        World a = Sim.Run(6, 600), b = new(PlanetConfig.Random(6));
        var names = new SpeciesNames(6);
        for (int i = 0; i < 600; i++) { b.Step(); if (i % 50 == 0) { Messages.SpeciesList(b, names); Messages.Ground(b); Messages.Frame(b); } }
        Assert.Equal(Messages.Frame(a), Messages.Frame(b));
    }

    [Fact]
    public void A_missing_creature_is_reported_dead()
    {
        var w = new World(PlanetConfig.Random(5));
        Assert.True(JsonDocument.Parse(Messages.CreatureInfo(w, 999_999)).RootElement.GetProperty("dead").GetBoolean());
        Assert.False(JsonDocument.Parse(Messages.CreatureInfo(w, 3)).RootElement.GetProperty("dead").GetBoolean());
    }

    [Fact]
    public void Species_names_are_unique_and_repeatable()
    {
        var all = Enumerable.Range(0, 300).Select(i => new SpeciesRecord { Id = i, Parent = i == 0 ? -1 : i / 2, BornTick = 0, Average = [] }).ToList();
        string[] Names() { var n = new SpeciesNames(9); return all.Select(s => n[s, all]).ToArray(); }
        Assert.Equal(300, Names().Distinct().Count());
        Assert.Equal(Names(), Names());
    }
}
