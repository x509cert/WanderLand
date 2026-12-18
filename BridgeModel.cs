using System.Numerics;
using Raylib_cs;
using static System.MathF;
using static System.Numerics.Vector3;

namespace Wanderland;

internal sealed class BridgeModel
{
    internal readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector2 UV, Color Tint);
    public readonly List<Vertex> Vertices = [];
    public readonly List<ushort> Indices = [];
    private Sequence random;

    public BridgeModel(Bridge bridge, Tile tile)
    {
        Vector3 origin = bridge.Point.At(bridge.Level);
        Vector3 along = bridge.East ? UnitX : UnitZ;
        Vector3 across = Cross(UnitY, along);
        float span = 2 * bridge.Half;
        int boards = (int)Round(span / .27f);
        float pitch = span / boards;
        random = new Sequence((uint)((int)(bridge.Point.X * 4) ^ ((int)(bridge.Point.Y * 4) << 16)));

        for (int i = 0; i < boards; i++)
        {
            Vector3 top = origin + along * ((i + .5f) * pitch - bridge.Half);
            Timber(top - UnitY * .065f, across, UnitY, 2.65f, pitch - .014f, .13f);
            for (int side = -1; side <= 1; side += 2)
                Bolt(top + across * (side * .94f), UnitY, across);
        }

        int bays = (int)Ceiling(span / 2.45f);
        float spacing = (span - .2f) / bays;
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 sill = origin + across * (side * .94f);
            Vector3 rail = origin + across * (side * 1.22f);
            Timber(sill - UnitY * .31f, along, UnitY, span, .24f, .36f);
            for (int i = 0; i <= bays; i++)
            {
                Vector3 offset = along * ((i - bays * .5f) * spacing);
                Vector3 post = rail + offset;
                Timber(post + UnitY * .44f, UnitY, along, 1.36f, .17f, .17f);
                for (int row = 0; row < 2; row++)
                {
                    Vector3 joint = post + UnitY * (.45f + row * .51f);
                    Bolt(joint - across * (side * .085f), -side * across, along);
                    if (i < bays)
                        Timber(joint + along * (spacing * .5f), along, UnitY, spacing - .17f, .12f, .115f);
                }

                if (i % 3 != 0 && i != bays) continue;
                Vector3 pier = sill + offset;
                float depth = bridge.Level - tile.Ground(pier.Horizontal()) + .5f;
                if (depth <= .49f) continue;
                Timber(pier - UnitY * ((depth + .49f) / 2), UnitY, along, depth - .49f, .32f, .32f);
                if (depth < 1.8f) continue;
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    if (i + dir < 0 || i + dir > bays) continue;
                    Vector3 brace = along * (dir * 1.45f) + UnitY * 1.25f;
                    Timber(pier - UnitY * 1.6f + brace / 2, Normalize(brace), across, brace.Length(), .16f, .16f);
                }
            }
        }
    }

    private void Timber(Vector3 center, Vector3 axis, Vector3 up, float length, float width, float height)
    {
        Vector3 right = Cross(up, axis);
        float x = width / 2, y = height / 2;
        const float bevel = .009f;
        ReadOnlySpan<Vector2> rim = [
            new(x, -y + bevel), new(x, y - bevel), new(x - bevel, y), new(-x + bevel, y),
            new(-x, y - bevel), new(-x, -y + bevel), new(-x + bevel, -y), new(x - bevel, -y)
        ];
        Vector3 Point(Vector2 p) => center + right * p.X + up * p.Y;
        Vector3 half = axis * (length / 2);
        // Cell 8 contains 16 vertical boards. Keep each face inside a single strip.
        float u = ((int)(random.Next() * 14) + 1.5f) / 64;
        float v0 = random.Range(.506f, .56f), v1 = random.Range(.69f, .744f);
        if (random.Next() < .5) (v0, v1) = (v1, v0);
        for (int i = 0; i < rim.Length; i++)
        {
            Vector2 a = rim[i], b = rim[(i + 1) % rim.Length];
            Vector3 normal = Normalize(right * (b.Y - a.Y) - up * (b.X - a.X));
            float du = (i & 1) == 0 ? .0067f : .0004f;
            int start = Vertices.Count;
            Vertices.Add(new(Point(a) - half, normal, new(u - du, v0), Color.White));
            Vertices.Add(new(Point(b) - half, normal, new(u + du, v0), Color.White));
            Vertices.Add(new(Point(b) + half, normal, new(u + du, v1), Color.White));
            Vertices.Add(new(Point(a) + half, normal, new(u - du, v1), Color.White));
            Fan(start);
        }

        // Sample the growth rings in cell 9 on the sawn ends.
        var rings = Matrix3x2.CreateRotation(random.Range(0, MathF.Tau)) * Matrix3x2.CreateScale(.072f / Max(x, y))
            * Matrix3x2.CreateTranslation(.375f, .625f);
        for (int end = -1; end <= 1; end += 2)
        {
            int start = Vertices.Count;
            foreach (var p in rim)
                Vertices.Add(new(Point(p) + half * end, axis * end, Vector2.Transform(p, rings),
                    new Color(163, 151, 140, 255)));
            Fan(start, end < 0);
        }
    }

    private void Bolt(Vector3 center, Vector3 normal, Vector3 right)
    {
        int start = Vertices.Count;
        Vector3 up = Cross(normal, right);
        for (int i = 0; i < 6; i++)
        {
            var (sin, cos) = SinCos(i * MathF.Tau / 6);
            Vector3 radial = right * cos + up * sin;
            Vertices.Add(new(center + normal * .003f + radial * .019f, normal + radial * .4f,
                new(.875f, .875f), new Color(54, 51, 47, 255)));
        }
        Fan(start);
    }

    private void Fan(int start, bool reverse = false)
    {
        for (int i = start + 2; i < Vertices.Count; i++)
        {
            Indices.Add(checked((ushort)start));
            Indices.Add(checked((ushort)(reverse ? i : i - 1)));
            Indices.Add(checked((ushort)(reverse ? i - 1 : i)));
        }
    }
}
