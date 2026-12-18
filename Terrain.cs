using System.Numerics;
using static System.Math;

namespace Wanderland;

// Keep the original Mulberry32 sequence and double-precision noise coordinates:
// the same world number should still lead to the same valley.
internal struct Sequence(uint state)
{
    public double Next()
    {
        uint t = state += 0x6D2B79F5;
        t = (t ^ t >> 15) * (1 | t);
        t ^= t + (t ^ t >> 7) * (61 | t);
        return (t ^ t >> 14) / 4294967296.0;
    }

    public float Range(float low, float high) => low + (high - low) * (float)Next();
}

internal sealed class Terrain
{
    public int Seed { get; }
    private readonly byte[] permutation = new byte[512];
    private static readonly int[] Gx = [1, -1, 1, -1, 1, -1, 0, 0];
    private static readonly int[] Gz = [1, 1, -1, -1, 0, 0, 1, -1];

    public Terrain(int seed)
    {
        Seed = seed;
        var random = new Sequence((uint)seed);
        for (int i = 0; i < 256; i++) permutation[i] = (byte)i;
        for (int i = 255; i > 0; i--)
        {
            int j = (int)(random.Next() * (i + 1));
            (permutation[i], permutation[j]) = (permutation[j], permutation[i]);
        }
        Array.Copy(permutation, 0, permutation, 256, 256);
    }

    private double Noise(double x, double z)
    {
        double f = .5 * (Sqrt(3) - 1), g = (3 - Sqrt(3)) / 6;
        double s = (x + z) * f;
        int i = (int)Floor(x + s), j = (int)Floor(z + s);
        double t = (i + j) * g, u = x - i + t, v = z - j + t;
        int a = u > v ? 1 : 0, b = 1 - a;
        i &= 255;
        j &= 255;
        return 70 * (Corner(u, v, i, j) + Corner(u - a + g, v - b + g, i + a, j + b)
            + Corner(u - 1 + 2 * g, v - 1 + 2 * g, i + 1, j + 1));
    }

    private double Corner(double x, double z, int i, int j)
    {
        double t = .5 - x * x - z * z;
        if (t <= 0) return 0;
        int k = permutation[i + permutation[j]] & 7;
        t *= t;
        return t * t * (Gx[k] * x + Gz[k] * z);
    }

    private double Fractal(double x, double z, int count, bool ridge = false)
    {
        double sum = 0, weights = 0, amplitude = 1, frequency = 1;
        for (int i = 0; i < count; i++)
        {
            double n = Noise(x * frequency, z * frequency);
            if (ridge) n = (1 - Abs(n)) * (1 - Abs(n));
            sum += amplitude * n;
            weights += amplitude;
            amplitude *= .5;
            frequency *= ridge ? 2.1 : 2.03;
        }
        return sum / weights;
    }

    private static double Smooth(double a, double b, double x)
    {
        double t = Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public double Height(double x, double z)
    {
        double h = Fractal(x * .0035, z * .0035, 5) * 15 + 5;
        double m = Fractal(x * .0015 + 41.7, z * .0015 - 13.3, 4);
        double w = Noise(x * .0012 + 9.1, z * .0012 - 4.4);
        double river = Abs(Noise(x * .0021 + w * .7, z * .0021 - w * .7 + 17.7));
        if (h > 0) h *= .32 + .68 * Smooth(0, .15, river);
        if (m > .1)
        {
            double crags = Fractal(x * .006 + 7.3, z * .006 - 3.1, 4, true);
            h += (m - .1) * (m - .1) * 312 * (.42 + 1.05 * crags) * Smooth(.04, .42, river);
        }
        if (h > 16)
        {
            double rib = 1 - Abs(Noise(x * .046 + Noise(x * .011, z * .011) * .62, z * .038));
            h += Smooth(16, 65, h) * ((rib * rib - .45) * 9 + Noise(x * .12, z * .1) * 1.45);
        }
        double bank = Smooth(.018, .067, river);
        return -2.4 + (h + 2.4) * bank + bank * (1 - bank) *
            (.94 * Noise(x * .14, z * .14) + .35 * Noise(x * .39, z * .39));
    }

    public double Forest(double x, double z) => Clamp(Noise(x * .0055 + 300, z * .0055 - 120) * .9 + .5, 0, 1);

    public (Vector2 Point, float Yaw) Spawn()
    {
        var rng = new Sequence((uint)Seed ^ 0x1357);
        double best = double.NegativeInfinity;
        (Vector2, float) spot = default;
        ReadOnlySpan<int> near = [12, 21, 34, 48], far = [105, 165, 230, 310];
        for (int i = 0; i < 1100; i++)
        {
            double x = rng.Next() * 800 - 400, z = rng.Next() * 800 - 400;
            double h = Height(x, z), f = Forest(x, z);
            if (h < 1.6 || h > 8 || f > .5 ||
                double.Hypot(Height(x + 1, z) - Height(x - 1, z), Height(x, z + 1) - Height(x, z - 1)) > .52) continue;
            for (int j = 0; j < 10; j++)
            {
                double a = j * PI / 5, dx = -Sin(a), dz = -Cos(a);
                double Sample(double d, double side = 0) => Height(x + d * dx + side * dz, z + d * dz - side * dx);
                if (Sample(-6) > h + 1.5 || Sample(5) > h + .3) continue;
                double score = 1 - f;
                foreach (int d in near) if (Sample(d) < -.25) score += .85;
                if (score < 2 && best > 2) continue;
                double peak = 0;
                foreach (int d in far)
                    for (int k = -1; k <= 1; k++) peak = Max(peak, Sample(d, d * .48 * k) / d);
                score += 3 * Smooth(.08, .39, peak) - 2 * Smooth(.54, .98, peak) + .56 * (1 - Abs(.85 * dx + .35 * dz));
                for (int side = -1; side <= 1; side += 2)
                {
                    if (Sample(26, side * 10) < 0) score += .35;
                    score += .38 * Forest(x + dx * 32 + dz * side * 22, z + dz * 32 - dx * side * 22);
                }
                if (score <= best) continue;
                best = score;
                spot = (new((float)x, (float)z), (float)a);
            }
        }
        return spot;
    }
}
