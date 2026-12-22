namespace Evolution.Core;

/// <summary>Latin-sounding names. A new species usually keeps its parent's first name, so relatives are easy to spot.</summary>
public sealed class SpeciesNames(ulong seed)
{
    private static readonly string[] Start = ["Bra", "Cal", "Dro", "Fen", "Gal", "Hel", "Kor", "Lim", "Mor", "Nar", "Ori", "Pel", "Rho", "Sil", "Tar", "Umb", "Vel", "Xan", "Zor", "Eri"];
    private static readonly string[] Middle = ["a", "i", "o", "u", "ado", "eno", "ila", "oro", "uri", "ata"];
    private static readonly string[] GenusEnd = ["don", "pus", "rus", "therium", "ceps", "lla", "nax", "ris", "saur", "mys"];
    private static readonly string[] KindEnd = ["nis", "tus", "ra", "lis", "cola", "ensis", "dus", "vaga", "x", "sus"];

    private readonly Dictionary<int, string> _names = [];
    private readonly HashSet<string> _used = [];

    public string this[SpeciesRecord s, IReadOnlyList<SpeciesRecord> all]
    {
        get
        {
            if (_names.TryGetValue(s.Id, out var known)) return known;
            var rng = new Rng(seed * 1_000_003UL + (ulong)s.Id);
            string? genus = s.Parent >= 0 && rng.Next() < 0.7f ? this[all[s.Parent], all].Split(' ')[0] : null;
            string name;
            do
            {
                string first = genus ?? Pick(rng, Start) + Pick(rng, Middle) + Pick(rng, GenusEnd);
                name = first + " " + (Pick(rng, Start) + Pick(rng, Middle) + Pick(rng, KindEnd)).ToLowerInvariant();
            } while (!_used.Add(name));
            return _names[s.Id] = name;
        }
    }

    private static string Pick(Rng rng, string[] from) => from[rng.Int(from.Length)];
}
