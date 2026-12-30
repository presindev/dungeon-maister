using Dm.Core.Campaign;
using Dm.Core.Story.Bible;
using Dm.Core.Tests.Director;
using Xunit;

namespace Dm.Core.Tests.Story;

/// <summary>An adventure opens on a spot the map really has.</summary>
public class OpeningPlaceTests
{
    private static BibleReport Check(Action<AdventureBible> change)
    {
        using var h = new Harness();
        var bible = Sample.Named();
        change(bible);
        var o = Sample.Options();
        o.Catalog = h.Packs.Catalog; o.RequireOpeningZone = true;
        return BibleValidator.Validate(bible, h.Packs.Rules.Monsters.Keys.ToList(), h.Packs.Catalog.LocationKinds.Keys.ToList(), o);
    }

    [Fact]
    public void The_opening_names_a_zone_of_the_start_location()
    {
        Assert.False(Check(b => b.Opening.ZoneId = b.Location(b.StartLocationId)!.Spec.Zones[0].Id).Has("OPENING_ZONE"));
        Assert.True(Check(b => b.Opening.ZoneId = "").Has("OPENING_ZONE"));
        Assert.True(Check(b => b.Opening.ZoneId = "the_ferry").Has("OPENING_ZONE"));
    }

    [Fact]
    public void Nobody_opens_on_a_drifting_ferry()
    {
        Assert.False(Check(_ => { }).Has("OPENING_MOVING"));
        Assert.True(Check(b => b.Opening.Situation = "The ferry is turning slowly mid-stream, with nobody at the sweep.").Has("OPENING_MOVING"));
    }

    [Fact]
    public void A_quay_does_not_fit_inside_a_temple()
    {
        Assert.True(Check(b => { var s = b.Location(b.StartLocationId)!.Spec; s.Kind = "temple"; s.Zones[0].Kind = "dock"; }).Has("ZONE_OUTDOORS"));
    }

    [Fact]
    public async Task The_party_starts_in_the_zone_the_opening_names()
    {
        using var h = await Harness.StartAsync();
        var s = h.Session.State;
        string wanted = s.Story.Bible.Opening.ZoneId;
        Assert.NotEqual("", wanted);
        var zone = s.Map.Zones.Single(z => z.Id == wanted);
        Assert.True(s.Map.ZoneAt(s.Leader.Pos)?.Id == wanted || s.Leader.Pos.DistanceTo(zone.Center) <= 8, $"{s.Leader.Pos} is far from {wanted} at {zone.Center}");
        foreach (var id in s.Story.Bible.Opening.PresentNpcIds) Assert.True(s.Creatures[id].Pos.DistanceFeet(s.Leader.Pos) <= 40);
    }
}
