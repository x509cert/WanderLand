using Raylib_cs;
using static Raylib_cs.Raylib;

namespace Wanderland;

internal sealed class TrailAudio : IDisposable
{
    public int Level { get; private set; }
    private const int Frames = 4096;
    private readonly Ambience ambience = new();
    private readonly float[] samples = new float[Frames * 2];
    private AudioStream stream;
    private Music creek;
    private readonly Dictionary<string, Sound> sounds = [];
    private int step, campBeat;
    private float call = 4, water, gain;
    private bool grounded = true, ready;
    private CampAction? camping;
    private Game? previous;

    public bool SetLevel(int level)
    {
        if (!ready && level > 0)
        {
            if (!IsAudioDeviceReady()) InitAudioDevice();
            if (!IsAudioDeviceReady()) return false;
            SetAudioStreamBufferSizeDefault(Frames);
            stream = LoadAudioStream(Ambience.Rate, 32, 2);
            if (!IsAudioStreamValid(stream)) throw new InvalidOperationException("Cannot start the ambient audio stream.");
            creek = LoadMusicStream("Assets/stream.wav");
            if (!IsMusicValid(creek)) throw new InvalidDataException("Cannot load Assets/stream.wav.");
            creek.Looping = true;
            SetMasterVolume(0);
            SetMusicVolume(creek, 0);
            PlayAudioStream(stream);
            PlayMusicStream(creek);
            ready = true;
        }
        Level = level;
        if (ready && level == 0) SetMasterVolume(gain = 0);
        return true;
    }

    private void Play(string name, float volume, float pan = .5f, float pitch = 1)
    {
        if (!sounds.TryGetValue(name, out var sound))
        {
            string extension = name.StartsWith("tap") ? "wav" : "mp3";
            sound = LoadSound($"Assets/{name}.{extension}");
            if (!IsSoundValid(sound)) throw new InvalidDataException($"Cannot load recording: {name}");
            sounds.Add(name, sound);
        }
        SetSoundVolume(sound, volume);
        SetSoundPan(sound, pan);
        SetSoundPitch(sound, pitch * (.96f + Random.Shared.NextSingle() * .08f));
        PlaySound(sound);
    }

    public void Update(Game game, float dt)
    {
        if (!ready || Level == 0) return;
        float target = IsWindowFocused() ? Level * .1f * (game.Panel == Panel.None ? 1 : .52f) : 0;
        gain = float.Lerp(gain, target, 1 - MathF.Exp(-9 * dt));
        SetMasterVolume(gain);
        for (int i = 0; i < 2 && IsAudioStreamProcessed(stream); i++)
        {
            ambience.Fill(game, samples);
            UpdateAudioStream<float>(stream, samples, Frames);
        }
        float ground = game.World.Ground(game.Point);
        water = float.Lerp(water, game.Frozen ? 0 : .26f * (1 - Coordinates.Ease(.15f, 3.8f, ground)),
            1 - MathF.Exp(-2.8f * dt));
        SetMusicVolume(creek, water);
        UpdateMusicStream(creek);
        if (game.Panel != Panel.None) return;
        int next = game.Swimming ? (game.Stroke.Phase is >= .18f and < .61f ? 1 : 0) : (int)(game.Phase / MathF.PI);
        if (previous != game)
        {
            previous = game;
            step = next;
            grounded = game.Grounded;
        }
        bool landing = !grounded && game.Grounded;
        if (landing || next != step && game.Grounded && game.Speed > .2f)
        {
            string surface = game.Canoe || game.Swimming ? "water" :
                game.World.TileAt(game.Point)?.Crossing is { } b && b.Contains(game.Point) ? "wood" :
                game.Frozen ? ground < 0 ? "ice" : "snow" : ground < 0 ? "water" : ground < 1 ? "sand" :
                ground > 30 ? "stone" : game.World.Terrain.Forest(game.Point.X, game.Point.Y) > .55 ? "leaves" : "grass";
            bool left = next % 2 == 0;
            Play(surface + (left ? "L" : "R"), landing ? .87f : .39f + .24f * game.RunBlend,
                left ? .57f : .43f, landing ? .81f : .94f + .16f * game.RunBlend);
        }
        step = next;
        grounded = game.Grounded;
        if (camping != game.Camping) { camping = game.Camping; campBeat = 0; }
        if (camping is { } action)
        {
            if (action.IsTent && action.Progress > .17f + campBeat * .32f && campBeat < 3)
                Play(campBeat++ % 2 == 0 ? "leavesL" : "leavesR", .36f, .5f, .73f);
            if (action.Task == CampTask.BuildFire && (int)action.Logs > campBeat)
                Play(campBeat++ % 2 == 0 ? "woodL" : "woodR", .51f, .5f, .87f);
            if (action.Task == CampTask.Douse && action.Pour > .76f && campBeat < 2 && action.Progress > .33f + .19f * campBeat)
                Play(campBeat++ == 0 ? "waterL" : "waterR", .75f);
        }
        if ((call -= dt) <= 0)
        {
            call = Random.Shared.Next(11, 27);
            Play(game.Night ? "owl" : ground < 2 && !game.Frozen ? $"ribbit{Random.Shared.Next(2)}" :
                $"tap{Random.Shared.Next(3)}", .32f, .16f + Random.Shared.NextSingle() * .68f);
        }
    }

    public void Dispose()
    {
        foreach (var sound in sounds.Values) UnloadSound(sound);
        if (IsMusicValid(creek)) UnloadMusicStream(creek);
        if (IsAudioStreamValid(stream)) UnloadAudioStream(stream);
        if (IsAudioDeviceReady()) CloseAudioDevice();
    }
}
