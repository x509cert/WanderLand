using System.Numerics;
using static System.MathF;
using static Wanderland.Coordinates;

namespace Wanderland;

internal enum Weather { Clear, Rain, Storm, Snow }
internal enum Season { Spring, Summer, Fall, Winter }
internal enum Panel { None, Map, Hiker, Sky, Kit, Shelter, Settings, NewWorld, Quit, Stars }

internal readonly record struct Breaststroke(float Phase, float Effort)
{
    private float Pulse(float start, float peak, float hold, float end) =>
        Ease(start, peak, Phase) * (1 - Ease(hold, end, Phase));

    public float Sweep => Pulse(.03f, .23f, .26f, .44f);
    public float Pull => Pulse(.06f, .34f, .35f, .61f);
    public float Gather => Pulse(.17f, .36f, .41f, .62f);
    public float Recovery => Pulse(.23f, .5f, .51f, .69f);
    public float Kick => Pulse(.46f, .62f, .64f, .85f);
    public float Pace => 1.68f + .9f * Pull + 1.58f * Kick;
}

internal sealed class Animal(string model, Vector2 point, float heading)
{
    public readonly string Model = model;
    public readonly bool Cat = model is "black" or "gray" or "calico" or "orange" or "tabby";
    public readonly bool Pet = Array.IndexOf(Game.Pets, model) > 0;
    public Animal? Parent;
    public readonly float Offset = heading * 3.17f;
    public Vector2 Point = point;
    public float Heading = heading, Course = heading, Phase, Speed, Pause, Wander, Avoid;

    public float Run => Pet ? Ease(3.1f, 6.9f, Speed) : Ease(1.1f, 4.9f, Speed);
    public float Stride => Model switch
    {
        "deer" => float.Lerp(1.46f, 4.1f, Run),
        "goat" => float.Lerp(1.1f, 3.1f, Run),
        "kid" => float.Lerp(.77f, 2.42f, Run),
        "babyGoat" => float.Lerp(.5f, 1.84f, Run),
        "rabbit" => float.Lerp(.62f, 1.95f, Run),
        "fox" => float.Lerp(.85f, 2.9f, Run),
        "trout" => 1.1f,
        _ => (Cat ? .55f : 1) * (1.02f + .8f * Min(1, Speed / 3) + 1.68f * Run)
    };

    public void Turn(float dt, float rate)
    {
        float angle = Course - Heading;
        Heading += Atan2(Sin(angle), Cos(angle)) * (1 - Exp(-rate * dt));
    }

    public void Travel(Vector2 point)
    {
        Phase = (Phase + Vector2.Distance(Point, point) / Stride) % 1;
        Point = point;
    }
}

internal sealed class Game
{
    public readonly World World;
    public Vector2 Point, Direction;
    public float Height, Yaw, Facing, Speed, Phase, Pitch = .18f, Distance = 5.2f;
    public bool Grounded = true, Auto, Run, Sitting, Light, Canoe, Binoculars;
    public float Time, Hour = 8, Snow;
    public float Seat { get; private set; }
    public float Airborne { get; private set; }
    public bool Flow = true, Year, Mist = true, Feet;
    public Weather Weather;
    public Season Season = Season.Summer;
    public Panel Panel;
    public StarGuide? Guide { get; private set; }
    public bool DarkSky => Sun.Y < -.105f;

    public void Stargaze()
    {
        if (!DarkSky) { Message("Stargazing is available after dark."); return; }
        if (Camping != null || !Grounded || Canoe || Swimming) { Message("Stop on dry land to stargaze."); return; }
        Auto = Binoculars = false;
        Speed = 0;
        Guide ??= new();
        Guide.Center();
        Panel = Panel.Stars;
        Notice = "";
    }
    public int Build, Hat, Coat, PetIndex;
    public bool DarkSkin, Glasses;
    public static readonly string[] Hats = ["beanie", "cap", "backward", "sun", "none"];
    public static readonly string[] Pets = ["none", "collie", "labrador", "husky", "shepherd", "bernese", "black", "gray", "calico", "orange", "tabby"];
    public readonly List<Animal> Animals = [];
    public Animal? Pet;
    private Vector2 lastBank;
    public float DogSwim => Pet is { Cat: false } dog && !Frozen ? Ease(.18f, .44f, -World.FloorAt(dog.Point)) : 0;
    public Vector2? Tent, Home, Waypoint;
    private (Vector2 Site, bool InRing)? activeFire;
    public Vector2? Fire => activeFire?.Site;
    public bool UsingFireRing => Camping?.Task == CampTask.LightFire || activeFire?.InRing == true;
    public CampAction? Camping { get; private set; }
    public float TentYaw { get; private set; }
    public Vector2? FireSite => Camping is { IsTent: false } action ? action.Site : Fire;
    public float FireHeat => Camping is { IsTent: false } action ? action.Heat : Fire.HasValue ? 1 : 0;
    public string Hunt = "", Notice = "";
    public readonly List<Vector2> Targets = [];
    public Vector3? Bird;
    public float PerchYaw;
    public Vector2? Lost;
    private Vector2 rescueCamp;
    private bool escorting;
    private float focus;
    private Animal? tracked;
    public readonly HashSet<string> Journal = [];
    public int RestHours = 8;
    private float vertical, noticeEnd;
    private int days;
    private readonly Random random;
    public bool Frozen => Snow > .6f;
    public bool Swimming => !Canoe && !Frozen && Height < -.95f;
    public Breaststroke Stroke { get; private set; }
    public bool Night => Hour < 5.5f || Hour > 18.5f;
    public Vector3 Position => Point.At(Height);
    public Vector3 Sun => Vector3.Normalize(new(Cos((Hour - 6) * PI / 12), .8f * Sin((Hour - 6) * PI / 12), .35f));
    public Vector3 Moon
    {
        get
        {
            float angle = Hour * PI / 12;
            float altitude = .37f * Cos(angle);
            return (Forward(World.StartYaw + 1.45f * Sin(angle)) * Cos(altitude)).At(Sin(altitude));
        }
    }
    public Vector3 KeyLight => Sun.Y > 0 ? Sun : Moon;
    public Vector2 Ahead => -Forward(Facing);
    public const float WalkSpeed = 1.68f;
    public float RunBlend => Ease(WalkSpeed, 5.5f, Speed);
    public float StrideLength => Speed < WalkSpeed
        ? .58f + .98f * Sqrt(Speed / WalkSpeed)
        : float.Lerp(1.56f, 4.1f, Math.Clamp((Speed - WalkSpeed) / (7.5f - WalkSpeed), 0, 1));
    public float TorchPitch
    {
        get
        {
            if (Hunt == "Owl" && Bird is { } bird && FacingBird(bird))
                return Atan2(Height + 1.49f - bird.Y, Vector2.Distance(Point, bird.Horizontal()));
            float slope = Math.Clamp(Max(0, World.FloorAt(Point + Ahead * 7)) - Height, -2, 2);
            return Atan2(1.42f - Seat * .70f - slope, 7);
        }
    }

    private bool FacingBird(Vector3 bird)
    {
        Vector2 delta = bird.Horizontal() - Point;
        return delta.LengthSquared() < 400 && Vector2.Dot(Ahead, delta) > .99f * delta.Length();
    }

    public Game(int seed)
    {
        World = new(seed);
        random = new(seed);
        Point = lastBank = World.Start;
        Height = World.FloorAt(Point);
        Yaw = World.StartYaw;
        Facing = Yaw + PI;
        Direction = Forward(Yaw);
        foreach (string model in new[] { "deer", "fox", "rabbit", "goat", "trout" })
            for (int i = 0; i < (model == "trout" ? 14 : 5); i++)
            {
                var animal = new Animal(model, Point, random.NextSingle() * Tau);
                if (!Place(animal)) continue;
                Animals.Add(animal);
                if (model != "goat") continue;
                foreach (string young in new[] { "kid", "babyGoat" })
                {
                    var child = new Animal(young, animal.Point, animal.Heading + random.NextSingle()) { Parent = animal };
                    if (Place(child)) Animals.Add(child);
                }
            }
    }

    private bool Place(Animal animal)
    {
        for (int i = 0; i < 90; i++)
        {
            var p = animal.Parent is { } parent
                ? parent.Point + Forward(random.NextSingle() * Tau) * (animal.Model == "babyGoat" ? 1.05f : 1.8f)
                : Point + Forward(random.NextSingle() * Tau) * (14 + random.NextSingle() * 62);
            float y = World.Ground(p);
            if (animal.Model == "trout" ? y >= -1 : y < .5f || y > 54) continue;
            animal.Point = p;
            animal.Speed = animal.Pause = animal.Avoid = 0;
            animal.Wander = .5f + animal.Offset % 4;
            return true;
        }
        return false;
    }

    public void Message(string text)
    {
        Notice = text;
        noticeEnd = Time + 4;
    }

    public void SelectPet(int index)
    {
        PetIndex = index;
        Pet = index == 0 ? null : new(Pets[index], Point - Direction * 2, Facing);
        if (Pet is { Cat: true } cat && !DryPaws(cat.Point)) cat.Point = DryPaws(Point) ? Point : lastBank;
    }

    private bool DryPaws(Vector2 p) => World.FloorAt(p) > .025f &&
        World.FloorAt(p + Vector2.UnitX * .28f) > 0 && World.FloorAt(p - Vector2.UnitX * .28f) > 0 &&
        World.FloorAt(p + Vector2.UnitY * .28f) > 0 && World.FloorAt(p - Vector2.UnitY * .28f) > 0;

    public string Range(float meters) => Feet ? $"{meters * 3.28084f:0} ft" : $"{meters:0} m";
    public void Advance(float hours)
    {
        Hour += hours;
        while (Hour >= 24)
        {
            Hour -= 24;
            if (++days % 3 == 0 && Year) Season = (Season)(((int)Season + 1) % 4);
        }
    }

    public void Update(float dt, Vector2 input, bool run, bool jump)
    {
        Time += dt;
        if (Time >= noticeEnd) Notice = "";
        if (Flow) Advance(dt / 30);
        if (Panel == Panel.Stars && !DarkSky)
        {
            Panel = Panel.None;
            Message("Dawn has washed out the stars.");
        }
        Snow = Math.Clamp(Snow + dt * (Weather == Weather.Snow || Season == Season.Winter ? .13f : -.08f), 0, 1);
        if (Frozen && Canoe) { Canoe = false; Message("The lake has frozen."); }
        if (Panel == Panel.None)
        {
            if (Camping is { } action)
            {
                if (Seat > 0) Seat = Max(0, Seat - dt * 2.2f);
                else action.Advance(this, dt);
                if (action.Progress >= 1)
                {
                    if (action.IsTent) Tent = action.Task == CampTask.Pitch ? action.Site : null;
                    else activeFire = action.Task == CampTask.Douse ? null : (action.Site, action.Task == CampTask.LightFire);
                    if (action.Task == CampTask.Pitch) Journal.Add("Pitched a tent");
                    if (action.Task is CampTask.BuildFire or CampTask.LightFire) Journal.Add("Made a campfire");
                    Camping = null;
                }
            }
            else
            {
                if (Auto && input == Vector2.Zero) input.Y = 1;
                if (input != Vector2.Zero || jump) Sitting = false;
                Move(dt, input, run || Run, jump);
            }
            Airborne = Math.Clamp(Airborne + dt * (Grounded ? -8 : 6), 0, 1);
            World.Stream(Point);
            if (Camping == null) UpdateHunt(dt);
        }
        foreach (var animal in Animals) Roam(animal, dt);
        bool onLand = Grounded && !Canoe && DryPaws(Point);
        if (onLand) lastBank = Point;
        if (Pet is { } pet) FollowPet(pet, dt, onLand);
    }

    private void FollowPet(Animal pet, float dt, bool onLand)
    {
        bool alongside = !pet.Cat && Swimming;
        var target = alongside ? Point + new Vector2(-Direction.Y, Direction.X) * 1.25f : Point;
        var delta = target - pet.Point;
        float distance = delta.Length(), gap = alongside ? .18f : 1.6f;
        if (distance > 22 && (!pet.Cat || onLand))
        {
            var behind = target - Direction * 2;
            pet.Point = pet.Cat && !DryPaws(behind) ? Point : behind;
            pet.Speed = 0;
            return;
        }
        float swim = DogSwim;
        if (distance > gap)
        {
            pet.Course = Atan2(delta.X, delta.Y);
            pet.Turn(dt, 9);
            float speed = Min(float.Lerp(10, 3.8f, swim), (distance - gap) * 3) * Max(0, Cos(pet.Heading - pet.Course));
            pet.Speed = float.Lerp(pet.Speed, speed, 1 - Exp(-10 * dt));
            var next = pet.Point - Forward(pet.Heading) * Min(distance - gap, pet.Speed * dt);
            if (pet.Cat && !DryPaws(next))
            {
                pet.Speed = 0;
                // Rejoin on land after a crossing, never on the water behind the swimmer.
                if (distance > 4 && onLand) pet.Point = Point;
                return;
            }
            pet.Travel(next);
        }
        else pet.Speed = 0;
        // A floating dog keeps paddling even while waiting for the swimmer.
        pet.Phase = (pet.Phase + dt * swim * 1.05f) % 1;
    }

    private void Roam(Animal a, float dt)
    {
        float d = Vector2.Distance(a.Point, Point);
        if (a.Parent is { } adult && Vector2.DistanceSquared(a.Point, adult.Point) > 18 * 18 ||
            a.Parent == null && d > 115) { Place(a); return; }
        bool fish = a.Model == "trout";
        bool flee = d < (fish || a.Model == "goat" || a.Parent != null ? 3 : a.Model == "deer" ? 12 : 7);
        Vector2 family = a.Parent == null ? default : a.Parent.Point - a.Point;
        float gap = family.Length() - (a.Model == "babyGoat" ? 1.16f : 1.92f);
        a.Pause = Max(0, a.Pause - dt);
        if (a.Avoid > 0)
        {
            a.Avoid -= dt;
            a.Turn(dt, 9);
            if (Abs(Sin((a.Course - a.Heading) * .5f)) > .26f) return;
        }
        else if (flee)
        {
            a.Course = Atan2(a.Point.X - Point.X, a.Point.Y - Point.Y);
            a.Pause = 0;
        }
        else if (gap > 0)
        {
            a.Course = Atan2(family.X, family.Y);
            a.Pause = 0;
        }
        else if ((a.Wander -= dt) <= 0)
        {
            a.Wander = 3 + random.NextSingle() * 4;
            a.Course = a.Heading + random.NextSingle() * 2.4f - 1.2f;
            if (!fish && random.NextSingle() < .65f) a.Pause = 1.6f + random.NextSingle() * 2.8f;
        }
        if (a.Pause <= 0 && a.Avoid <= 0) a.Turn(dt, flee ? 9 : 3);
        float target = flee ? fish ? 3 : 6 : gap > 0 ? Min(7, .48f + gap * 2.3f) :
            a.Pause > 0 ? 0 : .58f + .22f * Sin(Time + a.Offset);
        a.Speed = float.Lerp(a.Speed, target, 1 - Exp(-dt * (flee ? 6 : 4)));
        if (a.Speed < .015f) { a.Speed = 0; return; }
        var p = a.Point - Forward(a.Heading) * (dt * a.Speed);
        float h = World.Ground(p);
        if (fish ? h < -.7f : h > .25f && Abs(h - World.Ground(a.Point)) < .34f)
        {
            a.Travel(p);
        }
        else
        {
            a.Speed = 0;
            a.Course = a.Heading + PI * .7f;
            // Finish turning along the shoreline before the flee direction takes over again.
            a.Avoid = .52f;
        }
    }

    private void Move(float dt, Vector2 input, bool run, bool jump)
    {
        var forward = Forward(Yaw);
        Seat = Canoe ? 1 : jump ? 0 : Math.Clamp(Seat + dt * (Sitting ? 1.4f : -2.2f), 0, 1);
        if (Seat > 0 && !Canoe) { input = Vector2.Zero; Speed = 0; }
        if (input != Vector2.Zero)
        {
            Direction = Vector2.Normalize(forward * input.Y + new Vector2(-forward.Y, forward.X) * input.X);
            float angle = Atan2(Direction.X, Direction.Y) - Facing;
            Facing += Atan2(Sin(angle), Cos(angle)) * Min(1, dt * 9);
        }
        float effort = Min(1, input.Length());
        if (Swimming)
        {
            float power = float.Lerp(Stroke.Effort, effort, 1 - Exp(-5 * dt));
            Stroke = new((Stroke.Phase + dt * (.4f + .28f * power)) % 1, power);
        }
        else Stroke = default;
        float target = effort * (Canoe ? 4.4f : Swimming ? Stroke.Pace : run ? 7.5f : WalkSpeed);
        float slope = World.FloorAt(Point + Direction) - World.FloorAt(Point);
        if (!Canoe && !Swimming && Abs(slope) > .8f) target = Min(target, 1.03f / float.Hypot(1, slope));
        Speed += (target - Speed) * Min(1, dt * (Canoe ? 2 : 7));
        var p = Point + Direction * (Speed * dt);
        if (Canoe)
        {
            if (World.Ground(p) > -.18f || World.Ground(p + Direction * 1.56f) > .025f) Speed = 0;
            else Point = p;
            Phase += Speed * dt;
            Height = vertical = 0;
            return;
        }
        foreach (var tile in World.Tiles.Values)
        {
            if (Vector2.DistanceSquared(tile.Origin + new Vector2(24), p) > 40 * 40) continue;
            foreach (var prop in tile.Props)
                if (prop.Radius > 0) PushOut(ref p, prop.Point, prop.Radius + .3f);
        }
        if (Tent is { } tent) PushOut(ref p, tent, 2.59f);
        if (activeFire is { InRing: false } pit) PushOut(ref p, pit.Site, .9f);
        float travel = Vector2.Distance(Point, p);
        Point = p;
        float ground = World.TileAt(Point)?.Crossing is { } bridge && Height < bridge.Level - .77f
            ? World.Ground(Point) : World.FloorAt(Point);
        float floor = Frozen ? Max(ground, .02f) : ground < -1.15f ? -1.2f : ground;
        if (jump && Grounded && !Swimming) { vertical = 6.2f; Grounded = false; }
        vertical -= 20 * dt;
        Height += vertical * dt;
        if (Height <= floor || Grounded && Height - floor < .7f)
        {
            Height = floor;
            vertical = 0;
            Grounded = true;
        }
        else Grounded = false;
        if (!Swimming) Phase = (Phase + Tau * travel / StrideLength) % Tau;
        if (Fire is { } fire && Vector2.Distance(Point, fire) > 12) activeFire = null;
        if (Tent is { } camp && Vector2.Distance(Point, camp) > 12) { Tent = null; Message("Tent packed."); }
    }

    private static void PushOut(ref Vector2 p, Vector2 center, float radius)
    {
        var d = p - center;
        if (d.LengthSquared() < radius * radius) p = center + (d == Vector2.Zero ? Vector2.UnitX : Vector2.Normalize(d)) * radius;
    }

    public void Camp(bool tent)
    {
        if (Camping != null) return;
        Vector2? existing = tent ? Tent : Fire;
        if (!tent && existing == null)
            existing = World.Props.Where(o => o.Model == "fire0" && Vector2.DistanceSquared(Point, o.Point) <= 4.5f * 4.5f)
                .OrderBy(o => Vector2.DistanceSquared(Point, o.Point)).Select(o => (Vector2?)o.Point).FirstOrDefault();
        float radius = tent ? 2.4f : .85f;
        var p = existing ?? Point + Forward(Yaw) * (radius + 1);
        var task = (tent, existing.HasValue) switch
        {
            (true, false) => CampTask.Pitch,
            (true, true) => CampTask.Pack,
            (false, false) => CampTask.BuildFire,
            (false, true) when Fire == null => CampTask.LightFire,
            (false, true) => CampTask.Douse
        };
        if (Canoe || !Grounded || Swimming || (task == CampTask.LightFire && World.Ground(p) < .08f) ||
            (existing == null && !ClearSite(p, radius, tent ? Fire : Tent)))
        {
            Message("Face a clear, level patch of dry land.");
            return;
        }
        if (task == CampTask.Pitch) TentYaw = Yaw;
        var action = new CampAction(this, task, p);
        if (!ClearApproach(action))
        {
            Message("Move closer with a clear path to camp.");
            return;
        }
        Auto = Sitting = Binoculars = false;
        Speed = 0;
        Notice = "";
        Camping = action;
    }

    private bool ClearSite(Vector2 p, float radius, Vector2? other)
    {
        float h = World.Ground(p);
        if (h < .2f || other is { } site && Vector2.Distance(p, site) < 3.3f) return false;
        if (World.Props.Any(o => o.Radius > 0 && Vector2.Distance(o.Point, p) < o.Radius + radius)) return false;
        for (int i = 0; i < 8; i++)
            if (Abs(World.Ground(p + Forward(i * PI / 4) * radius) - h) > .55f) return false;
        return true;
    }

    private bool ClearApproach(CampAction action)
    {
        Vector2 path = action.Stance - Point;
        bool Blocked(Vector2 center, float radius)
        {
            float t = Math.Clamp(Vector2.Dot(center - Point, path) / Max(.0001f, path.LengthSquared()), 0, 1);
            return Vector2.Distance(Point + path * t, center) < radius;
        }
        if (Tent is { } tent && Blocked(tent, 2.58f) || Fire is { } fire && Blocked(fire, .85f)) return false;
        if (World.Props.Any(o => o.Radius > 0 && !(o.Model == "fire0" && o.Point == action.Site) &&
            Blocked(o.Point, o.Radius + .29f))) return false;
        int steps = (int)Ceiling(path.Length() / .4f);
        for (int i = 1; i <= steps; i++)
            if (World.FloorAt(Point + path * ((float)i / steps)) < 0) return false;
        return true;
    }

    public void Enter()
    {
        if (Camping != null) return;
        if (Canoe) { ToggleBoat(); return; }
        Vector2? closest = World.Props.Where(o => o.Shelter).Select(o => (Vector2?)o.Point).Append(Tent)
            .Where(p => p.HasValue).MinBy(p => Vector2.DistanceSquared(p!.Value, Point));
        if (closest is { } p && Vector2.Distance(Point, p) < 6.2f)
        {
            Auto = false;
            Speed = 0;
            Home = p;
            Panel = Panel.Shelter;
            Journal.Add("Found shelter");
        }
        else Message("Move closer to a tent or cabin.");
    }

    public void ToggleBoat()
    {
        if (Camping != null) return;
        if (Canoe) { Canoe = false; return; }
        if (Frozen) { Message("The lake has frozen."); return; }
        for (int i = 0; i <= 8; i++)
        {
            Vector2 p = Point + Forward(Yaw) * i;
            if (World.Ground(p) > -.8f || World.Ground(p + Forward(Yaw) * 2) > -.1f) continue;
            Point = p;
            Height = vertical = 0;
            Grounded = true;
            Sitting = false;
            Canoe = true;
            Direction = Forward(Yaw);
            Journal.Add("Paddled a canoe");
            return;
        }
        Message("Stand on the shore and face open water.");
    }

    public void StartHunt(string kind)
    {
        Targets.Clear();
        Bird = null;
        Lost = null;
        tracked = null;
        escorting = false;
        focus = 0;
        Hunt = Hunt == kind ? "" : kind;
        if (Hunt == "") return;
        if (kind is "Owl" or "Woodpecker")
        {
            var tree = World.Props.Where(o => o.Radius > 0 && o.Radius < .4f &&
                    (o.Model.StartsWith("oak") || o.Model.StartsWith("birch") || o.Model.StartsWith("pine")))
                .DefaultIfEmpty().MinBy(o => Abs(Vector2.Distance(Point, o.Point) - 31));
            if (tree.Radius == 0) { Hunt = ""; Message("Try a nearby stand of trees."); return; }
            PerchYaw = Atan2(Point.X - tree.Point.X, Point.Y - tree.Point.Y);
            Bird = tree.Position - Forward(PerchYaw).At(0) * .88f + Vector3.UnitY * 2.6f;
            Targets.Add(Bird.Value.Horizontal());
            Message(Night ? "Shine your flashlight on the owl." : "Use binoculars to spot the woodpecker.");
            return;
        }
        if (kind == "Lost hiker")
        {
            var camp = World.Props.Where(o => o.Shelter).DefaultIfEmpty().MinBy(o => Vector2.DistanceSquared(Point, o.Point));
            if (!camp.Shelter) { Hunt = ""; Message("Look for a settlement."); return; }
            rescueCamp = camp.Point;
        }
        if (kind == "Herd")
        {
            tracked = Animals.Where(a => a.Model == "goat").MinBy(a => Vector2.DistanceSquared(Point, a.Point));
            if (tracked == null) { Hunt = ""; Message("No goats nearby."); return; }
            Weather = Weather.Snow;
            for (int i = 1; i <= 3; i++) Targets.Add(Vector2.Lerp(Point, tracked.Point, i / 4f));
            Message("Follow the hoofprints, then observe from 4-10 m.");
            return;
        }
        IEnumerable<Vector2> points = kind switch
        {
            "Camps" => World.Props.Where(p => p.Shelter).Select(p => p.Point),
            "Lost hiker" => World.Props.Where(p => p.Model == "fern0" && Vector2.Distance(Point, p.Point) > 35).Select(p => p.Point),
            _ => World.Props.Where(p => p.Model.StartsWith(kind == "Flowers" ? "flowers" : "mush")).Select(p => p.Point)
        };
        Targets.AddRange(points.OrderBy(p => Vector2.DistanceSquared(p, Point)).Take(kind == "Lost hiker" ? 1 : 3));
        if (Targets.Count == 0) { Message("No targets nearby."); Hunt = ""; }
        else if (kind == "Lost hiker") Lost = Targets[0];
    }

    private void UpdateHunt(float dt)
    {
        if (Waypoint is { } p && Vector2.Distance(p, Point) < 5) { Waypoint = null; Message("Destination reached."); }
        if (Hunt == "") return;
        if (Bird is { } bird)
        {
            if (Night != (Hunt == "Owl")) { StartHunt(Hunt); Message("The bird has flown away."); return; }
            Vector3 delta = bird - Position - Vector3.UnitY * 1.26f;
            Vector3 look = (Forward(Yaw) * Cos(Pitch)).At(-Sin(Pitch));
            bool facing = Vector3.Dot(Vector3.Normalize(delta), look) > .997f;
            bool spotted = Night ? Light && FacingBird(bird) : Binoculars && facing;
            focus = spotted && delta.Length() < 20 ? focus + dt : 0;
            if (focus < .65f) return;
        }
        else if (Lost is { } lost)
        {
            Vector2 delta = Point - lost;
            if (!escorting)
            {
                if (delta.Length() > 2.6f) return;
                escorting = true;
                Targets[0] = rescueCamp;
                Message("Guide the lost hiker back to camp.");
            }
            if (delta.Length() > 1.6f) Lost = lost + Vector2.Normalize(delta) * dt * Min(8, delta.Length() * 2);
            if (Vector2.Distance(Point, rescueCamp) > 5 || Vector2.Distance(lost, rescueCamp) > 6) return;
        }
        else if (tracked is { } goat)
        {
            if (Targets.Count > 0 && Vector2.Distance(Point, Targets[0]) < 2.5f) Targets.RemoveAt(0);
            if (Targets.Count > 0 || Vector2.Distance(Point, goat.Point) is < 4 or > 10) return;
        }
        else
        {
            Targets.RemoveAll(t => Vector2.Distance(t, Point) < (Hunt == "Camps" ? 6 : 2.5f));
            if (Targets.Count != 0) return;
        }
        Message($"{Hunt} complete!");
        Journal.Add(Hunt);
        StartHunt(Hunt);
    }

    public Vector2? HerdLocation => Targets.Count == 0 ? tracked?.Point : null;
}
