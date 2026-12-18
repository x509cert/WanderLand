using System.Numerics;
using System.Text.Json;

namespace Wanderland;

internal sealed record Star(float X, float Y, float Magnitude, string Name, string Type,
    float Distance, float Light, string? Fact);

internal sealed record Chart(string Name, float Heading, float Altitude, int[][] Edges, Star[] Stars)
{
    public Vector3 Direction(int index)
    {
        var star = Stars[index];
        return Vector3.Transform(new Vector3(star.X, star.Y, -1),
            Matrix4x4.CreateFromYawPitchRoll(Heading, Altitude, 0));
    }
}

internal sealed class StarGuide
{
    private sealed record Catalog(Chart[] Charts);
    public static readonly Chart[] Charts = (JsonSerializer.Deserialize<Catalog>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "Stars.json")))
        ?? throw new InvalidDataException("Missing star catalog.")).Charts;
    public int Index { get; private set; }
    public bool Choosing { get; set; }
    public Chart Chart => Charts[Index];
    public int Traced { get; private set; }
    public int Inspected { get; set; }
    public float Yaw { get; private set; }
    public float Pitch { get; private set; }
    public Vector3 Look => (Coordinates.Forward(Yaw) * MathF.Cos(Pitch)).At(-MathF.Sin(Pitch));

    public StarGuide() => Center();

    public void Change(int step)
    {
        Index = (Index + step + Charts.Length) % Charts.Length;
        Traced = Inspected = 0;
        Center();
    }

    public void Center()
    {
        Choosing = false;
        Yaw = Chart.Heading;
        Pitch = -Chart.Altitude;
    }

    public void Inspect(int step) => Inspected = (Inspected + step + Chart.Stars.Length) % Chart.Stars.Length;

    public void Pan(Vector2 delta)
    {
        Yaw -= delta.X;
        Pitch = Math.Clamp(Pitch + delta.Y, -1.555f, -.04f);
    }

    public void Trace(Game game, int screenHeight)
    {
        if (Choosing || game.Panel != Panel.Stars || !game.DarkSky || Traced == Chart.Stars.Length || game.Weather == Weather.Storm) return;
        float tolerance = MathF.Atan(32 * MathF.Tan(MathF.PI * 55 / 360) / screenHeight);
        if (Vector3.Dot(Vector3.Normalize(Chart.Direction(Traced)), Look) < MathF.Cos(tolerance)) return;
        Inspected = Traced++;
        if (Traced == Chart.Stars.Length) game.Journal.Add(Chart.Name);
    }
}
