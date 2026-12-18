using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace Wanderland;

internal sealed class TrailHud : IDisposable
{
    private static readonly Color Pine = new(12, 33, 32, 238), Gold = new(255, 209, 115, 255);
    private static readonly Color Ink = new(246, 245, 228, 255), Muted = new(187, 213, 199, 255);
    private readonly Font font;
    private Texture2D map;
    private World? world;
    private Vector2 center;
    private bool snowy;
    private const int MapSize = 336;
    private int x, y;
    private const int Width = 344;
    private readonly List<Vector2> buttons = [];
    private int focus;
    private Panel lastPanel;
    private bool padMode, accept;
    private Vector2 cursor;
    public bool NewWorld { get; set; }
    public bool Quit { get; private set; }

    public TrailHud()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeuib.ttf");
        font = File.Exists(path) ? LoadFontEx(path, 52, null, 0) : GetFontDefault();
        SetTextureFilter(font.Texture, TextureFilter.Bilinear);
    }

    private void Text(string text, float left, float top, float size, Color color, bool centered = false)
    {
        if (centered) left -= MeasureTextEx(font, text, size, .3f).X / 2;
        DrawTextEx(font, text, new(left, top), size, .3f, color);
    }

    private static void Box(Rectangle r, Color color) => DrawRectangleRounded(r, .32f, 10, color);
    private static bool Over(Rectangle r) => CheckCollisionPointRec(GetMousePosition(), r);
    private static bool Click(Rectangle r) => Over(r) && IsMouseButtonPressed(MouseButton.Left);

    private bool Button(string text, Rectangle r, bool active = false)
    {
        bool focused = padMode && focus == buttons.Count;
        buttons.Add(new(r.X + r.Width / 2, r.Y + r.Height / 2));
        if (focused) Box(new(r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6), Ink);
        Box(r, active ? Gold : focused || !padMode && Over(r) ? new Color(58, 97, 85, 255) : new Color(33, 63, 56, 245));
        Text(text, r.X + r.Width / 2, r.Y + r.Height / 2 - 10, 19, active ? Pine : Ink, true);
        return Click(r) || focused && accept;
    }

    internal static int NextFocus(List<Vector2> items, int current, Vector2 direction)
    {
        if (items.Count == 0) return 1;
        current = Math.Clamp(current, 0, items.Count - 1);
        int next = current;
        float best = float.MaxValue;
        for (int i = 0; i < items.Count; i++)
        {
            var delta = items[i] - items[current];
            float forward = Vector2.Dot(direction, delta);
            if (forward <= 0 || direction.X != 0 && delta.Y != 0) continue;
            float score = forward + MathF.Abs(direction.Y * delta.X) * .15f;
            if (score < best) { next = i; best = score; }
        }
        return next;
    }

    private bool Row(string text, bool active = false)
    {
        y += 43;
        return Button(text, new(x, y - 43, Width, 37), active);
    }

    private void Pair(string first, Action left, string second, Action right)
    {
        if (Button(first, new(x, y, 168, 37))) left();
        if (Button(second, new(x + 176, y, 168, 37))) right();
        y += 43;
    }

    private static string Clock(float hour) => $"{(int)hour:00}:{(int)(hour * 60) % 60:00}";

    public void Draw(Game g, Camera3D camera, TrailAudio audio, TrailPad controller, PadFrame pad, float dt)
    {
        int w = GetScreenWidth(), h = GetScreenHeight();
        padMode = controller.Active && g.Panel != Panel.None;
        bool entering = lastPanel != g.Panel;
        if (entering) { focus = 1; cursor = new(.5f); }
        var direction = controller.Navigate(pad, dt);
        if (padMode && !entering && g.Panel != Panel.Stars) focus = NextFocus(buttons, focus, direction);
        accept = !entering && pad.Pressed(GamepadButton.RightFaceDown);
        lastPanel = g.Panel;
        buttons.Clear();
        if (g.Panel == Panel.Stars && g.Guide is { } guide)
        {
            if (guide.Choosing)
            {
                if (focus < 0) focus = guide.Index;
                else if (padMode) focus = NextFocus(buttons, focus, direction);
                Box(new(w / 2 - 320, h / 2 - 207, 640, 414), Pine);
                Text("Night sky", w / 2 - 290, h / 2 - 185, 24, Gold);
                Text("Zodiac", w / 2 - 290, h / 2 - 51, 24, Gold);
                for (int i = 0; i < StarGuide.Charts.Length; i++)
                {
                    var chart = StarGuide.Charts[i];
                    int top = h / 2 - 148 + i / 3 * 47 + (i >= 6 ? 40 : 0);
                    if (Button(chart.Name, new(w / 2 - 290 + i % 3 * 196, top, 188, 40), guide.Index == i))
                        guide.Change(i - guide.Index);
                }
                if (Button(padMode ? "B   Back" : "Back", new(w / 2 + 190, h / 2 - 192, 100, 36))) guide.Choosing = false;
                return;
            }
            focus = -1;
            DrawStars(g, guide, camera, pad, w, h);
            return;
        }
        if (g.Panel == Panel.None)
        {
            foreach (var target in g.Targets) Marker(target, Gold);
            if (g.HerdLocation is { } goat) Marker(goat, Gold);
            if (g.Waypoint is { } pin) Marker(pin, Color.SkyBlue);
            void Marker(Vector2 p, Color color)
            {
                Vector3 spot = p.At(g.World.FloorAt(p) + 2.2f);
                if (Vector3.Dot(camera.Target - camera.Position, spot - camera.Position) <= 0) return;
                Vector2 screen = GetWorldToScreen(spot, camera);
                DrawCircleV(screen, 9, Pine);
                DrawCircleV(screen, 6, color);
                Text(g.Range(Vector2.Distance(p, g.Point)), screen.X, screen.Y - 30, 19, color, true);
            }
            if (g.Binoculars)
            {
                DrawRing(new(w / 2, h / 2), h * .4f, w + h, 0, 360, 96, Pine);
                Text(controller.Active ? "B   Return to trail     Y   Photo" : "B   Return to trail", w / 2, h - 46, 21, Ink, true);
                return;
            }
            Box(new(18, 18, 168, 204), Pine);
            Rectangle mini = new(26, 26, 152, 152);
            Map(g, mini);
            Text($"N      {Clock(g.Hour)}      {g.Weather}", 102, 186, 17, Ink, true);
            if (Click(mini)) { g.Panel = Panel.Map; return; }
            Compass(g, w);
            if (Button(controller.Active ? "Menu   Trail kit" : "K   Trail kit", new(w - 173, 18, 155, 40))) g.Panel = Panel.Kit;
            if (!controller.Active)
            {
                if (Button("C   Hiker", new(w - 173, 65, 155, 40))) g.Panel = Panel.Hiker;
                if (Button("Y   Sky", new(w - 173, 112, 155, 40))) g.Panel = Panel.Sky;
            }
            if (g.Hunt != "")
            {
                Box(new(18, 230, 218, 42), Pine);
                Text(g.HerdLocation != null ? "Observe at 4-10 m" : $"{g.Hunt}   /   {g.Targets.Count} left", 33, 240, 20, Gold);
            }
            if (g.Camping == null && (g.Auto || g.Light || g.Run || g.Swimming))
            {
                string status = g.Swimming ? "BREASTSTROKE" : (g.Auto ? "AUTO   " : "") + (g.Run ? "RUN   " : "") + (g.Light ? "LIGHT" : "");
                Box(new(w - 163, 160, 145, 32), Pine);
                Text(status.Trim(), w - 90, 167, 16, Gold, true);
            }
            bool movementHints = g.Time % 22 < 14;
            string hint = g.Camping?.Task switch
            {
                CampTask.Pitch => "Pitching the tent...",
                CampTask.Pack => "Packing the tent...",
                CampTask.BuildFire => "Building a campfire...",
                CampTask.LightFire => "Lighting the fire ring...",
                CampTask.Douse => "Putting out the fire...",
                _ when g.Swimming => controller.Active ? "LS   Swim     RS   Look     View   Map" : "WASD   Swim      Drag   Look      M   Map",
                _ when controller.Active => g.Canoe ? "LS   Paddle     D-pad down   Leave canoe" :
                    movementHints ? "LS   Walk     RS   Look     RB   Run     A   Jump     View   Map" :
                    "D-pad   Up: light     Left: tent     Right: fire     Down: canoe     X   Enter",
                _ => g.Canoe ? "WASD   Paddle       V   Leave canoe" :
                movementHints ? "WASD   Walk      Drag   Look      Shift   Run      Space   Jump      M   Map" :
                "Q   Auto-walk      F   Light      X   Sit      G   Fire      T   Tent      E   Enter"
            };
            int half = g.Camping == null ? 335 : 155;
            Box(new(w / 2 - half, h - 62, half * 2, 42), Pine);
            Text(hint, w / 2, h - 52, 19, Ink, true);
            if (g.Camping is { } action)
                DrawRectangle(w / 2 - 137, h - 26, (int)(274 * action.Progress), 2, Gold);
        }
        else DrawPanel(g, audio, pad, dt);
        if (g.Notice != "")
        {
            Box(new(w / 2 - 285, h - 116, 570, 42), Pine);
            Text(g.Notice, w / 2, h - 106, 19, Gold, true);
        }
    }

    private void DrawStars(Game g, StarGuide guide, Camera3D camera, PadFrame pad, int w, int h)
    {
        var chart = guide.Chart;
        guide.Trace(g, h);
        bool clear = g.Weather != Weather.Storm;
        var middle = new Vector2(w, h) * .5f;
        if (clear)
        {
            Span<Vector2> pixels = stackalloc Vector2[chart.Stars.Length];
            float closest = 19;
            for (int i = 0; i < pixels.Length; i++)
            {
                Vector3 ray = chart.Direction(i);
                pixels[i] = Vector3.Dot(ray, guide.Look) > .01f
                    ? GetWorldToScreen(camera.Position + ray * 100, camera) : new(float.NaN);
                float distance = Vector2.Distance(pixels[i], GetMousePosition());
                if (distance < closest && IsMouseButtonPressed(MouseButton.Left))
                {
                    guide.Inspected = i;
                    closest = distance;
                }
            }
            foreach (var edge in chart.Edges)
            {
                var a = pixels[edge[0]];
                var b = pixels[edge[1]];
                if (float.IsFinite(a.X) && float.IsFinite(b.X))
                    DrawLineEx(a, b, 1.5f, Math.Max(edge[0], edge[1]) < guide.Traced ? Gold : new Color(199, 222, 255, 82));
            }
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                if (!float.IsFinite(p.X)) continue;
                var s = chart.Stars[i];
                Color tint = i < guide.Traced ? Gold : s.Type[0] switch
                {
                    'M' or 'K' => new(255, 185, 141, 255),
                    'O' or 'B' => new(179, 214, 255, 255),
                    _ => Ink
                };
                float radius = 3.8f - s.Magnitude * .42f + .17f * MathF.Sin(g.Time * 3 + i);
                DrawCircleGradient(p, radius * 4, Fade(tint, .55f), Fade(tint, 0));
                DrawCircleV(p, radius, tint);
                if (i == guide.Traced) DrawCircleLinesV(p, 10, Gold);
                else if (i == guide.Inspected) DrawCircleLinesV(p, 8, Color.SkyBlue);
            }
            DrawCircleLinesV(middle, 14, Ink);
            DrawCircleV(middle, 1.5f, Ink);
            var star = chart.Stars[guide.Inspected];
            Box(new(w / 2 - 430, h - 114, 860, 100), Pine);
            Text($"{star.Name}    /    {star.Type}    /    {star.Distance:N0} light-years", w / 2, h - 104, 19, Gold, true);
            string fact = star.Fact ?? $"At the same distance, it would look about {star.Light:N0} times as bright as the Sun in visible light.";
            fact = fact.Replace('\u2019', '\'').Replace('\u201c', '"').Replace('\u201d', '"');
            float size = Math.Min(18, 18 * 822 / MeasureTextEx(font, fact, 18, .3f).X);
            Text(fact, w / 2, h - 74, size, Ink, true);
            Text(padMode ? "RS   Aim at gold rings       D-pad left/right   Inspect stars" :
                "Drag or use arrows to aim at gold rings       Click a star or press Tab for details", w / 2, h - 42, 17, Muted, true);
        }
        string progress = !clear ? "Wait for clear skies" : guide.Traced == chart.Stars.Length ? "Traced" :
            $"Trace {guide.Traced + 1}/{chart.Stars.Length}   {chart.Stars[guide.Traced].Name}";
        Box(new(w / 2 - 179, 14, 358, 66), Pine);
        string label = (padMode ? "X   " : "") + chart.Name + (g.Journal.Contains(chart.Name) ? "   /   Logged" : "") + "   v";
        if (Button(label, new(w / 2 - 167, 16, 334, 31)) || pad.Pressed(GamepadButton.RightFaceLeft) || IsKeyPressed(KeyboardKey.Enter))
            guide.Choosing = true;
        Text(progress, w / 2, 49, 18, Ink, true);
        if (Button(padMode ? "LB  Prev" : "Previous", new(16, 22, 108, 40))) guide.Change(-1);
        if (Button(padMode ? "RB  Next" : "Next", new(132, 22, 102, 40))) guide.Change(1);
        if (Button(padMode ? "A  Center" : "R  Center", new(w - 234, 22, 110, 40))) guide.Center();
        if (Button(padMode ? "B  Back" : "Back", new(w - 116, 22, 100, 40))) g.Panel = Panel.None;
    }

    private void Compass(Game g, int w)
    {
        Box(new(w / 2 - 139, 18, 278, 39), Pine);
        ReadOnlySpan<string> labels = ["N", "W", "S", "E"];
        float bearing = g.Yaw * 8 / MathF.PI;
        int nearest = (int)MathF.Round(bearing);
        for (int i = nearest - 4; i <= nearest + 4; i++)
        {
            float left = w / 2 + (bearing - i) * 30;
            if (MathF.Abs(left - w / 2) > 123) continue;
            if (i % 4 == 0) Text(labels[(i / 4) & 3], left, 27, 17, Ink, true);
            else DrawRectangle((int)left, 34, 2, 6, Muted);
        }
        DrawRectangle(w / 2 - 5, 50, 10, 3, Gold);
    }

    private void DrawPanel(Game g, TrailAudio audio, PadFrame pad, float dt)
    {
        int w = GetScreenWidth(), h = GetScreenHeight();
        x = w - Width - 38;
        y = (h - 524) / 2;
        DrawRectangle(0, 0, w, h, new Color(5, 15, 19, g.Panel == Panel.Hiker ? 30 : 84));
        Box(new(x - 20, y - 16, Width + 40, 556), Pine);
        string title = g.Panel switch
        {
            Panel.Kit => "Trail kit",
            Panel.Map => "Scavenger hunts",
            Panel.Hiker => "Your hiker",
            Panel.Sky => "Seasons & sky",
            Panel.Settings => "Game settings",
            Panel.NewWorld => "New world",
            Panel.Quit => "Quit game",
            _ => "Rest at camp"
        };
        Text(title, x, y, 30, Ink);
        if (Button(padMode ? "B  Back" : "Back", new(x + Width - 76, y, 76, 34))) { g.Panel = Panel.None; return; }
        y += 54;
        switch (g.Panel)
        {
            case Panel.Hiker:
                if (Row(g.Build == 0 ? "Build: Male" : "Build: Female")) g.Build ^= 1;
                if (Row(g.DarkSkin ? "Skin: Darker" : "Skin: Lighter")) g.DarkSkin = !g.DarkSkin;
                if (Row($"Hat: {Game.Hats[g.Hat]}")) g.Hat = (g.Hat + 1) % Game.Hats.Length;
                if (Row("Sunglasses", g.Glasses)) g.Glasses = !g.Glasses;
                string[] coats = ["Clay", "Glacier", "Ochre", "Spruce"];
                if (Row($"Jacket: {coats[g.Coat]}")) g.Coat = (g.Coat + 1) % coats.Length;
                if (Row($"Companion: {Game.Pets[g.PetIndex]}"))
                    g.SelectPet((g.PetIndex + 1) % Game.Pets.Length);
                break;
            case Panel.Sky:
                Text($"Trail time     {Clock(g.Hour)}", x, y, 21, Gold);
                y += 34;
                Pair("Dawn", () => g.Hour = 6.4f, "Noon", () => g.Hour = 12);
                Pair("Dusk", () => g.Hour = 18.6f, "Night", () => g.Hour = .5f);
                if (g.DarkSky && Row("Stargaze")) g.Stargaze();
                if (g.Night && Row("Face the moon"))
                {
                    var moon = g.Moon;
                    g.Yaw = MathF.Atan2(-moon.X, -moon.Z);
                    g.Pitch = -MathF.Asin(moon.Y);
                    g.Panel = Panel.None;
                }
                if (Row("Let time pass", g.Flow)) g.Flow = !g.Flow;
                if (Row($"Weather: {g.Weather}")) g.Weather = (Weather)(((int)g.Weather + 1) % 4);
                if (Row($"Season: {g.Season}")) g.Season = (Season)(((int)g.Season + 1) % 4);
                if (Row("Change season every three days", g.Year)) g.Year = !g.Year;
                if (Row("Morning mist", g.Mist)) g.Mist = !g.Mist;
                break;
            case Panel.Map:
                float size = MathF.Min(x - 82, h - 112);
                Rectangle r = new(40, (h - size) / 2, size, size);
                Box(new(24, r.Y - 44, size + 32, size + 88), Pine);
                Map(g, r);
                Text($"North up   /   {g.Range(MapSize)} across", 42, r.Y - 33, 20, Ink);
                Text(padMode ? "RS   Move pin     X   Set destination" : "Click to mark a destination", 42, r.Y + size + 10, 19, Muted);
                if (padMode)
                {
                    cursor = Vector2.Clamp(cursor + pad.Look * (dt * .64f), Vector2.Zero, Vector2.One);
                    var cross = new Vector2(r.X, r.Y) + cursor * size;
                    DrawCircleV(cross, 11, Pine);
                    DrawCircleLinesV(cross, 9, Gold);
                    DrawCircleV(cross, 3, Ink);
                    if (pad.Pressed(GamepadButton.RightFaceLeft)) g.Waypoint = center + (cursor - new Vector2(.5f)) * MapSize;
                }
                if (Click(r)) g.Waypoint = center + ((GetMousePosition() - new Vector2(r.X, r.Y)) / size - new Vector2(.5f)) * MapSize;
                foreach (string kind in new[] { "Flowers", "Mushrooms", "Camps", "Herd", "Lost hiker", g.Night ? "Owl" : "Woodpecker" })
                    if (Row(kind, g.Hunt == kind)) { g.StartHunt(kind); g.Panel = Panel.None; }
                if (Row(g.Feet ? "Distance: Feet" : "Distance: Meters")) g.Feet = !g.Feet;
                if (Row("Clear destination")) g.Waypoint = null;
                Text("Gold: hunt    /    Blue: destination", x, y + 12, 18, Gold);
                Text("White: shelter    /    Orange: tent", x, y + 40, 18, Muted);
                break;
            case Panel.Shelter:
                Text($"Trail time   {Clock(g.Hour)}", x, y, 22, Gold);
                y += 45;
                Pair("- 1 hour", () => g.RestHours = Math.Max(1, g.RestHours - 1),
                    "+ 1 hour", () => g.RestHours = Math.Min(24, g.RestHours + 1));
                if (Row($"Rest {g.RestHours} h until {Clock((g.Hour + g.RestHours) % 24)}"))
                {
                    g.Advance(g.RestHours);
                    g.Message("Rested at camp.");
                }
                if (Row("Leave shelter")) g.Panel = Panel.None;
                break;
            case Panel.Kit:
                Pair("Map", () => g.Panel = Panel.Map, "Hiker", () => g.Panel = Panel.Hiker);
                if (Row("Seasons & sky")) g.Panel = Panel.Sky;
                Pair("Binoculars", () => { if (g.Camping == null) g.Binoculars = true; g.Panel = Panel.None; },
                    "Canoe", () => { g.ToggleBoat(); g.Panel = Panel.None; });
                if (g.DarkSky) Pair(padMode ? "Stargaze" : "Z   Stargaze", g.Stargaze, g.Run ? "Stop running" : "Run", () => g.Run = !g.Run);
                else if (Row("Run", g.Run)) g.Run = !g.Run;
                if (Row($"Settings   /   Volume {audio.Level * 10}%")) g.Panel = Panel.Settings;
                if (Row("Find last shelter"))
                {
                    if (g.Home is { } home) { g.Waypoint = home; g.Panel = Panel.None; }
                    else g.Message("Enter a shelter first.");
                }
                Text(padMode ? "Y   Save photo    /    LB   Binoculars" : "P   Save photo    /    F11   Fullscreen", x, y + 6, 18, Muted);
                Text($"World   {g.World.Terrain.Seed}", x, y + 32, 18, Muted);
                Text("Field journal", x, y + 72, 22, Gold);
                int index = 0;
                foreach (var entry in g.Journal.TakeLast(4)) Text(entry, x, y + 102 + index++ * 22, 18, Ink);
                break;
            case Panel.Settings:
                Text($"Master volume   {audio.Level * 10}%", x, y, 20, Gold);
                y += 33;
                void Volume(int step)
                {
                    if (!audio.SetLevel(Math.Clamp(audio.Level + step, 0, 10))) g.Message("No audio device available.");
                }
                Pair("Quieter", () => Volume(-1), "Louder", () => Volume(1));
                if (Row("Toggle fullscreen")) ToggleBorderlessWindowed();
                if (Row("New world")) g.Panel = Panel.NewWorld;
                if (Row("Quit game")) g.Panel = Panel.Quit;
                Text("Xbox controls", x, y + 16, 22, Gold);
                y += 23;
                string[] controls = ["LS   Move    /    RS   Look    /    RB   Run", "A   Jump    B   Sit    X   Enter    Y   Photo",
                    "LB   Binoculars    /    LT & RT   Zoom", "D-pad   Up: light    Down: canoe", "Left: tent    Right: fire",
                    "Click LS: auto-walk", "View: map    Menu: trail kit"];
                foreach (string line in controls) Text(line, x, y += 26, 17, Ink);
                break;
            case Panel.NewWorld:
            case Panel.Quit:
                Text("Your journal and settings will be saved.", x, y, 17, Ink);
                Text("You will leave this campsite.", x, y + 28, 17, Muted);
                y += 78;
                if (Row("Cancel")) g.Panel = Panel.Settings;
                if (Row(g.Panel == Panel.NewWorld ? "Start a new world" : "Save and quit"))
                {
                    if (g.Panel == Panel.NewWorld) NewWorld = true;
                    else Quit = true;
                }
                break;
        }
        if (padMode) Text("D-pad   Navigate       A   Select       B   Back", x, (h + 524) / 2 - 13, 16, Muted);
    }

    private void Map(Game g, Rectangle r)
    {
        var next = new Vector2(g.World.Center.X + .5f, g.World.Center.Z + .5f) * Tile.Size;
        if (world != g.World || next != center || snowy != g.Frozen)
        {
            world = g.World;
            center = next;
            snowy = g.Frozen;
            if (map.Id != 0) UnloadTexture(map);
            var image = GenImageColor(MapSize, MapSize, Pine);
            for (int j = 0; j < MapSize; j++)
                for (int i = 0; i < MapSize; i++)
                {
                    Vector2 p = center + new Vector2(i, j) - new Vector2(MapSize / 2);
                    float h = world.Ground(p);
                    Color color = h < 0 ? snowy ? new(145, 180, 191, 255) : new(46, 109, 134, 255) :
                        snowy || h > 50 ? new(219, 222, 211, 255) : h > 24 ? new(149, 136, 109, 255) :
                        world.Terrain.Forest(p.X, p.Y) > .56 ? new(57, 98, 66, 255) : new(128, 155, 92, 255);
                    ImageDrawPixel(ref image, i, j, color);
                }
            map = LoadTextureFromImage(image);
            UnloadImage(image);
            SetTextureFilter(map, TextureFilter.Bilinear);
        }
        DrawTexturePro(map, new(0, 0, MapSize, MapSize), r, Vector2.Zero, 0, Color.White);
        Vector2 Project(Vector2 p) => new Vector2(r.X, r.Y) + new Vector2(r.Width / 2) + (p - center) * (r.Width / MapSize);
        void Pin(Vector2 point, Color color, float radius)
        {
            var pos = Vector2.Clamp(Project(point), new(r.X + 4, r.Y + 4), new(r.X + r.Width - 4, r.Y + r.Height - 4));
            DrawCircleV(pos, radius + 1, Pine);
            DrawCircleV(pos, radius, color);
        }
        foreach (var tile in g.World.Tiles.Values)
            if (tile.Props.Count > 0 && tile.Props[0].Shelter) Pin(tile.Props[0].Point, Ink, 2.5f);
        foreach (var p in g.Targets) Pin(p, Gold, 5);
        if (g.HerdLocation is { } goat) Pin(goat, Gold, 5);
        if (g.Tent is { } tent) Pin(tent, Color.Orange, 4);
        if (g.Waypoint is { } pin) Pin(pin, Color.SkyBlue, 5);
        Vector2 here = Project(g.Point), dir = Coordinates.Forward(g.Yaw);
        DrawCircleV(here, 8, Pine);
        DrawLineEx(here, here + dir * 13, 4, Ink);
        DrawCircleV(here, 5, Gold);
    }

    public void Dispose()
    {
        if (map.Id != 0) UnloadTexture(map);
        if (font.Texture.Id != GetFontDefault().Texture.Id) UnloadFont(font);
    }
}
