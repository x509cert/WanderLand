using System.Numerics;
using Raylib_cs;
using static Raylib_cs.GamepadButton;
using static Raylib_cs.Raylib;

namespace Wanderland;

internal readonly record struct PadFrame(Vector2 Move, Vector2 Look, float Zoom, bool Run, int Buttons)
{
    public bool Pressed(GamepadButton button) => (Buttons & (1 << (int)button)) != 0;
    public bool InUse => Buttons != 0 || Move != default || Look != default || Run || Zoom != 0;

    public static Vector2 Stick(Vector2 raw)
    {
        const float deadZone = .18f;
        float magnitude = raw.Length();
        return magnitude <= deadZone ? default :
            raw / magnitude * ((Math.Min(magnitude, 1) - deadZone) / (1 - deadZone));
    }

    public static PadFrame Read(int index)
    {
        float Axis(GamepadAxis axis) => GetGamepadAxisMovement(index, axis);
        int buttons = 0;
        for (var button = LeftFaceUp; button <= RightThumb; button++)
            if (IsGamepadButtonPressed(index, button)) buttons |= 1 << (int)button;
        var move = Stick(new(Axis(GamepadAxis.LeftX), -Axis(GamepadAxis.LeftY)));
        var look = Stick(new(Axis(GamepadAxis.RightX), Axis(GamepadAxis.RightY)));
        float zoom = (Axis(GamepadAxis.RightTrigger) - Axis(GamepadAxis.LeftTrigger)) * .5f;
        return new(move, look, Math.Abs(zoom) > .08f ? zoom : 0, IsGamepadButtonDown(index, RightTrigger1), buttons);
    }

    public void Orbit(Game game, float dt)
    {
        Vector2 delta = Look * ((.32f + .68f * Look.Length()) * (game.Binoculars ? .71f : 2.65f) * dt);
        game.Yaw -= delta.X;
        game.Pitch = Math.Clamp(game.Pitch + delta.Y * .74f, -1.45f, 1.35f);
        game.Distance = Math.Clamp(game.Distance - Zoom * 7 * dt, 2.5f, 16);
    }
}

internal sealed class TrailPad
{
    private int index = -1;
    private Vector2 held;
    private float repeat;
    public bool Active { get; private set; }

    public PadFrame Poll(Game game)
    {
        if (index >= 0 && !IsGamepadAvailable(index))
        {
            if (Active) { game.Auto = false; game.Message("Controller disconnected. Keyboard and mouse available."); }
            Active = false;
            index = -1;
        }
        if (index < 0)
            for (int i = 0; i < 4; i++)
                if (IsGamepadAvailable(i)) { index = i; Active = true; break; }
        if (index < 0 || !IsWindowFocused()) return default;
        var frame = PadFrame.Read(index);
        if (GetKeyPressed() != 0 || GetMouseDelta().LengthSquared() > 2 ||
            GetMouseWheelMove() != 0 || IsMouseButtonPressed(MouseButton.Left)) Active = false;
        else if (frame.InUse) Active = true;
        return frame;
    }

    public Vector2 Navigate(PadFrame frame, float dt)
    {
        if (frame.Pressed(LeftFaceDown)) return Vector2.UnitY;
        if (frame.Pressed(LeftFaceUp)) return -Vector2.UnitY;
        if (frame.Pressed(LeftFaceRight)) return Vector2.UnitX;
        if (frame.Pressed(LeftFaceLeft)) return -Vector2.UnitX;
        var axis = frame.Move;
        Vector2 direction = axis.LengthSquared() < .25f ? default :
            Math.Abs(axis.X) > Math.Abs(axis.Y) ? new(Math.Sign(axis.X), 0) : new(0, -Math.Sign(axis.Y));
        if (direction == held && (repeat -= dt) > 0) return default;
        repeat = direction == held ? .13f : .38f;
        held = direction;
        return direction;
    }
}
