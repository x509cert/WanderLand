using System.IO.Compression;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace Wanderland.Tests;

[TestClass]
public sealed class TrailTests
{
    private static Dictionary<string, Part> BindPose()
    {
        using var models = ZipFile.OpenRead(Path.Combine(AppContext.BaseDirectory, "Assets", "Models.zip"));
        return models.Entries.ToDictionary(entry => entry.Name, entry =>
        {
            using var reader = new BinaryReader(entry.Open());
            return new Part(default, new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
        });
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void FlashlightFollowsTheHandButNotTheCamera(int build)
    {
        var parts = BindPose();
        HikerPose pose = new(parts);
        Game game = new(12345) { Build = build, Light = true, Speed = 6, Facing = .7f };
        for (int i = 0; i < 12; i++)
        {
            game.Phase = i * MathF.Tau / 12;
            pose.Solve(game, game.Position, game.Facing);
            var beam = pose.Torch;
            var grip = pose.Bones.Single(b => b.Name == "grip").Transform;
            var arm = pose.Bones.Single(b => b.Name == $"hiker{build}.elbow0").Transform;
            var wrist = Vector3.Transform(parts[$"hiker{build}.wrist0"].Pivot, arm);
            Assert.AreEqual(wrist, grip.Translation);
            Assert.AreEqual(Vector3.Transform(parts["grip.lens"].Pivot, grip), beam.Origin);
            Assert.IsGreaterThan(.9999f, Vector2.Dot(game.Ahead, Vector2.Normalize(beam.Direction.Horizontal())));
            Assert.IsGreaterThan(.25f, Vector2.Dot(game.Ahead, beam.Origin.Horizontal() - game.Point));
            game.Yaw += MathF.PI;
            pose.Solve(game, game.Position, game.Facing);
            Assert.AreEqual(beam, pose.Torch);
        }
        game.Light = false;
        pose.Solve(game, game.Position, game.Facing);
        Assert.AreEqual(default, pose.Torch);
        Assert.IsFalse(pose.Bones.Any(b => b.Name == "grip"));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CampActionsFinishBeforeChangingGearOrJournal(bool tent)
    {
        Game game = new(12345) { Auto = true, Light = true };
        var pose = new HikerPose(BindPose());
        string entry = tent ? "Pitched a tent" : "Made a campfire";
        Vector2? Site() => tent ? game.Tent : game.Fire;
        void Tick(int frames)
        {
            for (int i = 0; i < frames; i++) game.Update(.025f, Vector2.UnitX, true, true);
            pose.Solve(game, game.Position, game.Facing);
        }

        if (tent)
        {
            game.Point += new Vector2(27, 9);
            game.Height = game.World.FloorAt(game.Point);
        }
        game.Camp(tent);
        var action = game.Camping;
        Assert.IsNotNull(action, game.Notice);
        Assert.IsFalse(game.Auto);
        Tick(60);
        Assert.IsNull(Site());
        Assert.IsFalse(game.Journal.Contains(entry));
        Assert.IsTrue(game.Grounded);
        Assert.AreEqual(action.Stance, game.Point);
        Assert.AreEqual(default, pose.Torch);
        Assert.IsLessThan(game.Height + .65f, pose.Hands[0].Y);
        Assert.AreEqual(0f, game.FireHeat);
        game.Camp(tent);
        game.Camp(!tent);
        game.Enter();
        Assert.AreSame(action, game.Camping);
        Assert.AreEqual(Panel.None, game.Panel);
        float progress = action.Progress;
        game.Panel = Panel.Map;
        Tick(20);
        Assert.AreEqual(progress, action.Progress);
        game.Panel = Panel.None;
        while (game.Camping != null && game.Time < 7) Tick(1);
        Assert.IsNull(game.Camping);
        Assert.AreEqual(action.Site, Site());
        Assert.IsTrue(game.Journal.Contains(entry));
        Assert.AreNotEqual(default, pose.Torch);
        Assert.AreEqual(!tent, pose.Bones.Any(b => b.Name == "hiker0.roll"));
        Assert.AreEqual(tent ? 0f : 1f, game.FireHeat);

        game.Yaw += MathF.PI;
        game.Camp(tent);
        Assert.IsNotNull(game.Camping, game.Notice);
        Tick(80);
        Assert.AreEqual(action.Site, Site());
        if (!tent) Assert.IsTrue(game.FireHeat is > 0 and < 1);
        while (game.Camping != null && game.Time < 12) Tick(1);
        Assert.IsNull(game.Camping);
        Assert.IsNull(Site());
        Assert.AreEqual(0f, game.FireHeat);
        Assert.IsTrue(pose.Bones.Any(b => b.Name == "hiker0.roll"));
    }

    [TestMethod]
    public void NearbyCampsiteRingLightsDousesAndRelightsWithoutBuildingAnotherFire()
    {
        Game game = new(12345) { Yaw = 0 };
        var ring = game.World.Props.First(p => p.Model == "fire0" && p.Position.Y > 1);
        game.Point = ring.Point - Vector2.UnitY * 1.6f;
        game.Height = game.World.Ground(game.Point);
        foreach (var task in new[] { CampTask.LightFire, CampTask.Douse, CampTask.LightFire })
        {
            game.Camp(false);
            Assert.IsNotNull(game.Camping, game.Notice);
            Assert.AreEqual(task, game.Camping.Task);
            Assert.AreEqual(ring.Point, game.FireSite);
            Assert.IsTrue(game.UsingFireRing);
            for (int i = 0; i < 120 && game.Camping != null; i++) game.Update(.05f, default, false, false);
            Assert.IsNull(game.Camping);
            Assert.AreEqual(task != CampTask.Douse, game.UsingFireRing);
            Assert.AreEqual(task == CampTask.Douse ? 0f : 1f, game.FireHeat);
            Assert.AreEqual(1, game.World.Props.Count(p => p.Model == "fire0" && p.Point == ring.Point));
        }
    }

    [TestMethod]
    public void ClosestFireRingWinsRegardlessOfCameraDirection()
    {
        Game game = new(12345) { Yaw = 0 };
        var tile = game.World.TileAt(game.Point)!;
        var near = game.Point + Vector2.UnitY * 2;
        var far = game.Point - Vector2.UnitY * 3;
        tile.Props.Add(new("fire0", far.At(game.World.Ground(far)), 0, 1, .6f));
        tile.Props.Add(new("fire0", near.At(game.World.Ground(near)), 0, 1, .6f));
        game.Camp(false);
        Assert.AreEqual(near, game.FireSite, game.Notice);
        Assert.AreEqual(CampTask.LightFire, game.Camping?.Task);
    }

    [TestMethod]
    public void AirborneHikerCannotStartCampActions()
    {
        Game game = new(12345);
        game.Update(.03f, Vector2.Zero, false, true);
        game.Camp(true);
        game.Camp(false);
        Assert.IsNull(game.Camping);
        Assert.AreNotEqual("", game.Notice);
    }

    [TestMethod]
    [DataRow("deer", .7f)]
    [DataRow("fox", .6f)]
    [DataRow("goat", .7f)]
    [DataRow("kid", .6f)]
    [DataRow("babyGoat", .7f)]
    [DataRow("collie", 2.7f)]
    [DataRow("tabby", .6f)]
    public void AnimalStanceFootStaysOnTheSamePatchOfGround(string model, float speed)
    {
        Game game = new(12345);
        var parts = BindPose();
        var pose = new AnimalPose(parts);
        game.Animals.Clear();
        Animal animal = new(model, game.Point, 1.2f) { Phase = .06f, Speed = speed };
        game.Animals.Add(animal);
        Vector3 Foot()
        {
            pose.Solve(game);
            string name = model + ".paw0";
            return Vector3.Transform(parts[name].Pivot, pose.Bones.Single(b => b.Name == name).Transform);
        }
        Vector3 planted = Foot();
        animal.Travel(animal.Point - Coordinates.Forward(animal.Heading) * (.1f * animal.Stride));
        Assert.IsLessThan(.002f, Vector3.Distance(planted, Foot()));
        Assert.IsLessThan(.06f, MathF.Abs(planted.Y - game.World.FloorAt(planted.Horizontal())));
        animal.Phase = .8f;
        var raised = Foot();
        Assert.IsGreaterThan(.03f, raised.Y - game.World.FloorAt(raised.Horizontal()));
    }

    [TestMethod]
    public void DogPaddlesBesideSwimmerAndKeepsItsMuzzleAboveWaterAtRest()
    {
        Game game = new(12345) { Point = new(-10, -88), Direction = Vector2.UnitX, Yaw = -MathF.PI / 2, Facing = MathF.PI / 2 };
        game.World.Stream(game.Point);
        game.Height = game.World.FloorAt(game.Point);
        game.SelectPet(1);
        var dog = game.Pet!;
        Assert.AreEqual(0f, game.DogSwim);
        for (int i = 0; i < 400; i++) game.Update(.025f, Vector2.UnitY, false, false);
        Assert.IsTrue(game.Swimming);
        Assert.AreEqual(1f, game.DogSwim);
        Assert.IsLessThan(2.2f, Vector2.Distance(dog.Point, game.Point));
        Assert.IsGreaterThan(.8f, MathF.Abs(dog.Point.Y - game.Point.Y));
        for (int i = 0; i < 100; i++) game.Update(.025f, default, false, false);
        game.Animals.Clear();
        var parts = BindPose();
        AnimalPose pose = new(parts);
        Vector3 Joint(string name) => Vector3.Transform(parts[name].Pivot, pose.Bones.Single(b => b.Name == name).Transform);
        pose.Solve(game);
        var first = Joint("collie.paw2");
        float reach = 0;
        for (int i = 0; i < 40; i++)
        {
            game.Update(.025f, default, false, false);
            pose.Solve(game);
            Assert.IsGreaterThan(.1f, Joint("collie.eyes").Y);
            Assert.IsLessThan(0f, Joint("collie.paw2").Y);
            reach = MathF.Max(reach, Vector3.Distance(first, Joint("collie.paw2")));
        }
        Assert.IsGreaterThan(.2f, reach);
    }

    [TestMethod]
    public void CatWaitsOnTheBankEvenBeyondCatchUpDistance()
    {
        Game game = new(12345) { Point = new(-10, -88), Direction = Vector2.UnitX, Yaw = -MathF.PI / 2, Facing = MathF.PI / 2 };
        game.World.Stream(game.Point);
        game.Height = game.World.FloorAt(game.Point);
        game.SelectPet(6);
        for (int i = 0; i < 580; i++)
        {
            game.Update(.025f, Vector2.UnitY, false, false);
            Assert.IsGreaterThan(0f, game.World.FloorAt(game.Pet!.Point));
        }
        Assert.IsTrue(game.Swimming);
        Assert.IsGreaterThan(22f, Vector2.Distance(game.Point, game.Pet!.Point));
        game.SelectPet(10);
        Assert.IsGreaterThan(0f, game.World.FloorAt(game.Pet!.Point));
        game.Point = game.World.Start;
        game.Height = game.World.Ground(game.Point);
        game.Update(.025f, default, false, false);
        Assert.IsLessThan(3f, Vector2.Distance(game.Point, game.Pet.Point));
        Assert.IsGreaterThan(0f, game.World.FloorAt(game.Pet.Point));
    }

    [TestMethod]
    [DataRow(-69f, 21f)]
    [DataRow(-25.5f, -15.75f)]
    public void TimberDeckFollowsTheWalkableSpanWithGrainAcrossThePath(float x, float z)
    {
        var world = new World(12345);
        Vector2 center = new(x, z);
        world.Stream(center);
        var tile = world.TileAt(center)!;
        var bridge = tile.Crossing!.Value;
        var model = new BridgeModel(bridge, tile);
        Vector2 along = bridge.East ? Vector2.UnitX : Vector2.UnitY;
        Vector2 across = new(-along.Y, along.X);
        var edges = model.Vertices
            .Where(v => v.Normal == Vector3.UnitY && MathF.Abs(v.Position.Y - world.FloorAt(center)) < .001f)
            .GroupBy(v => Vector2.Dot(v.Position.Horizontal() - center, along))
            .OrderBy(edge => edge.Key).ToArray();
        Assert.IsGreaterThan(2, edges.Length);
        Assert.AreEqual(-bridge.Half, edges.First().Key, .025f);
        Assert.AreEqual(bridge.Half, edges.Last().Key, .025f);
        foreach (var edge in edges)
        {
            Assert.AreEqual(2, edge.Count());
            var a = edge.First();
            var b = edge.Last();
            Assert.AreEqual(2.65f, MathF.Abs(Vector2.Dot((a.Position - b.Position).Horizontal(), across)), .001f);
            Assert.AreEqual(a.UV.X, b.UV.X);
            Assert.IsGreaterThan(.1f, MathF.Abs(a.UV.Y - b.UV.Y));
        }
    }

    [TestMethod]
    public void DistantSceneryMatchesTheLargeObjectsSeenUpClose()
    {
        var world = new World(12345);
        foreach (var (key, tile) in world.Tiles.Take(5))
        {
            var distant = new Tile(world.Terrain, key.X, key.Z, world.Start, sceneryOnly: true);
            CollectionAssert.AreEqual(tile.Props.Where(p => p.Radius > 0).ToList(),
                distant.Props.Where(p => p.Radius > 0).ToList());
        }
    }

    [TestMethod]
    public void RabbitHopsWithBothHindFeetAndRestsWithoutSliding()
    {
        Game game = new(12345);
        var parts = BindPose();
        var pose = new AnimalPose(parts);
        game.Animals.Clear();
        Animal rabbit = new("rabbit", game.Point, 0) { Speed = 4, Phase = .75f };
        game.Animals.Add(rabbit);
        pose.Solve(game);
        Vector3 Pivot(string name) => Vector3.Transform(parts[name].Pivot, pose.Bones.Single(b => b.Name == name).Transform);
        for (int i = 0; i < 2; i++)
        {
            var foot = Pivot("rabbit.paw" + i);
            Assert.IsGreaterThan(.09f, foot.Y - game.World.FloorAt(foot.Horizontal()));
        }
        rabbit.Speed = 0;
        pose.Solve(game);
        var resting = Pivot("rabbit.paw0");
        var gaze = Pivot("rabbit.eyes");
        game.Time += 1.5f;
        pose.Solve(game);
        Assert.IsLessThan(.0001f, Vector3.Distance(resting, Pivot("rabbit.paw0")));
        Assert.AreNotEqual(gaze, Pivot("rabbit.eyes"));
    }

    [TestMethod]
    public void NightLightTracksTheMoonAcrossMidnight()
    {
        Game game = new(12345) { Hour = 23.99f };
        Vector3 before = game.KeyLight;
        game.Advance(.02f);
        Assert.IsGreaterThan(0f, game.Moon.Y);
        Assert.AreEqual(game.Moon, game.KeyLight);
        Assert.IsGreaterThan(.999f, Vector3.Dot(before, game.KeyLight));
        game.Hour = 12;
        Assert.AreEqual(game.Sun, game.KeyLight);
    }

    [TestMethod]
    public void StanceBootStaysPlantedWhileTheOtherFootSwings()
    {
        var parts = BindPose();
        HikerPose pose = new(parts);
        Game game = new(12345) { Speed = Game.WalkSpeed };
        Vector3 Foot(int i)
        {
            string name = $"hiker0.foot{i}";
            return Vector3.Transform(parts[name].Pivot, pose.Bones.Single(b => b.Name == name).Transform);
        }
        game.Phase = MathF.PI * .25f;
        pose.Solve(game, game.Position, game.Facing);
        Vector3 planted = Foot(0);
        for (int i = 0; i < 4; i++) game.Update(.016f, Vector2.UnitY, false, false);
        pose.Solve(game, game.Position, game.Facing);
        Assert.IsLessThan(.025f, Vector2.Distance(planted.Horizontal(), Foot(0).Horizontal()));
        Assert.IsGreaterThan(.1f, Foot(1).Y - Foot(0).Y);
    }

    [TestMethod]
    public void WalkingBootRollsFromHeelToToeBeforeSwing()
    {
        var parts = BindPose();
        HikerPose pose = new(parts);
        Game game = new(12345) { Speed = Game.WalkSpeed };
        float PitchAboveGround(float phase)
        {
            game.Phase = phase * MathF.Tau;
            pose.Solve(game, game.Position, game.Facing);
            var foot = pose.Bones.Single(b => b.Name == "hiker0.foot0");
            var p = Vector3.Transform(parts[foot.Name].Pivot, foot.Transform).Horizontal();
            float slope = (game.World.FloorAt(p + game.Ahead * .16f) - game.World.FloorAt(p)) / .16f;
            return MathF.Asin(Vector3.TransformNormal(Vector3.UnitZ, foot.Transform).Y) - MathF.Atan(slope);
        }
        Assert.AreEqual(0f, PitchAboveGround(.25f), .01f);
        Assert.IsGreaterThan(.12f, PitchAboveGround(0));
        Assert.IsLessThan(-.22f, PitchAboveGround(.54f));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void BreaststrokePullsBreathesKicksThenGlides(int build)
    {
        var parts = BindPose();
        HikerPose pose = new(parts);
        Game game = new(12345) { Height = -1.2f, Facing = 0, Yaw = MathF.PI, Build = build, Light = true };
        Vector2 pool = new(7, -88);
        game.World.Stream(pool);
        Vector3 Joint(string joint)
        {
            string name = $"hiker{build}.{joint}";
            return Vector3.Transform(parts[name].Pivot, pose.Bones.Single(b => b.Name == name).Transform) - game.Point.At(0);
        }
        void Tick()
        {
            game.Point = pool;
            game.Update(.01f, Vector2.UnitY, false, false);
            Assert.IsTrue(game.Swimming);
        }
        (float Hands, float Reach, float Head, float Feet, float Heel, float Speed) Sample(float phase)
        {
            for (int i = 0; i < 180 && MathF.Abs(game.Stroke.Phase - phase) > .005f; i++) Tick();
            Assert.AreEqual(phase, game.Stroke.Phase, .005f);
            pose.Solve(game, game.Position, game.Facing);
            Assert.AreEqual(default, pose.Torch);
            Assert.AreEqual(pose.Hands[0].Y, pose.Hands[1].Y, .001f);
            Assert.AreEqual(pose.Hands[0].Z, pose.Hands[1].Z, .001f);
            Assert.AreEqual(Joint("foot0").Y, Joint("foot1").Y, .001f);
            return (pose.Hands[1].X - pose.Hands[0].X, pose.Hands[0].Z - game.Point.Y,
                Joint("head").Y, Joint("foot1").X - Joint("foot0").X, Joint("foot0").Z, game.Speed);
        }
        for (int i = 0; i < 170; i++) Tick();
        var sweep = Sample(.22f);
        var breath = Sample(.36f);
        var fold = Sample(.5f);
        var kick = Sample(.63f);
        var glide = Sample(.92f);
        Assert.IsGreaterThan(1f, sweep.Hands);
        Assert.IsLessThan(.4f, breath.Hands);
        Assert.IsGreaterThan(.16f, breath.Head);
        Assert.IsGreaterThan(glide.Head + .2f, breath.Head);
        Assert.IsGreaterThan(glide.Heel + .25f, fold.Heel);
        Assert.IsGreaterThan(glide.Feet + .4f, kick.Feet);
        Assert.IsGreaterThan(glide.Speed, kick.Speed);
        Assert.IsGreaterThan(.98f, glide.Reach);
        Assert.IsLessThan(.25f, glide.Hands);
    }

    [TestMethod]
    public void GoatsSpawnAsFamiliesAndYoungFollowTheirParent()
    {
        Game game = new(12345);
        var goats = game.Animals.Where(a => a.Model == "goat").ToList();
        Assert.IsNotEmpty(goats);
        foreach (var parent in goats)
            foreach (string model in new[] { "kid", "babyGoat" })
            {
                var child = game.Animals.Single(a => a.Parent == parent && a.Model == model);
                Assert.IsLessThan(2f, Vector2.Distance(parent.Point, child.Point));
            }
        var goat = goats.First();
        var baby = game.Animals.Single(a => a.Parent == goat && a.Model == "babyGoat");
        goat.Point = game.Point + new Vector2(9, 0);
        goat.Pause = goat.Wander = 10;
        baby.Point = game.Point + new Vector2(4, 0);
        for (int i = 0; i < 100; i++) game.Update(.025f, default, false, false);
        Assert.IsLessThan(2f, Vector2.Distance(goat.Point, baby.Point));
    }

    [TestMethod]
    public void StarsRequireDarkSkiesAndTracingPersistsWithoutMovingTheHiker()
    {
        Game game = new(12345) { Hour = 12, Auto = true };
        game.Stargaze();
        Assert.IsNull(game.Guide);
        game.Hour = 0;
        game.Stargaze();
        var guide = game.Guide;
        Assert.IsNotNull(guide);
        var start = (game.Point, game.Yaw, game.Pitch);
        foreach (var chart in StarGuide.Charts)
        {
            Assert.AreSame(chart, guide.Chart);
            for (int i = 0; i < chart.Stars.Length; i++)
            {
                var dir = Vector3.Normalize(chart.Direction(i));
                float yaw = MathF.Atan2(-dir.X, -dir.Z);
                guide.Pan(new(guide.Yaw - yaw, -MathF.Asin(dir.Y) - guide.Pitch));
                game.Weather = Weather.Storm;
                guide.Trace(game, 900);
                Assert.AreEqual(i, guide.Traced);
                game.Weather = Weather.Clear;
                guide.Trace(game, 900);
                Assert.AreEqual(i + 1, guide.Traced);
                Assert.AreEqual(i, guide.Inspected);
            }
            Assert.Contains(chart.Name, game.Journal);
            guide.Change(1);
        }
        game.Update(.05f, Vector2.UnitX, true, true);
        Assert.AreEqual(start, (game.Point, game.Yaw, game.Pitch));
        var book = new FieldBook();
        book.Remember(game);
        Assert.Contains("Orion", book.Begin(123).Journal);
        game.Hour = 6;
        game.Update(.05f, default, false, false);
        Assert.AreEqual(Panel.None, game.Panel);
    }

    [TestMethod]
    public void XboxSticksFilterDriftAndDriveCameraAndMenuFocus()
    {
        Assert.AreEqual(default, PadFrame.Stick(new(.1f, .1f)));
        Assert.AreEqual(1, PadFrame.Stick(Vector2.One).Length(), .0001f);
        var frame = new PadFrame(Vector2.UnitX, Vector2.UnitX, 1, true, 1 << (int)Raylib_cs.GamepadButton.RightFaceDown);
        Game game = new(12345);
        float yaw = game.Yaw, distance = game.Distance;
        frame.Orbit(game, .1f);
        Assert.IsLessThan(yaw, game.Yaw);
        Assert.IsLessThan(distance, game.Distance);
        Assert.IsTrue(frame.Pressed(Raylib_cs.GamepadButton.RightFaceDown));
        var pad = new TrailPad();
        Assert.AreEqual(1, TrailHud.NextFocus([default, Vector2.UnitX, Vector2.UnitY], 0, pad.Navigate(frame, .01f)));
        Assert.AreEqual(default, pad.Navigate(frame, .01f));
        Assert.AreEqual(Vector2.UnitX, pad.Navigate(frame, .4f));
    }

    [TestMethod]
    public void StormAmbienceRisesAboveTheBreezeWithoutClipping()
    {
        Game game = new(12345);
        var ambience = new Ambience();
        var samples = new float[Ambience.Rate * 2];
        ambience.Fill(game, samples);
        float quiet = samples.Sum(s => s * s);
        game.Weather = Weather.Storm;
        ambience.Fill(game, samples);
        Assert.IsGreaterThan(quiet * 3, samples.Sum(s => s * s));
        Assert.IsTrue(samples.All(s => MathF.Abs(s) < 1));
    }

    // Reference samples from Wanderland.html's findSpawn() and H().
    [TestMethod]
    [DataRow(0, 29.663509, -377.492064, 5.026548, 9.006638, 6.454203)]
    [DataRow(12345, -187.566668, -12.354613, 3.141593, 12.452412, -2.379457)]
    [DataRow(98582100, -50.522588, 334.507403, 5.026548, 19.289725, -4.522268)]
    public void ValleyMatchesOriginal(int seed, double x, double z, double yaw, double hill, double river)
    {
        var terrain = new Terrain(seed);
        var start = terrain.Spawn();
        Assert.AreEqual(x, start.Point.X, .0001);
        Assert.AreEqual(z, start.Point.Y, .0001);
        Assert.AreEqual(yaw, start.Yaw, .00001);
        Assert.AreEqual(hill, terrain.Height(-54.25, 31.75), .00001);
        Assert.AreEqual(river, terrain.Height(7, -88), .00001);
    }

    [TestMethod]
    public void StreamingPreservesTheSeamAndRecreatesTheSameCamps()
    {
        var world = new World(12345);
        Vector2 seam = new(-192, -15.25f);
        var left = world.TileAt(seam - Vector2.UnitX)!;
        var right = world.TileAt(seam)!;
        Assert.AreEqual(left.Ground(seam), right.Ground(seam), .0001f);
        world.Stream(new(1000, 1000));
        Assert.IsNull(world.TileAt(seam));
        world.Stream(seam);
        CollectionAssert.AreEqual(right.Props, world.TileAt(seam)!.Props);
    }

    [TestMethod]
    public void JumpLandsAndMenusStopAutoWalk()
    {
        Game game = new(12345);
        float ground = game.Height;
        game.Update(.05f, Vector2.Zero, false, true);
        Assert.IsFalse(game.Grounded);
        Assert.IsGreaterThan(ground, game.Height);
        for (int i = 0; i < 18; i++) game.Update(.05f, Vector2.Zero, false, false);
        Assert.IsTrue(game.Grounded);
        Assert.AreEqual(ground, game.Height, .001f);
        game.Auto = true;
        game.Panel = Panel.Map;
        game.Update(.05f, Vector2.Zero, false, false);
        Assert.AreEqual(game.World.Start, game.Point);
        game.Panel = Panel.None;
        game.Update(.05f, Vector2.Zero, false, false);
        Assert.AreNotEqual(game.World.Start, game.Point);
    }

    [TestMethod]
    public void FrozenWaterSupportsTheHikerAndEndsCanoeing()
    {
        Game game = new(12345);
        game.Point = new(7, -88);
        game.World.Stream(game.Point);
        game.Height = -1.2f;
        game.Update(.05f, Vector2.Zero, false, false);
        Assert.IsTrue(game.Swimming);
        game.Canoe = true;
        game.Weather = Weather.Snow;
        for (int i = 0; i < 100; i++) game.Update(.05f, Vector2.Zero, false, false);
        Assert.IsFalse(game.Canoe);
        Assert.IsFalse(game.Swimming);
        Assert.IsTrue(game.Grounded);
        Assert.IsGreaterThanOrEqualTo(0f, game.Height);
    }
}
