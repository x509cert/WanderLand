using System.Numerics;
using Raylib_cs;
using Wanderland;
using static Raylib_cs.Raylib;
using static Raylib_cs.KeyboardKey;
using static Raylib_cs.GamepadButton;

bool smoke = args.Contains("--smoke");
int seedIndex = Array.IndexOf(args, "--seed");
int seed = seedIndex >= 0 ? int.Parse(args[seedIndex + 1]) : Random.Shared.Next(1_000_000_000);
string output = smoke ? Directory.CreateTempSubdirectory("Wanderland-").FullName : Environment.CurrentDirectory;
if (smoke) Console.WriteLine($"Captures: {output}");
Directory.SetCurrentDirectory(AppContext.BaseDirectory);
SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.HighDpiWindow | ConfigFlags.Msaa4xHint |
    (smoke ? ConfigFlags.HiddenWindow : ConfigFlags.VSyncHint));
InitWindow(1440, 900, "Wanderland");
if (!IsWindowReady()) throw new InvalidOperationException("Wanderland requires an OpenGL 3.3 display.");
SetWindowMinSize(900, 600);
SetExitKey(Null);
try
{
    using var renderer = new Renderer();
    using var hud = new TrailHud();
    using var audio = new TrailAudio();
    var book = smoke ? new FieldBook() : FieldBook.Load();
    Game game = book.Begin(seed);
    var controller = new TrailPad();
    if (!audio.SetLevel(book.Volume)) game.Message("No audio device available. Retry in Trail kit.");
    int frame = 0;
    while (!WindowShouldClose())
    {
        float dt = smoke ? 1f / 60 : Math.Clamp(GetFrameTime(), 0, .05f);
        PadFrame pad = smoke ? default : controller.Poll(game);
        bool playing = game.Panel == Panel.None;
        if (hud.Quit) break;
        if (IsKeyPressed(Escape) || pad.Pressed(RightFaceRight) && (!playing || game.Binoculars))
        {
            if (game.Panel == Panel.Stars && game.Guide is { Choosing: true } picker) picker.Choosing = false;
            else if (game.Panel != Panel.None) game.Panel = Panel.None;
            else if (game.Binoculars) game.Binoculars = false;
            else break;
            pad = default;
        }
        if (IsKeyPressed(F11)) ToggleBorderlessWindowed();
        if (IsKeyPressed(N) || hud.NewWorld)
        {
            book.Remember(game);
            game = book.Begin(Random.Shared.Next(1_000_000_000));
            hud.NewWorld = false;
        }
        if (IsKeyPressed(M) || pad.Pressed(MiddleLeft)) Toggle(Panel.Map);
        if (IsKeyPressed(K) || pad.Pressed(MiddleRight)) Toggle(Panel.Kit);
        if (IsKeyPressed(C)) Toggle(Panel.Hiker);
        if (IsKeyPressed(Y)) Toggle(Panel.Sky);
        if (IsKeyPressed(Z))
        {
            if (game.Panel == Panel.Stars) game.Panel = Panel.None;
            else if (game.Panel is Panel.None or Panel.Kit or Panel.Sky) game.Stargaze();
        }
        void Toggle(Panel panel) => game.Panel = game.Panel == panel ? Panel.None : panel;
        if (playing && game.Panel == Panel.None)
        {
            pad.Orbit(game, dt);
            if (game.Camping == null)
            {
                if (IsKeyPressed(Q) || pad.Pressed(LeftThumb)) game.Auto = !game.Auto;
                if (IsKeyPressed(F) || pad.Pressed(LeftFaceUp)) game.Light = !game.Light;
                if (IsKeyPressed(B) || pad.Pressed(LeftTrigger1)) game.Binoculars = !game.Binoculars;
                if (IsKeyPressed(E) || pad.Pressed(RightFaceLeft)) game.Enter();
                else if (IsKeyPressed(T) || pad.Pressed(LeftFaceLeft)) game.Camp(true);
                else if (IsKeyPressed(G) || pad.Pressed(LeftFaceRight)) game.Camp(false);
                else if ((IsKeyPressed(X) || pad.Pressed(RightFaceRight)) && game.Grounded && !game.Swimming) game.Sitting = !game.Sitting;
                else if (IsKeyPressed(V) || pad.Pressed(LeftFaceDown)) game.ToggleBoat();
            }
            if (IsMouseButtonDown(MouseButton.Right) || IsMouseButtonDown(MouseButton.Left))
            {
                Vector2 delta = GetMouseDelta() * (game.Binoculars ? .0015f : .005f);
                game.Yaw -= delta.X;
                game.Pitch = Math.Clamp(game.Pitch + delta.Y, -1.45f, 1.35f);
            }
            game.Distance = Math.Clamp(game.Distance - GetMouseWheelMove(), 2.5f, 16);
        }
        Vector2 input = new(Axis(D, Right) - Axis(A, Left), Axis(W, Up) - Axis(S, Down));
        if (playing && input == default) input = pad.Move;
        static int Axis(KeyboardKey a, KeyboardKey b) => IsKeyDown(a) || IsKeyDown(b) ? 1 : 0;
        if (game.Panel == Panel.Stars && game.Guide is { Choosing: false } guide)
        {
            var pan = new Vector2(input.X, -input.Y) + pad.Look * (.32f + .68f * pad.Look.Length());
            guide.Pan(pan * (dt * .72f));
            if (IsMouseButtonDown(MouseButton.Right) || IsMouseButtonDown(MouseButton.Left))
                guide.Pan(GetMouseDelta() * .0016f);
            if (IsKeyPressed(R) || pad.Pressed(RightFaceDown)) guide.Center();
            if (IsKeyPressed(PageUp) || pad.Pressed(LeftTrigger1)) guide.Change(-1);
            if (IsKeyPressed(PageDown) || IsKeyPressed(Space) || pad.Pressed(RightTrigger1)) guide.Change(1);
            if (IsKeyPressed(Tab) || pad.Pressed(LeftFaceRight)) guide.Inspect(1);
            if (pad.Pressed(LeftFaceLeft)) guide.Inspect(-1);
        }
        if (smoke && frame >= 68)
        {
            if (frame == 68)
            {
                game = new(12345) { Hour = 14, Flow = false };
                game.World.Stream(Vector2.Zero);
            }
            Vector2 center = frame == 68 ? new(159.75f, 118.5f) : new(-25.5f, -15.75f);
            var bridge = game.World.TileAt(center)?.Crossing ?? throw new InvalidOperationException("Missing bridge.");
            game.Point = bridge.Point + (bridge.East ? Vector2.UnitX : -Vector2.UnitY) * 3;
            game.Height = game.World.FloorAt(game.Point);
            game.Facing = bridge.East ? -MathF.PI / 2 : MathF.PI;
            game.Yaw = frame == 68 ? MathF.PI / 2 + .07f : 1.15f;
            game.Distance = frame == 68 ? 3.8f : 8.5f;
            game.Pitch = frame == 68 ? .51f : .09f;
        }
        else if (smoke && frame >= 66)
        {
            if (frame == 66)
            {
                game = new(12345) { Point = new(7, -88), Height = -1.2f, Hour = 12, Flow = false, Yaw = 0, Facing = MathF.PI };
                game.World.Stream(game.Point);
                game.SelectPet(2);
            }
            for (int i = 0; i < (frame == 66 ? 110 : 10); i++)
            {
                game.Yaw = 0;
                game.Update(dt, Vector2.UnitY, false, false);
            }
            if (game.DogSwim < 1) throw new InvalidOperationException("Dog did not enter deep water.");
            game.Yaw = frame == 66 ? .25f : -2.46f;
            game.Pitch = frame == 66 ? 1.16f : .31f;
            game.Distance = 3.2f;
        }
        else if (smoke && frame >= 64)
        {
            // This ridge is nearly 500 m away, across the lake from the starting point.
            if (frame == 64)
                game = new(98582100) { Hour = 15, Flow = false, Yaw = 1.466f, Pitch = -.075f };
            if (frame == 65) game.Binoculars = true;
        }
        else if (smoke && frame >= 62)
        {
            if (frame == 62)
            {
                game = new(12345) { Hour = 18, Flow = false, Yaw = -1.12f, Pitch = .42f, Distance = 3.6f };
                var ring = game.World.Props.First(p => p.Model == "fire0" && p.Position.Y > 1);
                game.Point = ring.Point - Vector2.UnitY * 1.6f;
                game.Height = game.World.Ground(game.Point);
            }
            game.Camp(false);
            if (!game.UsingFireRing || game.Camping == null) throw new InvalidOperationException($"Fire ring: {game.Notice}");
            for (int i = 0; i < 300 && game.Camping != null; i++) game.Update(dt, default, false, false);
            if (game.Camping != null || game.Fire.HasValue != (frame == 62)) throw new InvalidOperationException("Fire ring did not toggle.");
        }
        else if (smoke && frame >= 48)
        {
            if (frame == 48)
            {
                game = new(12345) { Point = new(7, -88), Height = -1.2f, Hour = 12, Flow = false, Yaw = 0, Facing = MathF.PI };
                game.World.Stream(game.Point);
            }
            int ticks = frame == 48 ? 98 : 12;
            for (int i = 0; i < ticks; i++)
            {
                game.Point = new(7, -88);
                game.Yaw = 0;
                game.Update(dt, Vector2.UnitY, false, false);
            }
            if (!game.Swimming) throw new InvalidOperationException("Swim capture requires deep water.");
            game.Yaw = frame < 55 ? .45f : MathF.PI * .5f;
            game.Pitch = frame < 55 ? 1.23f : .29f;
            game.Distance = 2.65f;
        }
        else if (smoke && frame >= 44)
        {
            if (frame == 44)
            {
                game = new(seed) { Hour = 0, Flow = false };
                game.Stargaze();
            }
            if (frame == 45) game.Guide!.Change(10);
            if (frame == 46) game.Guide!.Choosing = true;
            if (frame == 47) game.Panel = Panel.Settings;
        }
        else if (smoke && frame >= 34)
        {
            (string model, float range, float aim, float speed, float phase) = frame switch
            {
                34 => ("deer", 10f, 1f, .7f, .15f),
                35 => ("deer", 10f, 1f, 6f, .72f),
                36 => ("fox", 5f, .43f, .8f, .33f),
                37 => ("goat", 7f, .73f, 0f, 0f),
                38 => ("rabbit", 3.3f, .38f, 3f, .74f),
                39 => ("collie", 4.7f, .4f, 3f, .28f),
                40 => ("tabby", 2.6f, .23f, 0f, 0f),
                42 => ("kid", 5f, .46f, .7f, .24f),
                43 => ("babyGoat", 3f, .25f, .8f, .72f),
                _ => ("husky", 4.7f, .44f, 6f, .52f)
            };
            var point = game.World.Start + new Vector2(27, 12);
            game.Point = point - Coordinates.Forward(game.Yaw) * range;
            game.Height = game.World.FloorAt(game.Point);
            game.Pitch = MathF.Atan2(game.Height + 1.26f - game.World.Ground(point) - aim, range);
            game.Hour = 10;
            game.Time = frame * .27f;
            game.Binoculars = true;
            game.Animals.Clear();
            game.Animals.Add(new(model, point, 2.12f) { Speed = speed, Phase = phase });
        }
        else if (smoke && frame is >= 27 and <= 29)
        {
            game.Hour = frame == 29 ? 12 : 0;
            game.Yaw = game.World.StartYaw + (frame == 29 ? -1.3f : 1.24f);
            game.Distance = 2.5f;
            game.Pitch = frame == 29 ? .84f : .48f;
            game.Update(.15f, Vector2.Zero, false, false);
        }
        else if (smoke && frame >= 17)
        {
            if (frame is 17 or 24)
            {
                game = new(12345) { Hour = frame == 17 ? 12 : 18, Flow = false };
                if (frame == 17) game.Point += new Vector2(27, 9);
                game.Height = game.World.FloorAt(game.Point);
            }
            if (frame == 30) { game.Hour = 18; game.Yaw = game.World.StartYaw; game.Pitch = .18f; game.Distance = 5.2f; }
            if (frame is 17 or 21 or 24 or 30) game.Camp(frame < 24);
            float target = frame switch
            {
                17 => .15f,
                18 => .38f,
                19 => .65f,
                21 => .43f,
                22 => .75f,
                24 => .44f,
                25 => .75f,
                30 => .28f,
                31 => .47f,
                32 => .71f,
                _ => 1
            };
            var action = game.Camping ?? throw new InvalidOperationException($"Camp capture {frame}: {game.Notice}");
            for (int i = 0; i < 360 && action.Progress < target; i++) game.Update(dt, Vector2.Zero, false, false);
            if (action.Progress < target) throw new InvalidOperationException($"Camp capture {frame} stalled.");
        }
        else if (smoke && frame >= 9)
        {
            game.Speed = frame < 13 ? Game.WalkSpeed : 7.5f;
            game.Phase = (frame - 9) % 4 * MathF.PI / 4;
            game.Time += .12f;
        }
        else game.Update(dt, input, IsKeyDown(LeftShift) || IsKeyDown(RightShift) || pad.Run,
            IsKeyPressed(Space) || playing && pad.Pressed(RightFaceDown));
        audio.Update(game, dt);
        BeginDrawing();
        ClearBackground(Color.SkyBlue);
        renderer.Draw(game);
        if (smoke) { hud.Draw(game, renderer.Camera, audio, controller, pad, dt); Rlgl.DrawRenderBatchActive(); }
        if (smoke || IsKeyPressed(P) || playing && pad.Pressed(RightFaceUp))
        {
            string path = Path.Combine(output, smoke ? $"frame{frame}.png" : $"Wanderland-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
            Image image = LoadImageFromScreen();
            bool saved = ExportImage(image, path);
            UnloadImage(image);
            if (!smoke) game.Message(saved ? $"Saved {Path.GetFileName(path)}" : $"Could not save {path}");
            if (smoke && !saved) throw new IOException(path);
        }
        if (!smoke) hud.Draw(game, renderer.Camera, audio, controller, pad, dt);
        EndDrawing();
        if (smoke)
        {
            if (++frame == 1) game.Panel = Panel.Hiker;
            if (frame == 2) { game.Panel = Panel.None; game.Snow = 1; game.Hour = 18; game.Build = 1; }
            if (frame == 3) { game.Panel = Panel.Map; game.StartHunt("Camps"); }
            if (frame == 4)
            {
                game = new(98582100) { Hour = 12, Build = 1, Hat = 3, Coat = 1, Panel = Panel.Hiker };
                game.SelectPet(1);
            }
            if (frame == 5) { game.Panel = Panel.None; game.Hour = 0; game.Light = true; game.StartHunt("Owl"); }
            if (frame == 6)
            {
                game = new(seed) { Hour = 0, Flow = false, Pitch = 0 };
            }
            if (frame == 7) { game.Light = true; game.Yaw += MathF.PI / 2; game.Distance = 2.5f; }
            if (frame == 8) { game.Time = 23; game.Hour = 12; game.Yaw += MathF.PI / 3; game.Pitch = .12f; }
            if (frame == 9) { game.Yaw = game.World.StartYaw + MathF.PI / 2; game.Distance = 3.2f; }
            if (frame == 13) game.Light = false;
            if (frame == 70) break;
        }
    }
    if (!smoke)
    {
        book.Remember(game);
        book.Volume = audio.Level;
        book.Save();
    }
}
finally { CloseWindow(); }
