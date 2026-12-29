using Godot;

namespace DmGame.World;

/// <summary>A part of a prop that turns for ever about its own Z or Y axis: a waterwheel, a millstone.</summary>
public partial class Spinner : Node3D
{
    /// <summary>Radians a second.</summary>
    public float Speed = 0.5f;
    public bool AboutY;

    public override void _Process(double delta)
    {
        if (AboutY) RotateObjectLocal(Vector3.Up, Speed * (float)delta);
        else RotateObjectLocal(Vector3.Back, Speed * (float)delta);
    }
}
