using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;
using static Raylib_cs.Raylib;
using static System.MathF;
using static System.Numerics.Matrix4x4;
using static Wanderland.Coordinates;

namespace Wanderland;

internal sealed unsafe class LandscapeShader : IDisposable
{
    public Material Material = LoadMaterialDefault();
    private readonly Shader shader;
    private readonly Dictionary<string, int> locations = [];

    public LandscapeShader(bool instanced)
    {
        string vertex = File.ReadAllText("Shaders/Landscape.vert");
        if (instanced) vertex = vertex.Replace("#version 330", "#version 330\n#define INSTANCED");
        shader = LoadShaderFromMemory(vertex, File.ReadAllText("Shaders/Landscape.frag"));
        if (!IsShaderValid(shader) || shader.Id == Rlgl.GetShaderIdDefault())
            throw new InvalidOperationException("Landscape shader failed to compile. See the OpenGL log.");
        shader.Locs[(int)ShaderLocationIndex.MapMetalness] = GetShaderLocation(shader, "texture1");
        shader.Locs[(int)ShaderLocationIndex.MapNormal] = GetShaderLocation(shader, "texture2");
        if (instanced)
        {
            int location = GetShaderLocationAttrib(shader, "instanceTransform");
            if (location < 0) throw new InvalidOperationException("Missing instance transform attribute.");
            shader.Locs[(int)ShaderLocationIndex.VertexInstanceTransform] = location;
        }
        Material.Shader = shader;
    }

    private void Set<T>(string name, T value, ShaderUniformDataType type) where T : unmanaged
    {
        if (!locations.TryGetValue(name, out int loc)) locations[name] = loc = GetShaderLocation(shader, name);
        if (loc >= 0) SetShaderValue(shader, loc, value, type);
    }

    public void Configure(Game game, Camera3D camera, Beam beam, bool reflection, bool shadow = false)
    {
        float clouds = game.Weather switch { Weather.Clear => 0, Weather.Storm => 1, _ => .65f };
        Set("eye", camera.Position, ShaderUniformDataType.Vec3);
        Set("sun", game.Sun, ShaderUniformDataType.Vec3);
        Set("moon", game.Moon, ShaderUniformDataType.Vec3);
        Set("keyLight", game.KeyLight, ShaderUniformDataType.Vec3);
        Set("walker", game.Position, ShaderUniformDataType.Vec3);
        Set("swimmer", new Vector4(game.Ahead, game.Stroke.Phase, game.Swimming ? game.Stroke.Effort : -1),
            ShaderUniformDataType.Vec4);
        Set("dog", game.Pet is { Cat: false } dog ? new Vector4(dog.Point, dog.Phase, game.DogSwim) : Vector4.Zero,
            ShaderUniformDataType.Vec4);
        Set("lens", beam.Origin, ShaderUniformDataType.Vec3);
        Set("torch", beam.Direction, ShaderUniformDataType.Vec3);
        Set("fire", game.FireSite is { } p ? p.At(game.World.Ground(p) + .55f) : Vector3.Zero, ShaderUniformDataType.Vec3);
        Set("fireHeat", game.FireHeat, ShaderUniformDataType.Float);
        Set("clock", game.Time, ShaderUniformDataType.Float);
        Set("snow", game.Snow, ShaderUniformDataType.Float);
        Set("clouds", clouds, ShaderUniformDataType.Float);
        Set("season", (int)game.Season, ShaderUniformDataType.Int);
        Set("flash", game.Weather == Weather.Storm && game.Time % 13 < .14f ? .42f : 0, ShaderUniformDataType.Float);
        Set("mist", game.Mist ? .6f * Max(0, 1 - Abs(game.Hour - 7) / 2) : 0, ShaderUniformDataType.Float);
        Set("resolution", new Vector2(GetRenderWidth(), GetRenderHeight()), ShaderUniformDataType.Vec2);
        Set("reflection", reflection ? 1 : 0, ShaderUniformDataType.Int);
        Set("shadowPass", shadow ? 1 : 0, ShaderUniformDataType.Int);
        Set("skin", game.DarkSkin ? 1f : 0f, ShaderUniformDataType.Float);
        Set("portrait", game.Panel == Panel.Hiker ? 1f : 0f, ShaderUniformDataType.Float);
        Vector3 coat = game.Coat switch
        {
            1 => new(.12f, .42f, .53f),
            2 => new(.82f, .56f, .09f),
            3 => new(.2f, .39f, .23f),
            _ => new(.7f, .24f, .13f)
        };
        Set("coat", coat, ShaderUniformDataType.Vec3);
    }

    public void Use(int surface, Texture2D texture)
    {
        Set("surface", surface, ShaderUniformDataType.Int);
        SetMaterialTexture(ref Material, MaterialMapIndex.Albedo, texture);
    }

    public void ClearGrass(Vector4 footprint, Vector2 axis, float fireRadius)
    {
        Set("tentFootprint", footprint, ShaderUniformDataType.Vec4);
        Set("tentAxis", axis, ShaderUniformDataType.Vec2);
        Set("fireRadius", fireRadius, ShaderUniformDataType.Float);
    }

    public void Dispose()
    {
        // Texture maps refer to shared assets owned by Renderer.
        MemFree(Material.Maps);
        UnloadShader(shader);
    }
}

internal sealed class Renderer : IDisposable
{
    private readonly LandscapeShader standard = new(false), instanced = new(true);
    private readonly Dictionary<string, Part> parts = Meshes.Load("Assets/Models.zip");
    private readonly HikerPose player, companion;
    private readonly AnimalPose animals;
    private readonly Texture2D atlas = Texture("Forest");
    private readonly Texture2D[] faces = [Texture("Face0"), Texture("Face1")];
    private readonly Mesh sky = GenMeshSphere(850, 24, 48), water = GenMeshPlane(1400, 1400, 1, 1);
    private readonly Mesh flames = Meshes.FlameVolume();
    private readonly RenderTexture2D shadows = LoadRenderTexture(2048, 2048);
    private readonly Dictionary<(int X, int Z), Mesh> ground = [];
    private readonly Dictionary<(int X, int Z), Tile> scenery = [];
    private readonly Dictionary<Bridge, Mesh> bridges = [];
    private const int SceneryRadius = 5;
    private readonly Dictionary<string, List<Matrix4x4>> batches = [];
    private RenderTexture2D mirror;
    private Matrix4x4? tentTransform;
    private Vector2 leftPlane, rightPlane;
    private World? world;
    private (int X, int Z) center;
    public Camera3D Camera { get; private set; }

    public Renderer()
    {
        player = new(parts);
        companion = new(parts);
        animals = new(parts);
    }

    private static Texture2D Texture(string name)
    {
        var texture = LoadTexture($"Assets/{name}.png");
        if (!IsTextureValid(texture)) throw new InvalidDataException($"Cannot load texture {name}.");
        GenTextureMipmaps(ref texture);
        SetTextureFilter(texture, TextureFilter.Trilinear);
        SetTextureFilter(texture, TextureFilter.Anisotropic8X);
        return texture;
    }

    private void PrepareTerrain(Game game)
    {
        var map = game.World;
        if (world == map && center == map.Center) return;
        const int radius = 5; // 720 m, beyond the shader's 700 m sky blend.
        var patchX = (int)Floor(game.Point.X / Meshes.PatchSize);
        var patchZ = (int)Floor(game.Point.Y / Meshes.PatchSize);
        foreach (var key in ground.Keys.ToArray())
        {
            if (world == map && Abs(key.X - patchX) <= radius && Abs(key.Z - patchZ) <= radius) continue;
            UnloadMesh(ground[key]);
            ground.Remove(key);
        }
        for (int x = patchX - radius; x <= patchX + radius; x++)
            for (int z = patchZ - radius; z <= patchZ + radius; z++)
                if (!ground.ContainsKey((x, z))) ground[(x, z)] = Meshes.Landscape(map.Terrain, x, z);

        // Extend only visual scenery, not collision, wildlife or hunt ranges.
        center = map.Center;
        foreach (var key in scenery.Keys.ToArray())
            if (world != map || Abs(key.X - center.X) > SceneryRadius || Abs(key.Z - center.Z) > SceneryRadius)
            {
                if (scenery[key].Crossing is { } bridge && bridges.Remove(bridge, out var mesh)) UnloadMesh(mesh);
                scenery.Remove(key);
            }
        for (int x = center.X - SceneryRadius; x <= center.X + SceneryRadius; x++)
            for (int z = center.Z - SceneryRadius; z <= center.Z + SceneryRadius; z++)
                if (map.Tiles.TryGetValue((x, z), out var tile)) scenery[(x, z)] = tile;
                else if (!scenery.ContainsKey((x, z))) scenery[(x, z)] = new(map.Terrain, x, z, map.Start, sceneryOnly: true);
        foreach (var tile in scenery.Values)
            if (tile.Crossing is { } bridge && !bridges.ContainsKey(bridge))
                bridges.Add(bridge, Meshes.Footbridge(bridge, tile));
        world = map;
    }

    private void PrepareCamp(Game game)
    {
        var action = game.Camping;
        var tent = action is { IsTent: true } ? action.Site : game.Tent;
        Vector2 right = new(Cos(game.TentYaw), -Sin(game.TentYaw));
        Vector4 footprint = default;
        tentTransform = null;
        if (tent is { } site && (action is not { IsTent: true } || action.Unfold >= .24f))
        {
            Vector3 scale = Vector3.One, anchor = default;
            if (action is { IsTent: true })
            {
                float u = action.Unfold;
                scale = new(.13f + .87f * Ease(.24f, .43f, u), .05f + .95f * action.Rise, .04f + .96f * Ease(.27f, .50f, u));
                anchor = action.Anchor.At(0);
            }
            // Match the groundsheet to the slope without tilting the upright poles.
            float Grade(Vector2 span) => (game.World.Ground(site + span) - game.World.Ground(site - span)) / (2 * span.Length());
            var slope = CreateRotationY(game.TentYaw);
            slope.M12 = Grade(right * 1.55f);
            slope.M32 = Grade(-Forward(game.TentYaw) * 1.88f);
            var transform = CreateScale(scale, anchor) * slope * CreateTranslation(site.At(game.World.Ground(site) + .04f));
            tentTransform = transform;
            footprint = new(transform.Translation.Horizontal(), scale.X * 1.62f, scale.Z * 1.97f);
        }
        float radius = game.UsingFireRing ? 1 : action is { IsTent: false } ? action.Hearth : game.Fire.HasValue ? 1 : 0;
        instanced.ClearGrass(footprint, right, radius * .9f);
    }

    private void Prepare(Game game)
    {
        PrepareTerrain(game);
        PrepareCamp(game);
        int w = Math.Max(1, GetRenderWidth() / 2), h = Math.Max(1, GetRenderHeight() / 2);
        if (mirror.Texture.Width != w || mirror.Texture.Height != h)
        {
            if (mirror.Id != 0) UnloadRenderTexture(mirror);
            mirror = LoadRenderTexture(w, h);
            if (!IsRenderTextureValid(mirror)) throw new InvalidOperationException("Cannot create reflection buffer.");
            SetTextureFilter(mirror.Texture, TextureFilter.Bilinear);
        }
        // The reflected camera has the same horizontal limits as the main view.
        var look = Vector3.Normalize(Camera.Target - Camera.Position);
        float half = Tan(Camera.FovY * PI / 360);
        float depth = look.Horizontal().Length() - Abs(look.Y) * half;
        leftPlane = rightPlane = default;
        if (depth > 0)
        {
            var forward = Vector2.Normalize(look.Horizontal());
            var side = new Vector2(forward.Y, -forward.X) * depth;
            var width = forward * (half * w / h);
            leftPlane = Vector2.Normalize(width + side);
            rightPlane = Vector2.Normalize(width - side);
        }
        foreach (var list in batches.Values) list.Clear();
        foreach (var tile in scenery.Values)
        {
            var midpoint = tile.Origin + new Vector2(Tile.Size / 2);
            bool near = Vector2.DistanceSquared(midpoint, game.Point) < 100 * 100;
            if (!near && !InView(midpoint, 48)) continue;
            foreach (var prop in tile.Props)
            {
                if (!near && prop.Radius == 0) continue;
                float range = prop.Model == "grass0" ? 27 : prop.Radius > 0 ? SceneryRadius * Tile.Size : 66;
                float distance = Vector2.DistanceSquared(prop.Point, game.Point);
                if (distance > range * range || distance > 65 * 65 && !InView(prop.Point, 12)) continue;
                if (distance < 36 && prop.Model.StartsWith("bush")) continue;
                if (!batches.TryGetValue(prop.Model, out var list)) batches[prop.Model] = list = [];
                list.Add(Matrix4x4.Transpose(prop.Transform));
            }
        }
    }

    private bool InView(Vector2 point, float radius)
    {
        var delta = point - Camera.Position.Horizontal();
        return Vector2.Dot(delta, leftPlane) >= -radius && Vector2.Dot(delta, rightPlane) >= -radius;
    }

    private static Camera3D View(Game game)
    {
        if (game.Panel == Panel.Stars && game.Guide is { } guide)
            return new(game.Position, game.Position + guide.Look, Vector3.UnitY, 55, CameraProjection.Perspective);
        if (game.Panel == Panel.Hiker)
        {
            Vector3 target = game.Position + Vector3.UnitY * 1.05f;
            return new(target - Forward(game.Facing + .25f).At(0) * 2.4f + Vector3.UnitY * .32f,
                target, Vector3.UnitY, 45, CameraProjection.Perspective);
        }
        var eye = game.Swimming ? game.Point.At(.38f) : game.Position + Vector3.UnitY * (1.26f - .41f * game.Seat);
        float yaw = game.Yaw, pitch = game.Pitch, distance = game.Distance;
        if (game.Camping is { } action)
        {
            float view = action.View;
            Vector3 target = action.IsTent ? game.Ahead.At(.88f) : (game.Ahead * .69f).At(.59f);
            eye = Vector3.Lerp(eye, game.Position + target, view);
            yaw += action.CameraTurn * view;
            pitch = float.Lerp(pitch, action.IsTent ? .24f : .35f, view);
            distance = float.Lerp(distance, action.IsTent ? 4.25f : 2.95f, view);
        }
        Vector3 look = (Forward(yaw) * Cos(pitch)).At(-Sin(pitch));
        if (game.Binoculars) return new(eye, eye + look, Vector3.UnitY, 14, CameraProjection.Perspective);
        if (game.Swimming) eye += game.Ahead.At(0) * .24f;
        Vector3 camera = eye - look * distance;
        camera.Y = Max(camera.Y, Max(.22f, game.World.Ground(camera.Horizontal()) + .36f));
        return new(camera, eye, Vector3.UnitY, 55, CameraProjection.Perspective);
    }

    public void Draw(Game game)
    {
        Camera = View(game);
        if (game.Panel == Panel.Stars)
        {
            BeginMode3D(Camera);
            Rlgl.DisableBackfaceCulling();
            standard.Configure(game, Camera, default, false);
            standard.Use(2, atlas);
            Render(sky, CreateTranslation(Camera.Position));
            Rlgl.EnableBackfaceCulling();
            EndMode3D();
            return;
        }
        Prepare(game);
        animals.Solve(game);
        player.Solve(game, game.Position, game.Facing);
        if (game.Lost is { } p)
            companion.Solve(game, p.At(Max(game.Frozen ? 0 : -1.2f, game.World.FloorAt(p))),
                Atan2(game.Point.X - p.X, game.Point.Y - p.Y), true);
        DrawShadows(game);
        if (!game.Frozen)
        {
            var reflected = Camera;
            reflected.Position.Y *= -1;
            reflected.Target.Y *= -1;
            BeginTextureMode(mirror);
            ClearBackground(Color.SkyBlue);
            Landscape(game, reflected, true);
            EndTextureMode();
        }
        Landscape(game, Camera, false);
    }

    private void DrawShadows(Game game)
    {
        if (!IsRenderTextureValid(shadows)) throw new InvalidOperationException("Cannot create shadow buffer.");
        var light = new Camera3D(game.Position + game.KeyLight * 120, game.Position, Vector3.UnitY, 68, CameraProjection.Orthographic);
        BeginTextureMode(shadows);
        ClearBackground(Color.White);
        BeginMode3D(light);
        Rlgl.DisableBackfaceCulling();
        SetMaterialTexture(ref standard.Material, MaterialMapIndex.Normal, default);
        SetMaterialTexture(ref instanced.Material, MaterialMapIndex.Normal, default);
        standard.Configure(game, light, player.Torch, false, true);
        instanced.Configure(game, light, player.Torch, false, true);
        DrawProps(true);
        DrawBridges(true);
        standard.Use(0, atlas);
        DrawCamp(game, true);
        DrawCharacters(game);
        Rlgl.EnableBackfaceCulling();
        EndMode3D();
        EndTextureMode();
    }

    private unsafe void DrawProps(bool skipGrass)
    {
        foreach (var (name, transforms) in batches)
        {
            if (transforms.Count == 0 || skipGrass && name == "grass0") continue;
            instanced.Use(name == "grass0" ? 5 : 0, atlas);
            fixed (Matrix4x4* ptr = CollectionsMarshal.AsSpan(transforms))
                DrawMeshInstanced(parts[name].Mesh, instanced.Material, ptr, transforms.Count);
        }
    }

    private void DrawBridges(bool shadow)
    {
        standard.Use(7, atlas);
        foreach (var (bridge, mesh) in bridges)
            if (shadow || InView(bridge.Point, bridge.Half + 2)) Render(mesh, Matrix4x4.Identity);
    }

    private void Landscape(Game game, Camera3D camera, bool reflection)
    {
        BeginMode3D(camera);
        Rlgl.DisableBackfaceCulling();
        SetMaterialTexture(ref standard.Material, MaterialMapIndex.Normal, shadows.Texture);
        SetMaterialTexture(ref instanced.Material, MaterialMapIndex.Normal, shadows.Texture);
        standard.Configure(game, camera, player.Torch, reflection);
        standard.Use(2, atlas);
        Render(sky, Matrix4x4.CreateTranslation(camera.Position));
        standard.Use(1, atlas);
        foreach (var (key, mesh) in ground)
        {
            var midpoint = (new Vector2(key.X, key.Z) + new Vector2(.5f)) * Meshes.PatchSize;
            if (InView(midpoint, Meshes.PatchSize * .71f)) Render(mesh, Matrix4x4.Identity);
        }
        instanced.Configure(game, camera, player.Torch, reflection);
        DrawProps(reflection);
        DrawBridges(false);
        if (!reflection)
        {
            standard.Use(0, atlas);
            DrawScenery(game);
            DrawCharacters(game);
            Rlgl.DrawRenderBatchActive();
            standard.Use(3, atlas);
            SetMaterialTexture(ref standard.Material, MaterialMapIndex.Metalness, mirror.Texture);
            Render(water, Matrix4x4.CreateTranslation(game.Point.At(0)));
            SetMaterialTexture(ref standard.Material, MaterialMapIndex.Metalness, default);
            if (game.FireHeat > 0 && game.FireSite is { } site)
                DrawFlames(game, site.At(game.World.Ground(site)));
            Precipitation(game);
        }
        Rlgl.EnableBackfaceCulling();
        EndMode3D();
    }

    private void DrawScenery(Game game)
    {
        if (game.Hunt == "Herd")
            foreach (var point in game.Targets)
                for (int i = 0; i < 6; i++)
                {
                    Vector2 p = point + new Vector2(i % 2 == 0 ? .12f : -.12f, (i - 3) * .23f);
                    DrawCubeV(p.At(Max(0, game.World.FloorAt(p)) + .018f), new(.085f, .02f, .13f), Color.DarkBrown);
                }
        if (game.Bird is { } bird)
        {
            var perch = Matrix4x4.CreateRotationY(game.PerchYaw) * Matrix4x4.CreateTranslation(bird);
            Draw("perch", perch);
        }
        DrawCamp(game, false);
        if (game.Canoe)
        {
            var boat = Matrix4x4.CreateRotationY(game.Facing) * Matrix4x4.CreateTranslation(game.Position);
            Draw("boat", boat);
            Draw("paddle", Matrix4x4.CreateRotationX(Sin(game.Phase) * .65f) *
                Matrix4x4.CreateRotationZ(.25f) * Matrix4x4.CreateTranslation(.42f, 1, .3f) * boat);
        }
    }

    private void DrawCamp(Game game, bool shadow)
    {
        var action = game.Camping;
        if (tentTransform is { } transform) Draw("tents0", transform);

        if (game.FireSite is not { } fire) return;
        Vector3 pos = fire.At(game.World.Ground(fire));
        if (action is { Task: CampTask.BuildFire })
        {
            if (action.Hearth > 0) Draw("hearth", CreateScale(action.Hearth) * CreateTranslation(pos));
            for (int i = 0; i < action.Logs; i++)
            {
                float step = action.Logs - i;
                Vector3 center = (-Forward(i * 1.257f) * .17f).At(.26f);
                Vector3 start = player.Hands[1 - i % 2] - center;
                var offset = Vector3.Lerp(start, pos, Ease(.47f, 1, step));
                Draw("kindling" + i, CreateScale(Ease(0, .32f, step), center) * CreateTranslation(offset));
            }
        }
        else if (!game.UsingFireRing)
        {
            float sink = action is { Task: CampTask.Douse } ? 1 - action.Hearth : 0;
            if (sink < 1) Draw("fire0", CreateTranslation(pos - Vector3.UnitY * (.85f * sink)));
        }
        if (action is { Task: CampTask.Douse, Work: > 0 })
        {
            var bottle = CreateScale(action.Work) * CreateRotationX(2.15f * action.Pour) *
                CreateRotationY(game.Facing) * CreateTranslation(player.Hands[0]);
            Draw("canteen", bottle);
            if (!shadow) DrawWater(game.Time, action, Vector3.Transform(new(0, .19f, 0), bottle), pos);
        }
    }

    private void DrawFlames(Game game, Vector3 pos)
    {
        standard.Use(6, atlas);
        BeginBlendMode(BlendMode.Additive);
        Rlgl.DisableDepthMask();
        var center = pos + Vector3.UnitY * .74f;
        var view = Vector3.Normalize(Camera.Target - Camera.Position);
        Render(flames, CreateWorld(center, view, Camera.Up));
        for (int i = 0; i < 22; i++)
        {
            float seed = i * 2.4f, age = (game.Time * (.8f + .23f * Sin(seed)) + i * .618f) % 1;
            float h = age * (1.3f + .56f * Cos(seed * 3)) * game.FireHeat;
            var drift = Forward(seed + h * 2) * (.17f + .11f * Sin(seed + h * 4));
            var ember = pos + drift.At(.28f + h) + Vector3.UnitX * (h * .14f);
            float radius = .009f * (1 - age) * game.FireHeat;
            DrawCylinderEx(ember, ember + new Vector3(.003f, .035f, 0), radius, radius * .4f, 4,
                Fade(i % 3 == 0 ? Color.Orange : Color.Gold, game.FireHeat * (1 - age)));
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableDepthMask();
        EndBlendMode();
    }

    private static void DrawWater(float time, CampAction action, Vector3 spout, Vector3 pos)
    {
        if (action.Pour > .73f)
        {
            for (int i = 0; i < 24; i++)
            {
                float t = (time * 3 + i / 24f) % 1;
                var drop = Vector3.Lerp(spout, pos + Vector3.UnitY * .2f, t);
                drop.Y += .49f * t * (1 - t);
                DrawSphereEx(drop, .022f, 4, 5, Color.SkyBlue);
            }
        }
        float steam = Ease(.39f, .54f, action.Progress) * (1 - Ease(.72f, .98f, action.Progress));
        if (steam <= 0) return;
        for (int i = 0; i < 14; i++)
        {
            float t = (time * .88f + i / 14f) % 1;
            var offset = (Forward(i * 2.4f) * (.14f + t * .16f)).At(.26f + t * 1.26f);
            DrawSphereEx(pos + offset, .075f + t * .17f, 7, 9, Fade(Color.White, steam * .34f * (1 - t)));
        }
    }

    // Raylib's native Matrix layout is transposed relative to System.Numerics.
    private void Render(Mesh mesh, Matrix4x4 matrix) => DrawMesh(mesh, standard.Material, Matrix4x4.Transpose(matrix));
    private void Draw(string name, Matrix4x4 matrix) => Render(parts[name].Mesh, matrix);

    private void DrawCharacters(Game game)
    {
        standard.Use(4, atlas);
        foreach (var (name, transform) in animals.Bones) Draw(name, transform);
        if (game.Lost.HasValue) Hiker(companion);
        if (!game.Binoculars || game.Panel == Panel.Hiker) Hiker(player);
    }

    private void Hiker(HikerPose pose)
    {
        standard.Use(4, faces[pose.Build]);
        foreach (var (name, transform) in pose.Bones) Draw(name, transform);
    }

    private static void Precipitation(Game game)
    {
        if (game.Weather == Weather.Clear) return;
        bool snow = game.Weather == Weather.Snow;
        var rng = new Sequence(2935);
        for (int i = 0; i < 1200; i++)
        {
            float y = 14 - (rng.Range(0, 18) + game.Time * (snow ? 2 : 16)) % 18;
            Vector3 p = game.Position + new Vector3(rng.Range(-14, 14) + Sin(y + i) * .33f, y, rng.Range(-14, 14));
            DrawLine3D(p, p + (snow ? new Vector3(.02f, .045f, 0) : new Vector3(.06f, .59f, 0)),
                snow ? Color.White : new Color(190, 212, 230, 140));
        }
    }

    public void Dispose()
    {
        foreach (var part in parts.Values) UnloadMesh(part.Mesh);
        foreach (var mesh in ground.Values) UnloadMesh(mesh);
        foreach (var mesh in bridges.Values) UnloadMesh(mesh);
        UnloadMesh(sky);
        UnloadMesh(water);
        UnloadMesh(flames);
        if (mirror.Id != 0) UnloadRenderTexture(mirror);
        UnloadRenderTexture(shadows);
        UnloadTexture(atlas);
        foreach (var face in faces) UnloadTexture(face);
        standard.Dispose();
        instanced.Dispose();
    }
}
