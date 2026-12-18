using System.Numerics;
using static System.MathF;

namespace Wanderland;

internal readonly record struct Prop(string Model, Vector3 Position, float Yaw, float Scale, float Radius = 0)
{
    public Vector2 Point => new(Position.X, Position.Z);
    public bool Shelter => Radius >= 2;
    public Matrix4x4 Transform => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateRotationY(Yaw) *
        Matrix4x4.CreateTranslation(Position);
}

internal readonly record struct Bridge(Vector2 Point, float Level, bool East, float Half)
{
    public bool Contains(Vector2 p, float margin = 0)
    {
        Vector2 d = Vector2.Abs(p - Point);
        return (East ? d.X : d.Y) <= Half + margin && (East ? d.Y : d.X) <= 1.28f + margin;
    }
}

internal sealed class Tile
{
    public const int Size = 48, Segments = 32;
    public const float Step = (float)Size / Segments;
    public readonly Vector2 Origin;
    public readonly List<Prop> Props = [];
    public readonly Bridge? Crossing;
    private readonly float[,] heights = new float[Segments + 3, Segments + 3];
    public float Height(int x, int z) => heights[x + 1, z + 1];

    public Tile(Terrain terrain, int cx, int cz, Vector2 spawn, bool sceneryOnly = false)
    {
        Origin = new(cx * Size, cz * Size);
        for (int z = -1; z <= Segments + 1; z++)
            for (int x = -1; x <= Segments + 1; x++)
                heights[x + 1, z + 1] = (float)terrain.Height(Origin.X + x * Step, Origin.Y + z * Step);
        var rng = new Sequence((uint)(terrain.Seed ^ cx * 39217 ^ cz * 76231));
        if (rng.Next() < .55) Crossing = FindBridge();
        Vector2? clearing = null;
        for (int attempt = 0; attempt < 36; attempt++)
        {
            Vector2 p = Origin + new Vector2(rng.Range(8, 40), rng.Range(8, 40));
            float y = Ground(p);
            if (y < 1 || y > 35 || Vector2.Distance(p, spawn) < 17 || Crossing?.Contains(p, 6) == true) continue;
            float slope = 0;
            for (int i = 0; i < 8; i++)
                slope = Max(slope, Abs(Ground(p + 4 * Coordinates.Forward(i * PI / 4)) - y));
            if (slope > .85f) continue;
            string[] homes = ["logCabins0", "house0", "cabin0", "hut0", "tents0", "tents1"];
            string model = homes[(int)(rng.Next() * homes.Length)];
            Props.Add(new(model, p.At(y), 0, 1, model.StartsWith("tents") ? 2.3f : 3.1f));
            clearing = p;
            Vector2 fire = p + new Vector2(2, 5);
            Props.Add(new("fire0", fire.At(Ground(fire)), 0, 1, .6f));
            break;
        }

        // All buildings, trees and boulders precede the small ground cover.
        for (int i = 0; i < (sceneryOnly ? 75 : 760); i++)
        {
            Vector2 p = Origin + new Vector2(rng.Range(0, Size), rng.Range(0, Size));
            float y = Ground(p);
            if (y < -.55f || y > 65 || Crossing?.Contains(p, 1) == true ||
                clearing is { } c && Vector2.Distance(p, c) < 6) continue;
            string model;
            float scale = rng.Range(.72f, 1.32f), radius = 0;
            if (y < .35f)
            {
                if (i > 100) continue;
                model = y < 0 ? "lily0" : "reeds0";
                y = Max(y, .035f);
            }
            else if (i < 60)
            {
                if (Vector2.Distance(p, spawn) < 7 || rng.Next() > terrain.Forest(p.X, p.Y) * .79) continue;
                model = (y > 23 || rng.Next() < .43 ? "pine" : rng.Next() < .57 ? "oak" : "birch") + (i % 2);
                radius = .29f * scale;
            }
            else if (i < 75)
            {
                if (Vector2.Distance(p, spawn) < 3) continue;
                model = i < 67 ? "bush0" : i < 69 ? "fern0" : i < 70 ? "log0" : i < 73 ? "moss0" : "rock1";
                if (i >= 70) radius = .55f * scale;
            }
            else if (y > 34) continue;
            else model = i < 85 ? "flowers" + i % 2 : i < 88 ? "mush0" : "grass0";
            Props.Add(new(model, p.At(y), rng.Range(0, Tau), scale, radius));
        }
    }

    // Interpolate the same two triangles used by the GPU, including at negative chunk coordinates.
    public float Ground(Vector2 point)
    {
        var grid = (point - Origin) / Step;
        int x = (int)Floor(grid.X), z = (int)Floor(grid.Y);
        float u = grid.X - x, v = grid.Y - z;
        float b = Height(x + 1, z), c = Height(x, z + 1);
        return u + v <= 1
            ? Height(x, z) * (1 - u - v) + b * u + c * v
            : Height(x + 1, z + 1) * (u + v - 1) + b * (1 - v) + c * (1 - u);
    }

    private Bridge? FindBridge()
    {
        foreach (bool east in new[] { true, false })
            for (int j = 4; j <= Segments - 4; j++)
            {
                float H(int i) => east ? Height(i, j) : Height(j, i);
                for (int i = 4; i < Segments - 4; i++)
                {
                    if (H(i) > -1.2f) continue;
                    int a = i, b = i;
                    while (a > 3 && H(a) < 1.65f) a--;
                    while (b < Segments - 3 && H(b) < 1.65f) b++;
                    i = b;
                    if (b - a is < 6 or > 24 || Min(H(a), H(b)) < 1.65f || Abs(H(a) - H(b)) > .34f) continue;
                    float mid = (a + b) * .5f;
                    return new(Origin + Step * new Vector2(east ? mid : j, east ? j : mid),
                        Max(H(a), H(b)) + .1f, east, (b - a) * Step / 2);
                }
            }
        return null;
    }
}

internal static class Coordinates
{
    public static Vector3 At(this Vector2 p, float y) => new(p.X, y, p.Y);
    public static Vector2 Horizontal(this Vector3 p) => new(p.X, p.Z);
    public static Vector2 Forward(float yaw) => new(-Sin(yaw), -Cos(yaw));
    public static float Ease(float a, float b, float value)
    {
        float t = Math.Clamp((value - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }
}

internal sealed class World
{
    public readonly Terrain Terrain;
    public readonly Vector2 Start;
    public readonly float StartYaw;
    public readonly Dictionary<(int X, int Z), Tile> Tiles = [];
    public (int X, int Z) Center { get; private set; }
    public IEnumerable<Prop> Props => Tiles.Values.SelectMany(tile => tile.Props);

    public World(int seed)
    {
        Terrain = new(seed);
        (Start, StartYaw) = Terrain.Spawn();
        Stream(Start);
    }

    private static (int X, int Z) Key(Vector2 p) => ((int)Floor(p.X / Tile.Size), (int)Floor(p.Y / Tile.Size));
    public Tile? TileAt(Vector2 p) => Tiles.GetValueOrDefault(Key(p));
    public float Ground(Vector2 p) => TileAt(p)?.Ground(p) ?? (float)Terrain.Height(p.X, p.Y);
    public float FloorAt(Vector2 p) => TileAt(p)?.Crossing is { } b && b.Contains(p) ? b.Level : Ground(p);

    public void Stream(Vector2 player)
    {
        var center = Key(player);
        if (center == Center && Tiles.Count > 0) return;
        Center = center;
        foreach (var key in Tiles.Keys.ToArray())
            if (Abs(key.X - center.X) > 3 || Abs(key.Z - center.Z) > 3) Tiles.Remove(key);
        for (int x = center.X - 3; x <= center.X + 3; x++)
            for (int z = center.Z - 3; z <= center.Z + 3; z++)
                if (!Tiles.ContainsKey((x, z))) Tiles.Add((x, z), new Tile(Terrain, x, z, Start));
    }
}
