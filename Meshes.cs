using System.IO.Compression;
using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace Wanderland;

internal readonly record struct Part(Mesh Mesh, Vector3 Pivot);

internal static unsafe class Meshes
{
    private static Mesh Allocate(int count, int triangles)
    {
        if (count is <= 0 or > 65535 || triangles is <= 0 or > 200000)
            throw new InvalidDataException("Invalid mesh dimensions.");
        Mesh mesh = new() { VertexCount = count, TriangleCount = triangles };
        mesh.AllocVertices();
        mesh.AllocNormals();
        mesh.AllocColors();
        mesh.AllocTexCoords();
        mesh.AllocIndices();
        return mesh;
    }

    public static Dictionary<string, Part> Load(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        Dictionary<string, Part> parts = [];
        foreach (var entry in archive.Entries)
        {
            using var reader = new BinaryReader(new BufferedStream(entry.Open()));
            Vector3 pivot = new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            int count = reader.ReadInt32(), indices = reader.ReadInt32();
            if (entry.Length != 20L + 23L * count + 2L * indices || indices % 3 != 0)
                throw new InvalidDataException($"Invalid mesh: {entry.Name}");
            Mesh mesh = Allocate(count, indices / 3);
            for (int i = 0; i < count; i++)
            {
                for (int j = 0; j < 3; j++) mesh.Vertices[3 * i + j] = reader.ReadSingle();
                for (int j = 0; j < 3; j++) mesh.Normals[3 * i + j] = reader.ReadSByte() / 127f;
                for (int j = 0; j < 2; j++) mesh.TexCoords[2 * i + j] = reader.ReadUInt16() / 65535f;
                for (int j = 0; j < 4; j++) mesh.Colors[4 * i + j] = reader.ReadByte();
            }
            for (int i = 0; i < indices; i++)
            {
                ushort index = reader.ReadUInt16();
                if (index >= count) throw new InvalidDataException($"Invalid index: {entry.Name}");
                mesh.Indices[i] = index;
            }
            UploadMesh(ref mesh, false);
            parts.Add(entry.Name, new(mesh, pivot));
        }
        return parts;
    }

    public static Mesh Footbridge(Bridge bridge, Tile tile)
    {
        var model = new BridgeModel(bridge, tile);
        Mesh mesh = Allocate(model.Vertices.Count, model.Indices.Count / 3);
        for (int i = 0; i < model.Vertices.Count; i++)
        {
            var vertex = model.Vertices[i];
            ((Vector3*)mesh.Vertices)[i] = vertex.Position;
            ((Vector3*)mesh.Normals)[i] = vertex.Normal;
            ((Vector2*)mesh.TexCoords)[i] = vertex.UV;
            ((Color*)mesh.Colors)[i] = vertex.Tint;
        }
        model.Indices.CopyTo(new Span<ushort>(mesh.Indices, model.Indices.Count));
        UploadMesh(ref mesh, false);
        return mesh;
    }

    // View-aligned slices let the depth buffer cut the flame volume around logs and hands.
    public static Mesh FlameVolume()
    {
        const int slices = 48;
        Mesh mesh = Allocate(4 * slices, 2 * slices);
        ReadOnlySpan<int> corners = [0, 1, 2, 2, 1, 3];
        for (int i = 0; i < slices; i++)
        {
            float z = ((i + .5f) / slices - .5f) * 1.6f;
            float r = MathF.Sqrt(.64f - z * z);
            for (int j = 0; j < 4; j++)
            {
                int index = i * 4 + j;
                ((Vector3*)mesh.Vertices)[index] = new((j & 1) == 0 ? -r : r, j < 2 ? -r : r, z);
                ((Vector3*)mesh.Normals)[index] = Vector3.UnitZ;
                ((Vector2*)mesh.TexCoords)[index] = new(1.6f / slices, 0);
                ((Color*)mesh.Colors)[index] = Color.White;
            }
            for (int j = 0; j < 6; j++) mesh.Indices[i * 6 + j] = (ushort)(4 * i + corners[j]);
        }
        UploadMesh(ref mesh, false);
        return mesh;
    }

    public const int PatchSize = Tile.Size * 3;

    public static Mesh Landscape(Terrain terrain, int patchX, int patchZ)
    {
        // Align with walking and collision samples. The extra row on every
        // side gives neighbouring patches identical normals at their seams.
        const int n = PatchSize / Tile.Size * Tile.Segments;
        const float step = Tile.Step;
        var origin = new Vector2(patchX, patchZ) * PatchSize;
        float[,] heights = new float[n + 3, n + 3];
        Parallel.For(-1, n + 2, z =>
        {
            for (int x = -1; x <= n + 1; x++)
                heights[x + 1, z + 1] = (float)terrain.Height(origin.X + x * step, origin.Y + z * step);
        });
        return Grid(origin, n, step, (x, z) => heights[x + 1, z + 1]);
    }

    private static Mesh Grid(Vector2 origin, int segments, float step, Func<int, int, float> height)
    {
        int row = segments + 1;
        Mesh mesh = Allocate(row * row, segments * segments * 2);
        int index = 0;
        for (int z = 0; z < row; z++)
        {
            for (int x = 0; x < row; x++)
            {
                int i = z * row + x;
                var p = origin + new Vector2(x, z) * step;
                ((Vector3*)mesh.Vertices)[i] = p.At(height(x, z));
                ((Vector3*)mesh.Normals)[i] = Vector3.Normalize(new Vector3(
                    height(x - 1, z) - height(x + 1, z), 2 * step, height(x, z - 1) - height(x, z + 1)));
                ((Vector2*)mesh.TexCoords)[i] = p;
                ((Color*)mesh.Colors)[i] = Color.White;
                if (x == segments || z == segments) continue;
                mesh.Indices[index++] = (ushort)i;
                mesh.Indices[index++] = (ushort)(i + row);
                mesh.Indices[index++] = (ushort)(i + 1);
                mesh.Indices[index++] = (ushort)(i + 1);
                mesh.Indices[index++] = (ushort)(i + row);
                mesh.Indices[index++] = (ushort)(i + row + 1);
            }
        }
        UploadMesh(ref mesh, false);
        return mesh;
    }
}
