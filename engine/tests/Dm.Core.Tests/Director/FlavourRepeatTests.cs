using Dm.Core.Director;
using Xunit;

namespace Dm.Core.Tests.Director;

public class FlavourRepeatTests
{
    const string Told = "Isolde's blade sings through the wet air and bites true, and for a heartbeat the gorge mist seems to hold its breath above the grey bridge.";

    [Fact]
    public void The_same_image_reworded_is_a_repeat() =>
        Assert.True(TurnDirector.SaysTheSame(Told, "Isolde's blade sings through the wet air and bites true, and the gorge mist seems to hold its breath above the bridge."));

    [Fact]
    public void A_new_image_is_not() =>
        Assert.False(TurnDirector.SaysTheSame(Told, "The guard's shield rings once on the frozen stones and rolls to a stop against the lodge step."));

    [Fact]
    public void A_line_of_colour_leans_on_what_is_beside_the_fighters_seen_and_not_used_yet()
    {
        var map = new Dm.Core.World.LocationMap { Name = "The Holm", Width = 20, Height = 20, Tiles = new Dm.Core.World.Tile[400] };
        for (int i = 0; i < 400; i++) map.Tiles[i].Zone = -1;
        void Put(string name, int x, bool hidden = false)
        {
            var o = new Dm.Core.World.MapObject { Id = name, Kind = "crate", Name = name, Pos = new(x, 5) };
            if (hidden) o.SetFlag("hidden", true);
            map.Objects.Add(o);
        }
        Put("Boundary stone", 6); Put("Work board", 7); Put("Trapdoor", 5, hidden: true); Put("Mill wheel", 18); Put("Unseen cart", 4);
        var visible = Enumerable.Range(5, 15).Select(x => new Dm.Core.Common.GridPos(x, 5)).ToHashSet();
        string spot = CombatScenery.Spot(map, new(5, 5), visible, new[] { "He falls against the work board." });
        Assert.Contains("Beside them: Boundary stone.", spot);
        foreach (string no in new[] { "Work board", "Trapdoor", "Mill wheel", "Unseen cart" }) Assert.DoesNotContain(no, spot);
        Assert.NotEqual(CombatScenery.Angle(7), CombatScenery.Angle(8));
    }
}
