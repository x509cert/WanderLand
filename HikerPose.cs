using System.Numerics;
using static System.MathF;
using static System.Numerics.Matrix4x4;
using static Wanderland.Coordinates;

namespace Wanderland;

internal readonly record struct Beam(Vector3 Origin, Vector3 Direction);

// Joints are baked in the same bind pose. Solve once so shadows, the visible
// model and the light emitter all use the same transforms for the frame.
internal sealed class HikerPose(IReadOnlyDictionary<string, Part> parts)
{
    public readonly List<(string Name, Matrix4x4 Transform)> Bones = new(22);
    public Beam Torch { get; private set; }
    public int Build { get; private set; }
    public Vector3[] Hands { get; } = new Vector3[2];

    private Matrix4x4 Joint(string name, Matrix4x4 rotation, Matrix4x4 parent)
    {
        Vector3 pivot = parts[name].Pivot;
        Matrix4x4 matrix = CreateTranslation(-pivot) * rotation * CreateTranslation(pivot) * parent;
        Bones.Add((name, matrix));
        return matrix;
    }

    public void Solve(Game game, Vector3 position, float facing, bool companion = false)
    {
        Bones.Clear();
        Torch = default;
        Build = companion ? 1 - game.Build : game.Build;
        string id = Build == 0 ? "hiker0" : "hiker1";
        var camp = companion ? null : game.Camping;
        float work = camp?.Work ?? 0, crouch = camp?.Crouch ?? 0;
        float lift = camp is { IsTent: true } ? camp.Rise : 0;
        float place = camp is { Task: CampTask.BuildFire } ? Cos(Tau * camp.Logs) : 0;
        float seat = companion ? 0 : game.Seat * game.Seat * (3 - 2 * game.Seat);
        float brace = Sin(seat * PI);
        bool swim = !companion && game.Swimming;
        var stroke = game.Stroke;
        float air = companion ? 0 : game.Airborne;
        float stride = companion || seat > 0 ? 0 : swim ? 1 : Ease(0, .52f, game.Speed) * (1 - air);
        float run = swim ? 0 : stride * game.RunBlend;
        float t = game.Time + (companion ? 1.9f : 0);
        float breath = Sin(t * 1.86f);
        float beat = swim ? 0 : Cos(game.Phase) * stride;
        float rest = (1 - stride) * (1 - seat) * (1 - air) * (1 - work);
        float weight = rest * Tanh(1.6f * Sin(t * .67f));
        float transfer = swim ? 0 : stride * Sin(game.Phase - .18f);
        float sway = .023f * weight - (.037f - .019f * run) * transfer;
        float bob = float.Lerp(.009f - stride * (.064f + .035f * Cos(game.Phase * 2 - .33f)),
            -.028f - .091f * Cos(game.Phase * 2 - 1.32f), run);
        bob = float.Lerp(bob, game.Canoe ? -.58f : -.78f, seat);
        if (swim) bob = -position.Y - 1.38f + .28f * stroke.Effort + .045f * stroke.Pull - .036f * stroke.Kick;
        var heading = CreateRotationY(facing);
        bob -= .44f * crouch;
        var root = CreateTranslation(sway, bob, -.22f * brace + .075f * work) * heading * CreateTranslation(position);
        Span<BootTarget> targets = stackalloc BootTarget[2];
        if (!swim && (companion || !game.Canoe))
        {
            float lower = 0;
            for (int i = 0; i < 2; i++)
            {
                float phase = (game.Phase / Tau + i * .5f) % 1;
                var target = targets[i] = Plant(game, root, id, i, phase, stride, run, seat, crouch, sway);
                // Lower the pelvis over a downhill foot instead of straightening
                // the knee and leaving the boot suspended above the trail.
                float support = Sqrt(Max(0, .877f * .877f - target.Reach * target.Reach - sway * sway));
                float contact = 1 - Ease(.0f, .12f, Min(Max(phase - target.Stance, 0), 1 - phase));
                lower = Max(lower, (target.Drop - support) * contact);
            }
            lower = Min(.16f, lower) * stride * (1 - run);
            root.M42 -= lower;
            for (int i = 0; i < 2; i++) targets[i] = targets[i] with { Drop = targets[i].Drop - lower };
        }
        var pelvis = CreateFromYawPitchRoll(beat * .09f, swim ? .64f + .77f * stroke.Effort : 0, -.05f * transfer);
        Bones.Add((id, CreateTranslation(0, -.95f, 0) * pelvis * CreateTranslation(0, .95f, 0) * root));

        float lean = swim ? float.Lerp(.66f, 1.375f, stroke.Effort) - (.12f + .22f * stroke.Effort) * stroke.Pull :
            .045f + .012f * breath + .04f * stride + .18f * run + .48f * brace + .07f * seat;
        float twist = swim ? 0 : -(.095f + run * .065f) * stride * Cos(game.Phase - .16f) - .04f * weight;
        float pullBack = camp?.Task switch
        {
            CampTask.BuildFire => Ease(.66f, .75f, camp.Progress),
            CampTask.LightFire => Ease(.41f, .57f, camp.Progress),
            _ => 0
        };
        lean += crouch * (camp?.Task == CampTask.Douse ? .48f : .91f + place * .07f - .48f * pullBack);
        twist += crouch * .14f * Sin(PI * (camp?.Logs ?? 0));
        if (!companion && game.Canoe) twist = .29f * Sin(game.Phase);
        var torso = Joint(id + ".torso", CreateFromYawPitchRoll(twist, lean, -sway) *
            CreateTranslation(0, .005f * breath, 0), root);
        float packLift = swim ? .009f * Sin(stroke.Phase * Tau) : (.012f + .014f * run) * stride * Sin(game.Phase * 2 - .6f);
        var pack = Joint(id + ".pack", CreateTranslation(0, packLift, 0), torso);

        float scan = .19f * rest * Tanh(1.4f * Sin(t * .61f) + .6f * Sin(t * 1.59f));
        float look = game.Panel == Panel.Hiker ? .18f : scan;
        var head = Joint(id + ".head", CreateFromYawPitchRoll(look - twist * .72f,
            swim ? -.68f - .35f * stroke.Pull * stroke.Effort : -.78f * lean + .017f * breath + .46f * crouch - .37f * work * lift,
            .74f * sway + .016f * rest * Sin(t)), torso);
        if (Build == 1)
            Joint(id + ".tail", swim ? CreateFromYawPitchRoll(0, .6f, .09f * Sin(stroke.Phase * Tau)) :
                CreateFromYawPitchRoll(.09f * beat, .04f + .21f * stride + .09f * beat,
                .04f * breath + .24f * stride * Sin(game.Phase - .6f)), head);
        var hat = CreateTranslation(parts[id + ".head"].Pivot - parts["hiker0.head"].Pivot) * head;
        Bones.Add((Game.Hats[game.Hat], hat));
        if (game.Glasses) Bones.Add(("shades", hat));
        if (swim)
        {
            if (game.Tent == null) Bones.Add((id + ".roll", pack));
            Swim(id, stroke, root, torso, lean);
            return;
        }

        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1;
            float drive = -side * stride * Cos(game.Phase - .19f);
            float arm = .14f + .36f * drive + .028f * breath + .055f * side * rest;
            float elbow = -.34f - stride * .12f + .17f * drive - .065f * side * transfer;
            arm = float.Lerp(arm, .21f - side * .91f * Cos(game.Phase + .91f), run);
            elbow = float.Lerp(elbow, -1.41f - .22f * drive, run);
            arm = float.Lerp(float.Lerp(arm, -.65f, air), -.55f + side * twist, seat) - brace * .94f;
            elbow = float.Lerp(float.Lerp(elbow, -.72f, air), -.82f, seat);
            if (camp != null)
            {
                float reach = float.Lerp(-.35f, -2.22f, lift * lift);
                float bend = -.42f;
                if (camp.IsTent && i == 1)
                {
                    float unstrap = Ease(0, .07f, camp.Unfold) * (1 - Ease(.09f, .21f, camp.Unfold));
                    arm = float.Lerp(arm, -2.7f, unstrap);
                    elbow = float.Lerp(elbow, -1.78f, unstrap);
                }
                if (camp.Task == CampTask.BuildFire)
                {
                    float fetch = (.5f - .5f * place) * (.5f + side * .5f * Sin(PI * camp.Logs));
                    reach = -.58f + .83f * fetch + .63f * pullBack;
                    bend -= 1.3f * fetch + .82f * pullBack;
                }
                if (camp.Task == CampTask.LightFire)
                {
                    reach = i == 0 ? -.62f + .68f * pullBack : .12f;
                    bend = i == 0 ? -.46f - .84f * pullBack : -1.12f;
                }
                if (camp.Task == CampTask.Douse)
                {
                    reach = i == 0 ? -.53f - .69f * camp.Pour : -.23f;
                    bend = i == 0 ? -1.12f + .67f * camp.Pour : -.71f;
                }
                arm = float.Lerp(arm, reach - lean, work);
                elbow = float.Lerp(elbow, bend, work);
            }
            bool holding = !companion && game.Light && camp == null && i == 0;
            if (holding)
            {
                arm = -.76f - .14f * run + .045f * beat;
                elbow = -2.03f - .046f * beat;
            }
            float spread = holding ? 0 : side * stride * (.052f + .063f * run);
            var upper = Joint(id + ".shoulder" + i, CreateRotationX(arm) * CreateRotationZ(spread), torso);
            var lower = Joint(id + ".elbow" + i, CreateRotationX(elbow), upper);
            string wrist = id + ".wrist" + i;
            Hands[i] = Vector3.Transform(parts[wrist].Pivot + new Vector3(0, -.08f, 0), lower);
            if (!holding)
            {
                Joint(wrist, CreateFromYawPitchRoll(-side * (.14f + run * .32f),
                    .08f * drive - .07f + run * .17f, -.08f * side), lower);
                continue;
            }

            // The closed grip is wrist-local with the barrel on its -Z axis.
            // Compensate for arm swing and torso twist without using camera yaw.
            Vector3 hand = Vector3.Transform(parts[wrist].Pivot, lower);
            var grip = CreateRotationX(-PI + game.TorchPitch) * heading * CreateTranslation(hand);
            Bones.Add(("grip", grip));
            Bones.Add(("grip.lens", grip));
            Torch = new(Vector3.Transform(parts["grip.lens"].Pivot, grip),
                Vector3.TransformNormal(-Vector3.UnitZ, grip));
        }

        string roll = id + ".roll";
        if (camp is { IsTent: true })
        {
            float u = camp.Unfold;
            if (u < .30f)
            {
                var pivot = parts[roll].Pivot;
                var center = Vector3.Transform(pivot, pack);
                var hands = (Hands[0] + Hands[1]) * .5f;
                float grab = Ease(.07f, .21f, u);
                center = Vector3.Lerp(center, hands, grab) + Vector3.TransformNormal(
                    new Vector3(.43f, .26f, .23f) * Sin(grab * PI), heading);
                var edge = camp.Site + Forward(camp.Facing) * camp.Anchor.Length();
                center = Vector3.Lerp(center, edge.At(game.World.Ground(edge) + .1f), Ease(.20f, .28f, u));
                Bones.Add((roll, CreateTranslation(-pivot) * CreateScale(1 - Ease(.24f, .30f, u)) *
                    heading * CreateTranslation(center)));
            }
        }
        else if (companion || game.Tent == null) Bones.Add((roll, pack));

        for (int i = 0; i < 2; i++)
        {
            float thigh, knee, ankle, bank = 0;
            if (!companion && game.Canoe)
            {
                thigh = -1.79f;
                knee = 1.06f;
                ankle = .42f;
            }
            else
            {
                (thigh, knee, ankle, bank) = Step(targets[i], run, sway);
                thigh = float.Lerp(thigh, i == 0 ? -.2f : -.9f, air);
                knee = float.Lerp(knee, i == 0 ? .5f : 1.2f, air);
                ankle = float.Lerp(ankle, .18f, air);
            }
            var hip = Joint(id + ".hip" + i, CreateRotationX(thigh) * CreateRotationZ(bank), root);
            var shin = Joint(id + ".knee" + i, CreateRotationX(knee), hip);
            Joint(id + ".foot" + i, CreateRotationX(ankle + thigh + knee) * CreateRotationZ(-bank) *
                CreateRotationX(-thigh - knee), shin);
        }
    }

    private void Swim(string id, Breaststroke stroke, Matrix4x4 root, Matrix4x4 torso, float lean)
    {
        // Set each segment's direction in the swimmer's frame, keeping its pivot
        // attached to the previous segment as the chest rises to breathe.
        Matrix4x4 Segment(string name, Matrix4x4 direction, Matrix4x4 parent)
        {
            Vector3 pivot = parts[name].Pivot;
            Vector3 anchor = Vector3.Transform(pivot, parent);
            Matrix4x4 transform = CreateTranslation(-pivot) * direction * root;
            transform.Translation += anchor - root.Translation;
            Bones.Add((name, transform));
            return transform;
        }

        float power = stroke.Effort, pull = stroke.Pull, sweep = stroke.Sweep, gather = stroke.Gather;
        float recover = stroke.Recovery, kick = stroke.Kick;
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1;
            float spread = float.Lerp(.23f, -.31f, power) + 1.32f * sweep + .34f * gather;
            float arm = float.Lerp(-1.26f, lean - 2.91f, power) + (1.12f + .7f * power) * pull;
            var upper = Segment(id + ".shoulder" + i, CreateRotationZ(side * spread) * CreateRotationX(arm), torso);
            float fold = -.29f + .86f * sweep - .98f * gather;
            var lower = Segment(id + ".elbow" + i, CreateRotationZ(side * fold) *
                CreateRotationX(-1.53f + .65f * sweep - .26f * gather), upper);
            string wrist = id + ".wrist" + i;
            var hand = Joint(wrist, CreateFromYawPitchRoll(side * .19f, .32f * sweep, side * .29f * gather), lower);
            Hands[i] = Vector3.Transform(parts[wrist].Pivot + new Vector3(0, -.08f, 0), hand);

            float thigh = float.Lerp(.48f, 1.48f, power) - .87f * recover;
            var hip = Joint(id + ".hip" + i, CreateRotationZ(side * (.34f * recover + .22f * kick)) *
                CreateRotationX(thigh), root);
            float shin = thigh + .11f + 1.74f * recover;
            var knee = Segment(id + ".knee" + i, CreateRotationZ(side * (.14f * recover + .58f * kick)) *
                CreateRotationX(shin), hip);
            Segment(id + ".foot" + i, CreateRotationX(shin + .95f - .91f * recover) *
                CreateRotationY(side * (.78f * recover + .29f * kick)), knee);
        }
    }

    private readonly record struct BootTarget(float Phase, float Stance, float Reach, float Drop, float Roll);

    private BootTarget Plant(Game game, Matrix4x4 root, string id, int i,
        float phase, float stride, float run, float seat, float crouch, float sway)
    {
        // Slide the stance foot back at travel speed. Swing it forward along
        // a raised arc, solving the two 44 cm leg segments for the ankle.
        float stance = Min(.56f - .35f * run, .875f / game.StrideLength);
        float swing = Max(0, (phase - stance) / (1 - stance));
        float arc = swing * swing * (3 - 2 * swing);
        float lift = Sin(PI * swing) * stride;
        // Match the boot's backward velocity at both ends of the swing.
        float reach = (arc - phase + stance * .5f) * game.StrideLength;
        float walking = stride * (1 - run);
        float heel = Ease(.37f, .57f, phase) * (1 - Ease(.61f, .84f, phase));
        float strike = 1 - Ease(0, .105f, Min(phase, 1 - phase));
        float rocker = walking * (.48f * heel - .21f * strike);
        float pivot = rocker > 0 ? .205f : -.073f;
        float rise = pivot * Sin(rocker) - .086f * (1 - Cos(rocker));
        reach = float.Lerp(i == 0 ? -.045f : .045f, reach - .042f - .053f * run, stride);
        reach += pivot * (1 - Cos(rocker)) + .086f * Sin(rocker);
        reach = float.Lerp(reach, i == 0 ? .825f : .86f, seat * seat) + .22f * Sin(seat * PI);
        reach = float.Lerp(reach, i == 0 ? -.52f : .33f, crouch);
        Vector3 hip = Vector3.Transform(parts[id + ".hip" + i].Pivot, root);
        Vector2 ahead = Vector3.TransformNormal(Vector3.UnitZ, root).Horizontal();
        Vector2 foot = hip.Horizontal() + ahead * reach - new Vector2(ahead.Y, -ahead.X) * sway;
        float Floor(Vector2 p) => Max(game.Frozen ? .02f : -1.2f, game.World.FloorAt(p));
        float ground = Floor(foot);
        float grade = Math.Clamp((Floor(foot + ahead * .16f) - ground) / .16f, -.5f, .5f);
        float drop = Math.Clamp(hip.Y - ground - .087f, .57f * (1 - seat - crouch), 1.08f)
            - rise - lift * (.126f + .19f * run);
        float roll = rocker + run * lift - Atan(grade) * (1 - lift) - .84f * seat;
        if (i == 0) roll += 1.35f * crouch;
        return new(phase, stance, reach, drop, roll);
    }

    private static (float Thigh, float Knee, float Ankle, float Bank) Step(BootTarget target, float run, float sway)
    {
        var (phase, stance, reach, drop, roll) = target;
        float bank = Atan2(-sway, Max(.15f, drop));
        drop /= Cos(bank);
        float knee = 2 * Acos(Math.Clamp(float.Hypot(reach, drop) / .88f, 0, 1));
        float thigh = -Atan2(reach, drop) - knee * .5f;
        if (run > 0 && phase > stance)
        {
            // During running flight the heel folds behind the thigh before
            // the knee drives forward. Blend back into terrain contact at landing.
            ReadOnlySpan<Vector4> flight =
            [
                new(.21f, .24f, .78f, .73f), new(.32f, .28f, 1.62f, 1.34f),
                new(.47f, -.15f, 2.15f, 1.48f), new(.61f, -.91f, 2.05f, 1.02f),
                new(.74f, -1.29f, 1.58f, .29f), new(.86f, -1.07f, .79f, -.06f),
                new(.94f, -.76f, .39f, -.23f), new(1, -.57f, .26f, -.12f)
            ];
            int next = 1;
            while (flight[next].X < phase) next++;
            var a = flight[next - 1];
            var b = flight[next];
            var pose = Vector4.Lerp(a, b, (phase - a.X) / (b.X - a.X));
            float fade = Min(1, Min(phase - stance, 1 - phase) / .07f);
            float weight = run * fade * fade * (3 - 2 * fade);
            thigh = float.Lerp(thigh, pose.Y, weight);
            knee = float.Lerp(knee, pose.Z, weight);
            roll = float.Lerp(roll, pose.W, weight);
        }
        return (thigh, knee, roll - thigh - knee, bank);
    }
}
