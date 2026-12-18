using System.Numerics;
using static System.MathF;

namespace Wanderland;

// Filter states persist across audio buffers, including weather and camera changes.
internal sealed class Ambience
{
    public const int Rate = 44100;
    private readonly Random random = new(7681);
    private Vector2 low, air, rain, drops, crackle, mixFire;
    private float wind, shower, rumble, thunder;

    public void Fill(Game game, Span<float> stereo)
    {
        float gust = .66f + .17f * Sin(game.Time * .67f) + .14f * Sin(game.Time * 1.39f);
        float breeze = gust * (game.Weather == Weather.Storm ? .54f : game.Weather == Weather.Clear ? .14f : .25f);
        float wet = game.Weather switch { Weather.Storm => 1, Weather.Rain => .64f, _ => 0 };
        float boom = game.Weather == Weather.Storm ? Exp(-1.35f * ((game.Time + 12.3f) % 13)) : 0;
        Vector2 fire = default;
        if (game.FireSite is { } site)
        {
            var offset = site - game.Point;
            float side = Vector2.Dot(offset, new(Cos(game.Yaw), -Sin(game.Yaw))) / Max(1, offset.Length());
            fire = new Vector2(1 - .68f * side, 1 + .68f * side) * (game.FireHeat / (1 + .15f * offset.LengthSquared()));
        }
        for (int i = 0; i < stereo.Length; i += 2)
        {
            wind += (breeze - wind) * .00012f;
            shower += (wet - shower) * .00012f;
            thunder += (boom - thunder) * .00092f;
            mixFire += (fire - mixFire) * .00023f;
            Vector2 white = new(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1);
            low += (white - low) * .011f;
            air += (white - air) * .061f;
            rain += (white - rain) * .43f;
            rumble += (low.X + low.Y - rumble) * .008f;
            drops *= .989f;
            crackle *= .984f;
            float impulse = random.NextSingle();
            if (impulse < .003f) drops += Vector2.Abs(white) * .23f;
            if (impulse > .99945f) crackle += new Vector2(.05f + .37f * white.X * white.X);
            var sample = (low * .89f + air * .23f) * wind + (rain * .108f + white * drops) * shower
                + (air * .16f + (white - air) * crackle) * mixFire + new Vector2(rumble * thunder * 1.86f);
            stereo[i] = Math.Clamp(sample.X, -.91f, .91f);
            stereo[i + 1] = Math.Clamp(sample.Y, -.91f, .91f);
        }
    }
}
