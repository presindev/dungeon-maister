using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Story.Bible;
using Dm.Core.World;
using Xunit;

namespace Dm.Core.Tests.Director;

/// <summary>The nameless people of a place: on their beds and benches, told to the DM, and each a person as soon as they matter.</summary>
public class FolkTests : IDisposable
{
    private readonly string _bible = Path.Combine(Path.GetTempPath(), $"folk-{Guid.NewGuid():N}.json");
    public void Dispose() { if (File.Exists(_bible)) File.Delete(_bible); }

    /// <summary>The demo adventure with a ward: its first zone holds five patients, two gossips and a porter.</summary>
    private async Task<Harness> Ward()
    {
        var bible = Json.Deserialize<AdventureBible>(File.ReadAllText(new Harness().Packs.DemoBiblePath));
        var spec = bible.Location(bible.StartLocationId)!.Spec;
        spec.Kind = "interior"; spec.Theme = "timber_interior"; spec.Features.Clear(); spec.TimeOfDay = "day";
        var zone = spec.Zones.Single(z => z.Id == bible.Opening.ZoneId);
        zone.Kind = "hall"; zone.Size = "large";
        foreach (var z in spec.Zones) z.Folk.Clear();
        zone.Folk = new() { new() { Who = "caravan patients", Count = 5, Doing = "lying" }, new() { Who = "gossips", Count = 2, Doing = "talking" }, new() { Who = "porters", Count = 1, Doing = "working" } };
        File.WriteAllText(_bible, Json.Serialize(bible));
        return await Harness.StartAsync(biblePath: _bible);
    }

    [Fact]
    public async Task Patients_lie_in_beds_and_gossips_face_each_other()
    {
        using var h = await Ward();
        var map = h.Session.State.Map;
        Assert.Equal(8, map.Folk.Count);
        Assert.Equal(8, map.Folk.Select(f => f.Pos).Distinct().Count());
        foreach (var f in map.Folk.Where(f => f.Who == "caravan patients"))
        {
            Assert.Equal("lying", f.Pose);
            Assert.Contains(map.FindObject(f.ObjectId!)!.Kind, new[] { "bed", "cot", "bunk_bed", "bedroll" });
        }
        var pair = map.Folk.Where(f => f.Who == "gossips").ToList();
        Assert.Equal(pair[1].Pos, pair[0].Facing);
        Assert.Equal(pair[0].Pos, pair[1].Facing);
        foreach (var f in map.Folk.Where(f => f.ObjectId is null)) Assert.True(map.IsWalkable(f.Pos));
        Assert.Contains("caravan patients, lying", h.Session.FolkNotes());
        // Kept in the save.
        Assert.Equal(8, Json.Clone(map).Folk.Count);
    }

    [Fact]
    public async Task A_patient_who_speaks_becomes_a_person_in_that_bed()
    {
        using var h = await Ward();
        var s = h.Session;
        var chosen = s.State.Map.Folk.First(f => f.Who == "caravan patients");
        var plan = Harness.PlanObject("The patient props himself on an elbow.", "none", "ask_npc", "pc:mara_voss");
        plan["effects"] = new JsonArray(Harness.Effect("spawn_creature", ("new_id", "new:patient"), ("stat_block", "commoner"), ("from_id", chosen.Id), ("one_line", "with strapped ribs")));
        h.Model.Enqueue(plan.ToJsonString());
        var told = Harness.Result(await h.Text("Who here spoke with the ferryman?"));
        Assert.True(told.Ok, told.Error + " / " + string.Join("\n---\n", h.Model.Requests.TakeLast(1).Select(r => r.User[Math.Max(0, r.User.Length - 1500)..])));
        var person = s.State.Creatures.Values.Single(c => c.Appearance.GetValueOrDefault("face") == chosen.Id);
        Assert.Equal(chosen.Pos, person.Pos);
        Assert.Equal("lying", person.Appearance["pose"]);
        Assert.DoesNotContain(s.State.Map.Folk, f => f.Id == chosen.Id);
        Assert.Contains(h.Model.Requests, r => r.User.Contains(chosen.Id + " "));
    }

    [Fact]
    public async Task The_nearest_figure_that_fits_is_taken_when_the_DM_names_none()
    {
        using var h = await Ward();
        Assert.Equal("caravan patients", h.Session.FolkMeant(null, null, "a patient with strapped ribs")?.Who);
        Assert.Equal("porters", h.Session.FolkMeant(null, null, "the porter at the crates")?.Who);
        Assert.Null(h.Session.FolkMeant(null, null, "a messenger in the Warden's colours"));
    }

    [Fact]
    public async Task Only_the_bedridden_stay_for_a_fight()
    {
        using var h = await Ward();
        var s = h.Session;
        Assert.Equal(8, s.FolkHere(seenOnly: false).Count);
        s.State.Map.Ambience.Outdoors = true; s.State.Map.Ambience.TimeOfDay = "night";
        Assert.All(s.FolkHere(seenOnly: false), f => Assert.Equal("lying", f.Pose));
    }

    [Fact]
    public async Task A_figure_makes_way_when_somebody_stands_on_its_spot()
    {
        using var h = await Ward();
        var s = h.Session;
        var f = s.State.Map.Folk.First(x => x.ObjectId is null);
        s.State.Leader.Pos = f.Pos;
        Assert.NotEqual(f.Pos, s.FolkHere(seenOnly: false).Single(x => x.Id == f.Id).Pos);
    }

    [Fact]
    public async Task A_voice_from_the_beds_is_made_somebody_and_walked_up_to_when_the_DM_forgets()
    {
        using var h = await Ward();
        var s = h.Session;
        var far = s.State.Map.Folk.Where(f => f.Who == "caravan patients").OrderByDescending(f => f.Pos.DistanceTo(s.State.Leader.Pos)).First();
        var plan = Harness.PlanObject("A cough, then a voice.", "none", "ask_npc", "pc:mara_voss");
        plan["speech"] = new JsonArray(new JsonObject { ["speaker_id"] = far.Id, ["text"] = "I saw him. Boots off first." });
        h.Model.Enqueue(plan.ToJsonString());
        var told = Harness.Result(await h.Text("I sit on the edge of the bed and ask: did you see him jump?"));
        Assert.True(told.Ok, told.Error + " / " + string.Join("\n---\n", h.Model.Requests.TakeLast(1).Select(r => r.User[Math.Max(0, r.User.Length - 1500)..])));
        var person = s.State.Creatures.Values.Single(c => c.Appearance.GetValueOrDefault("face") == far.Id);
        Assert.Contains(told.Speech, l => l.SpeakerId == person.Id);
        Assert.True(s.State.Leader.Pos.DistanceFeet(person.Pos) <= 10, $"{s.State.Leader.Pos} is far from {person.Pos}");
    }

    [Fact]
    public async Task A_named_patient_keeps_their_look_and_the_healer_stands_at_their_bed()
    {
        using var h = await Ward();
        var s = h.Session;
        var far = s.View().Folk.Where(f => f.Who == "caravan patients" && f.Pose == "lying").OrderByDescending(f => f.Pos.DistanceTo(s.State.Leader.Pos)).First();
        string seen = far.Traits;
        var plan = Harness.PlanObject("The cloth is soaked through.", "auto_success", "attempt", "pc:mara_voss");
        plan["effects"] = new JsonArray(
            Harness.Effect("walk_to", ("where", "zone:" + s.State.Map.Zones[0].Id)),
            Harness.Effect("spawn_creature", ("new_id", "new:patient"), ("stat_block", "commoner"), ("role", "patient"), ("from_id", far.Id), ("state", "hurt")));
        h.Model.Enqueue(plan.ToJsonString());
        Assert.True(Harness.Result(await h.Text("I look for whoever bleeds worst and kneel beside them.")).Ok);
        var person = s.State.Creatures.Values.Single(c => c.Appearance.GetValueOrDefault("face") == far.Id);
        Assert.True(person.Hp < person.MaxHp);
        Assert.True(s.State.Leader.Pos.DistanceFeet(person.Pos) <= 10, $"{s.State.Leader.Pos} is far from {person.Pos}");
        Assert.DoesNotContain(s.State.Map.ObjectsAt(s.State.Leader.Pos), o => o.Kind is "bed" or "cot" or "bunk_bed" or "bedroll");
        Assert.Equal(seen, s.View().Creatures.Single(c => c.Id == person.Id).Appearance["traits"]);
    }

    [Theory]
    [InlineData("I sit on the edge of the bed and ask: did you see him jump?", true)]
    [InlineData("Did anybody see him jump?", false)]
    public async Task A_question_asked_on_the_way_over_may_walk_there(string words, bool walks)
    {
        using var h = await Ward();
        var plan = Harness.PlanObject("A shrug from the pillow.", "none", "ask_npc", "pc:mara_voss");
        plan["effects"] = new JsonArray(Harness.Effect("walk_to", ("where", "near:" + h.Session.State.Map.Folk.First(f => f.ObjectId is not null).ObjectId)));
        h.Model.Enqueue(plan.ToJsonString());
        h.Model.Enqueue(Harness.PlanObject("A shrug from the pillow.", "none", "ask_npc", "pc:mara_voss").ToJsonString());
        Assert.True(Harness.Result(await h.Text(words)).Ok);
        Assert.Equal(!walks, h.Model.Requests.Any(r => r.User.Contains("QUESTION_ACTED")));
    }

    [Theory]
    [InlineData("caravan patients", "caravan patient")]
    [InlineData("village women", "village woman")]
    [InlineData("midwives", "midwife")]
    [InlineData("sisters of the house", "sister of the house")]
    [InlineData("orphan children", "orphan child")]
    public void One_of_a_group(string who, string one) => Assert.Equal(one, GameSession.OneOf(who));
}
