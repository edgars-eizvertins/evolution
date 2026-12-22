namespace Evolution.Core;

/// <summary>Small deterministic generator (xoshiro256**). Same seed, same planet, same history.</summary>
public sealed class Rng
{
    private ulong _a, _b, _c, _d;
    private float _spare;
    private bool _hasSpare;

    public Rng(ulong seed)
    {
        _a = Mix(ref seed); _b = Mix(ref seed); _c = Mix(ref seed); _d = Mix(ref seed);
    }

    private static ulong Mix(ref ulong s)
    {
        ulong z = s += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public ulong NextULong()
    {
        ulong r = ulong.RotateLeft(_b * 5, 7) * 9, t = _b << 17;
        _c ^= _a; _d ^= _b; _b ^= _c; _a ^= _d; _c ^= t;
        _d = ulong.RotateLeft(_d, 45);
        return r;
    }

    /// <summary>Uniform in [0, 1).</summary>
    public float Next() => (NextULong() >> 40) * (1f / (1 << 24));

    public float Range(float lo, float hi) => lo + (hi - lo) * Next();

    /// <summary>Uniform integer in [0, n).</summary>
    public int Int(int n) => (int)(((NextULong() >> 32) * (ulong)n) >> 32);

    public float Gaussian()
    {
        if (_hasSpare) { _hasSpare = false; return _spare; }
        float u, v, s;
        do { u = 2 * Next() - 1; v = 2 * Next() - 1; s = u * u + v * v; } while (s >= 1 || s == 0);
        float m = MathF.Sqrt(-2 * MathF.Log(s) / s);
        _spare = v * m; _hasSpare = true;
        return u * m;
    }
}
