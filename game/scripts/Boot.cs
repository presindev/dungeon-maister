using Godot;

namespace DmGame;

/// <summary>Entry scene: starts the game application (title, campaigns, world). Labs have their own scenes.</summary>
public partial class Boot : Node
{
    public override void _Ready() => AddChild(new Game.GameApp { Name = "GameApp" });
}
