using System.Numerics;
using static System.MathF;
using static Wanderland.Coordinates;

namespace Wanderland;

internal enum CampTask { Pitch, Pack, BuildFire, LightFire, Douse }

internal sealed class CampAction
{
    public readonly CampTask Task;
    public readonly Vector2 Site, Stance, Anchor;
    public readonly float Facing, CameraTurn;
    private readonly Vector2 start;
    private readonly float initialFacing, approach, duration;
    private float elapsed;

    public CampAction(Game game, CampTask task, Vector2 site)
    {
        Task = task;
        Site = site;
        start = game.Point;
        initialFacing = game.Facing;
        Vector2 delta = site - start;
        Facing = delta == Vector2.Zero ? game.Facing : Atan2(delta.X, delta.Y);
        CameraTurn = Angle(Facing - PI - game.Yaw + .96f);
        Vector2 outward = Forward(Facing);
        float distance = 1.17f;
        if (IsTent)
        {
            // Fold toward the edge the hiker is standing at, even after walking around the tent.
            float angle = Facing - game.TentYaw;
            Vector2 local = Forward(angle);
            float edge = 1 / Max(Abs(local.X) / 1.55f, Abs(local.Y) / 1.88f);
            Anchor = local * edge;
            distance = Max(2.62f, edge + .73f);
        }
        Stance = site + outward * distance;
        approach = Max(.36f, Vector2.Distance(start, Stance) / 2.3f);
        duration = task switch { CampTask.BuildFire => 4.2f, CampTask.LightFire => 2.3f, CampTask.Douse => 3.1f, _ => 3.8f };
    }

    private static float Angle(float a) => Atan2(Sin(a), Cos(a));

    public bool IsTent => Task is CampTask.Pitch or CampTask.Pack;
    public float Progress => Math.Clamp((elapsed - approach) / duration, 0, 1);
    public float View => Ease(0, approach + .45f, elapsed) * (1 - Ease(.80f, 1, Progress));
    public float Unfold => Task == CampTask.Pack ? 1 - Progress : Progress;
    public float Rise => Ease(.45f, .78f, Unfold);
    public float Work => Ease(0, .21f, Unfold) * (1 - Ease(.79f, 1, Unfold));
    public float Crouch => IsTent ? Work * (1 - Rise) : Work;
    public float Logs => 5 * Math.Clamp((Progress - .18f) / .5f, 0, 1);
    public float Hearth => Task == CampTask.Douse ? 1 - Ease(.72f, .94f, Progress) : Ease(.09f, .21f, Progress);
    public float Pour => Ease(.24f, .39f, Progress) * (1 - Ease(.63f, .78f, Progress));
    public float Heat => Task switch
    {
        CampTask.LightFire => Ease(.44f, .68f, Progress),
        CampTask.Douse => 1 - Ease(.39f, .65f, Progress),
        _ => Ease(.69f, .85f, Progress)
    };

    public void Advance(Game game, float dt)
    {
        elapsed += dt;
        float walk = Ease(0, approach, elapsed);
        Vector2 point = Vector2.Lerp(start, Stance, walk);
        float travel = Vector2.Distance(game.Point, point);
        game.Point = point;
        game.Height = game.World.FloorAt(point);
        game.Speed = dt > 0 ? travel / dt : 0;
        game.Phase += Tau * travel / game.StrideLength;
        game.Facing = initialFacing + Angle(Facing - initialFacing) * Ease(0, Min(.38f, approach), elapsed);
    }
}
