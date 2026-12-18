using System.Numerics;
using static System.MathF;
using static System.Numerics.Matrix4x4;
using static Wanderland.Coordinates;

namespace Wanderland;

internal sealed class AnimalPose(IReadOnlyDictionary<string, Part> parts)
{
    public readonly List<(string Name, Matrix4x4 Transform)> Bones = new(560);

    private Matrix4x4 Joint(string name, Matrix4x4 rotation, Matrix4x4 parent)
    {
        var pivot = parts[name].Pivot;
        var transform = CreateTranslation(-pivot) * rotation * CreateTranslation(pivot) * parent;
        Bones.Add((name, transform));
        return transform;
    }

    public void Solve(Game game)
    {
        Bones.Clear();
        foreach (var animal in game.Animals)
            if (Vector2.DistanceSquared(game.Point, animal.Point) < 96 * 96) Pose(game, animal);
        if (game.Pet is { } pet) Pose(game, pet);
        Birds(game);
    }

    private void Pose(Game game, Animal a)
    {
        string id = a.Model;
        float time = game.Time + a.Offset, beat = Tau * a.Phase;
        if (id == "trout")
        {
            float wave = beat + time * 2.4f;
            var fish = CreateRotationY(a.Heading + .09f * Sin(wave)) *
                CreateTranslation(a.Point.At(-.46f + .086f * Sin(time * 1.4f)));
            Bones.Add((id, fish));
            Joint("trout.fin", CreateRotationY(.52f * Sin(wave - .9f)), fish);
            for (int i = 0; i < 2; i++)
                Joint("trout.flipper" + i, CreateRotationZ((i == 0 ? -1 : 1) * (.26f + .28f * Sin(wave))), fish);
            return;
        }

        bool rabbit = id == "rabbit", grazer = id is "deer" or "goat" or "kid" or "babyGoat";
        float swim = a.Pet ? game.DogSwim : 0;
        float walk = Ease(.01f, .39f, a.Speed), run = a.Run * (1 - swim);
        float bound = rabbit ? walk : id == "babyGoat" ? Max(run, .82f * walk) : run;
        float height = parts[id + ".leg0"].Pivot.Y;
        float breath = Sin(time * (rabbit ? 5.7f : id == "deer" ? 2.3f : 3.2f));
        float browse = (1 - swim) * (1 - walk) * Ease(-.38f, .55f, Sin(time * .91f));
        float flight = bound * Max(0, -Sin(beat));
        float bounce = flight * (rabbit ? .14f : id == "babyGoat" ? .105f : height * .22f) + height * walk * .022f * Sin(beat * 2);
        if (rabbit) bounce -= .067f * (1 - walk);
        bounce = float.Lerp(bounce, .013f * Sin(beat * 2 - .5f), swim);
        Vector2 forward = -Forward(a.Heading);
        float ground = float.Lerp(Floor(game, a.Point), -height - .052f, swim);
        float half = parts[id + ".leg2"].Pivot.Z;
        float grade = Atan2(Floor(game, a.Point + forward * half) - Floor(game, a.Point - forward * half), half * 2);
        float slope = float.Lerp(-Math.Clamp(grade, -.55f, .55f), -.11f + .024f * Cos(beat * 2), swim);
        float tilt = slope + .16f * bound * Cos(beat) + (grazer ? .13f : .06f) * browse;
        if (rabbit) tilt -= .23f * (1 - walk) * (1 - browse);
        var root = CreateRotationY(a.Heading) * CreateTranslation(a.Point.At(ground));
        var spine = new Vector3(0, height, 0);
        var body = CreateScale(1, 1 + .016f * breath, 1, spine) * CreateRotationX(tilt, spine) *
            CreateRotationZ((.035f * walk + .056f * swim) * Sin(beat), spine) * CreateTranslation(0, bounce, 0);
        Bones.Add((id, body * root));

        float sniff = id == "babyGoat" ? 1.31f : grazer ? 1.76f : rabbit ? .45f : a.Pet ? 1.22f : 1.06f;
        float nod = sniff * browse + .18f * run - .09f * bound * Cos(beat) + .025f * breath;
        nod = float.Lerp(nod, -.17f - .03f * Sin(beat * 2), swim);
        float glance = .44f * Sin(time * 1.21f) * (1 - walk) * (1 - browse);
        if (a.Pet)
        {
            var delta = game.Point - a.Point;
            float angle = Atan2(delta.X, delta.Y) - a.Heading;
            glance = .81f * Sin(angle) * (1 - walk) + .08f * Sin(time);
        }
        var head = Joint(id + ".neck", CreateFromYawPitchRoll(glance * (a.Pet ? .5f : 1), nod, 0), body * root);
        if (a.Pet)
        {
            head = Joint(id + ".head", CreateFromYawPitchRoll(glance * .5f, .31f * browse - .07f,
                .083f * (1 - walk) * Sin(time * 1.4f)), head);
            if (!a.Cat)
            {
                float pant = (.12f + .88f * walk) * (1 - browse) * (1 - swim);
                var jaw = Joint(id + ".mouth", CreateRotationX((.27f + .055f * Sin(time * 11)) * pant), head);
                if (pant > .36f) Joint(id + ".tongue", CreateScale(1, 1, .63f + .37f * pant), jaw);
            }
        }
        Blink(id, head, time);
        for (int i = 0; i < 2; i++)
        {
            float twitch = Ease(.94f, 1, Sin(time * 2.67f + i * 2.13f));
            bool drop = id is "labrador" or "bernese";
            float back = drop ? .23f * walk * Cos(beat * 2) : -.18f - (rabbit ? 1.06f : .37f) * run;
            float spread = id switch
            {
                "goat" or "kid" => -1.12f,
                "babyGoat" => -1.46f + .22f * walk * Sin(beat),
                "deer" => -.81f,
                _ => drop ? .19f : -.28f
            };
            Joint(id + ".ear" + i, CreateFromYawPitchRoll(0, back - .3f * twitch,
                (i == 0 ? -1 : 1) * (spread - .21f * twitch)), head);
        }
        float tail = id switch
        {
            "goat" or "kid" or "babyGoat" => .86f,
            "fox" => -.58f + .58f * run,
            "husky" => -.08f,
            _ when a.Cat => -.23f - .59f * run,
            _ => .11f + .54f * walk
        };
        float wag = a.Pet && !a.Cat ? .51f * Sin(time * 6.5f) : .25f * Sin(time * 2.4f);
        wag = float.Lerp(wag, .19f * Sin(beat - .6f), swim);
        Joint(id + ".tail", CreateFromYawPitchRoll(wag, tail + .13f * walk * Sin(beat), 0), body * root);
        for (int i = 0; i < 4; i++)
            Leg(game, a, i, root, body, walk, bound, flight, slope, swim);
    }

    private static float Floor(Game game, Vector2 point) =>
        Max(game.Frozen ? .02f : -.25f, game.World.FloorAt(point));

    private void Blink(string id, Matrix4x4 parent, float time)
    {
        float open = Ease(.02f, .14f, Abs(Sin(time * .81f + .2f * Sin(time * 2))));
        Joint(id + ".eyes", CreateScale(1, .05f + .95f * open, 1), parent);
    }

    private void Leg(Game game, Animal a, int i, Matrix4x4 root, Matrix4x4 body,
        float walk, float bound, float flight, float slope, float swim)
    {
        string leg = a.Model + ".leg" + i, shin = a.Model + ".shin" + i, paw = a.Model + ".paw" + i;
        Vector3 bind = parts[leg].Pivot, knee = parts[shin].Pivot, foot = parts[paw].Pivot;
        float height = bind.Y, stride = a.Stride;
        bool front = i >= 2;
        float trot = a.Pet ? Ease(.9f, 2.9f, a.Speed) : 0;
        float walkLag = (i % 2) * .5f + (front ? .24f + .26f * trot : 0);
        float leapLag = (i % 2) * (a.Model == "rabbit" ? .024f : .08f) + (front ? .27f : 0);
        float phase = (a.Phase + 1 - float.Lerp(walkLag, leapLag, bound)) % 1;
        float stance = Min(float.Lerp(.59f, .22f, bound), height * 1.12f / stride);
        float swing = Ease(stance, 1, phase);
        float lift = Sin(PI * swing) * walk;
        // In stance the paw moves back exactly as fast as the body advances.
        float stroke = stride * (phase < stance ? .5f * stance - phase : stance * (swing - .5f)) * walk;
        float z = stroke + (front ? .06f : -.08f) * height;
        Vector3 target = Vector3.Transform(bind + Vector3.UnitZ * z, root);
        float sole = height * (a.Pet ? .061f : a.Model is "fox" or "rabbit" ? .091f : .048f);
        float floor = Floor(game, target.Horizontal()) - root.Translation.Y;
        float end = floor + sole + height * (lift * (.18f + .25f * bound) + .36f * flight);
        if (swim > 0)
        {
            // Opposite paws pull down and back, then curl under the chest to recover.
            float cycle = Tau * a.Phase + (i % 2) * PI + (front ? 0 : PI + .42f);
            float pull = Sin(cycle);
            float paddle = height * ((front ? .18f : -.25f) + (front ? .55f : .4f) * Cos(cycle));
            z = float.Lerp(z, paddle, swim);
            stroke = float.Lerp(stroke, paddle, swim);
            end = float.Lerp(end, height * (.38f - .25f * pull), swim);
            lift = float.Lerp(lift, .5f - .5f * pull, swim);
        }
        float upper = bind.Y - knee.Y, lower = knee.Y - foot.Y;
        string ankle = a.Model + ".ankle" + i;
        float hock = 0;
        if (a.Pet)
        {
            // Dogs and cats have an extra segment between the hock and toes.
            var joint = parts[ankle].Pivot;
            lower = knee.Y - joint.Y;
            Vector3 offset = foot - joint;
            if (front)
            {
                lower += offset.Length();
                hock = Atan2(offset.Z, -offset.Y);
            }
            else
            {
                hock = -.21f - stroke * 1.6f + .23f * lift;
                offset = Vector3.Transform(offset, CreateRotationX(hock));
                z -= offset.Z;
                end -= offset.Y;
            }
        }
        var hip = Vector3.Transform(bind, body);
        float reach = upper + lower;
        float support = Sqrt(Max(0, reach * reach - z * z));
        float down = Math.Clamp(hip.Y - end, height * .12f, Max(height * .12f, support));
        float bend = Acos(Math.Clamp((down * down + z * z - upper * upper - lower * lower) / (2 * upper * lower), -1, 1));
        // Pets have a separate hock; the wildlife mesh combines it with the lower leg.
        if (front == a.Pet) bend = -bend;
        float thigh = -Atan2(z, down) - Atan2(lower * Sin(bend), upper + lower * Cos(bend));
        var anchor = CreateTranslation(0, end + down - height, 0) * root;
        var top = Joint(leg, CreateRotationX(thigh), anchor);
        var bottom = Joint(shin, CreateRotationX(bend), top);
        float angle = thigh + bend;
        if (a.Pet)
        {
            if (!front) hock -= angle;
            bottom = Joint(ankle, CreateRotationX(hock), bottom);
            angle += hock;
        }
        Joint(paw, CreateRotationX(slope + .58f * lift - angle), bottom);
    }

    private void Birds(Game game)
    {
        for (int i = 0; i < 4; i++)
        {
            float t = game.Time + i * 10.8f, angle = game.Time * .12f + i * 1.3f;
            float flap = Ease(.12f, .72f, Sin(t * .93f)), beat = t * 13;
            Vector2 point = game.Point - new Vector2(Cos(angle), Sin(angle)) * 42;
            var bird = CreateFromYawPitchRoll(PI - angle, .045f * Cos(t), -.22f) *
                CreateTranslation(point.At(game.Height + 23 + i * 2 + .15f * flap * Cos(beat)));
            Bones.Add(("hawk", bird));
            Joint("hawk.rudder", CreateRotationX(.12f * Sin(t)), bird);
            for (int j = 0; j < 2; j++)
            {
                float side = j == 0 ? -1 : 1;
                var wing = Joint("hawk.wing" + j, CreateRotationZ(side * (.12f + flap * .57f * Sin(beat))), bird);
                Joint("hawk.tip" + j, CreateRotationZ(side * (.04f + flap * .42f * Sin(beat - 1.1f))), wing);
            }
        }
        if (game.Bird is not { } p) return;
        float time = game.Time;
        var perch = CreateRotationY(game.PerchYaw) * CreateTranslation(p);
        if (game.Hunt == "Owl")
        {
            Bones.Add(("owl", perch));
            var head = Joint("owl.head", CreateFromYawPitchRoll(1.03f * Tanh(3 * Sin(time * .83f)),
                .12f * Sin(time * 1.53f), .11f * Cos(time)), perch);
            Blink("owl", head, time);
        }
        else
        {
            float peck = Ease(.2f, .6f, Sin(time * 1.78f)) * (.5f + .5f * Sin(time * 39));
            Joint("woodpecker", CreateRotationX(-.32f * peck), perch);
        }
    }
}
