using System.Collections.Generic;
using System.Linq;

namespace DmGame.UI.Lab;

/// <summary>One person of the mock cast: who they are, how the portrait studio should draw them, and how they talk.</summary>
/// <param name="Female">Lab hint for humanoids so the portrait matches the person (the seed alone picks a body at random).</param>
public sealed record MockActor(string Id, string Name, string Short, string Kind, ulong Seed, string Side, string Role, string OneLine, string Voice, bool Female = false, string Hair = "");

/// <summary>
/// Shared mock content for the UI lab, taken from the generated adventure <c>docs/showcase/adventure-wow-001.json</c>
/// (the frozen canal, the free well, Barta Tallyman's table). The protagonist "Maren Holt" and all numbers are lab
/// inventions. Area-specific mocks live in partial files (<c>Mock.*.cs</c>).
/// </summary>
public static partial class Mock
{
    public const string AdventureTitle = "The Hundredth Head";
    public const string Hook = "The canal is frozen, the largest barge is wedged across it, and the only way from one side of the country to the other is through her hold, past the stove and table of Barta Tallyman, who has never let anyone leave hungry or, lately, leave at all.";

    public static readonly List<MockActor> Cast = new()
    {
        new("pc.maren", "Maren Holt", "Maren", "fighter", 11, "party", "Former caravan guard", "Owes the lodge six silver and shares a drowned shareholder's family name.", "I came for a guard's place, not a census.", true, "Buns"),
        new("npc:reedcutter", "Lorem Nerholt", "Lorem", "rogue", 23, "party", "Reed-cutter", "A quick young skater who cuts reeds by day and hauls bales by night, and is ashamed of the second.", "I've outrun wolves on these. One wolf. Elderly. But he meant it, and I had no trousers on at the time."),
        new("npc:drover", "Dradra Gorruld", "Dradra", "guard", 31, "party", "Ox-drover", "Lead drover, strong as her beasts and twice as sentimental; first to volunteer for the crowbar plan.", "Good legs, honest teeth, bit slow on the turn. I'd hitch you. To a SLEDGE. I'd hitch you to a sledge.", true, "BuzzedFemale"),
        new("npc:warden", "Barta Tallyman", "Barta", "innkeeper", 42, "friendly", "Well warden and cook", "Keeper of the free well and its table; vast in kindness, impossible to thank and harder to leave.", "Sit, dumpling. You can be furious with me after the gravy, and you'll do it better with something in you.", true, "Buns"),
        new("npc:captain", "Krorgada Stokkun", "Krorgada", "merchant", 57, "friendly", "Caravan captain", "The protagonist's old employer; fair, dry, and oddly unwilling to set foot in the warm.", "Thirty-nine, forty, forty-one. The scarf? A boil. Magnificent one. Now, do you want the work or a look at it?", true, "Long"),
        new("npc:census_taker", "Grag Vorkad", "Grag", "noble", 64, "neutral", "Census-taker", "The district's counter of heads; incorruptible, unshockable, and freezing in thin official shoes.", "Question three: whose bunk is this? Question four: whose leg is that? Take your time, madam, I have a sharpener."),
        new("npc:umpire", "Dollock Fullerworth", "Dollock", "priest", 71, "friendly", "Grain weigher and sworn umpire", "The one man both sides trust; silver-haired, grave, and in no hurry at all.", "On the one hand, the oxen starve. A grave point. I am moved to consider it, very thoroughly, until tomorrow."),
        new("npc:goosewife", "Cobbabel Underward", "Cobbabel", "villager", 83, "friendly", "Goose-keeper", "Widow of a drowned lock-hand, shareholder, mistress of sixty geese; delighted to acquire a relative.", "Turn round. Oh, that's his backside to the life! Forty years I followed that across a yard. Welcome home, chick.", true, "Long"),
        new("npc:barge_mother", "Loreva Saleny", "Loreva", "commoner", 95, "neutral", "Barge master", "Head of the barge families; a smuggler with a stricter code than most magistrates.", "Cargo's what pays, child. Guests is what you'd sink for. A clean bilge has no visitors, as my mother said.", true, "Long"),
        new("npc:agent", "Togka Stokkud", "Togka", "noble", 108, "mysterious", "Leasing agent", "The water company's representative; pleasant, punctual, and always holding a tape measure.", "What a charming custom. It costs her eleven silver a day, did you know? Kindness should be metered. It lasts longer.", true, "Buns"),
        new("npc:lodge_steward", "Grak Gorrag", "Grak", "guard", 117, "friendly", "Boot-mender and lodge steward", "Steward of the guards' lodge; mends boots in earnest and stands on ceremony in his socks.", "Rule nine: arrears are a stain upon the member. Mmf. Tack. Rule ten: the member may have soup first."),
        new("m.wolf1", "Reed Wolf", "Wolf", "wolf", 3, "hostile", "Beast", "Lean, winter-starved, bold enough to follow sledge tracks.", ""),
        new("m.wolf2", "Grey Wolf", "Wolf", "dire_wolf", 4, "hostile", "Beast", "The pack's heavy grey leader.", ""),
        new("m.tough", "Company Bailiff", "Bailiff", "bandit", 9, "hostile", "Hired tough", "Paid by the bucket-counters to make the lane expensive.", "Nothing personal. It's metered."),
    };

    public static MockActor Actor(string id) => Cast.First(a => a.Id == id);

    public const string Opening = "Dawn of day one at the moorings. Nine barges lie frozen in a row, and a census-taker in thin official shoes is going from bunk to bunk, lifting blankets and writing down who slept where.";
}
