using Dm.Core.Story.Text;
using System.Text;
using System.Text.RegularExpressions;
using Dm.Core.Campaign;
using Dm.Core.Rules;
using Dm.Core.Story;
using Dm.Core.Story.Memory;

namespace Dm.Core.Director;

/// <summary>Going up to people: whoever is called by name, or looked for, somewhere in this same place but out of earshot is walked to first.</summary>
public sealed partial class TurnDirector
{
    private string _lastText = "";
    /// <summary>The revision that text was played on: a journey begun later, by a click on the map, was not begun with those words.</summary>
    private long _lastTextRevision = -1;

    private const RegexOptions SeekOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Seeking = @"(?:find|look(?:ing)? for|seek(?: out)?|go(?:ing)? (?:up |over |back )?to|walk(?:ing)? (?:up |over |back )?to|head(?:ing)? (?:over |back )?to|call(?:ing)? (?:out )?to|(?:speak|talk)(?:ing)? (?:to|with)|look(?:ing)? in on|visit|busco a|encuentro a|voy (?:a (?:ver|buscar|hablar con) (?:a )?|con |hacia )|me acerco a|hablo con|llamo a)";

    /// <summary>Does the text call this name out ("Nannard, tell me…") or set out to find its owner ("I look for Nannard")?</summary>
    public static bool CallsOrSeeks(string text, string name)
    {
        string n = Regex.Escape(name);
        return Regex.IsMatch(text, $@"(?:^|[.!?…;:,""“]\s*)(?:(?:hey|oh|ah|well|good morning|good day|excuse me|oye|eh|hola|perdone?|buenos días)[ ,]+)?{n}\s*[,!?:]", SeekOptions)
            || Regex.IsMatch(text, $@",\s*{n}\s*(?:\.|$)", SeekOptions)
            || Regex.IsMatch(text, $@"\b{Seeking}\s*{n}\b", SeekOptions);
    }

    private static readonly Regex Invitation = new(@"\b(?:(?:come|walk|travel|ride|go|join|stay)(?: along)?(?: with)? (?:me|us)|come along|join (?:me|us|the party)|(?:side by side|together) (?:with me|then)|ven(?:te|ga)? (?:conmigo|con nosotros)|acomp[aá]ñ(?:ame|anos|eme|enos)|[uú]nete|vente)\b",
        SeekOptions | RegexOptions.Compiled);

    private static readonly Regex Going = new(@"\b(?:lead (?:the way|on)\b|(?:take|show|bring) (?:me|us) (?:there|to the)\b|let['’]?s (?:go|walk|head|be off|get going)\b|after you\b|I(?:['’]m| am) coming\b|I(?:['’]ll| will) come along\b|gu[ií]a(?:me|nos)\b|ll[eé]va(?:me|nos)\b|te sigo\b|vamos (?:all[aá]|al?|hacia)\b|ya voy\b)",
        SeekOptions | RegexOptions.Compiled);

    /// <summary>Are these words setting off, whatever is asked along the way? Characters can say yes to that, but only the DM can move anybody.</summary>
    public static bool GetsGoing(string text) => Going.IsMatch(text);

    /// <summary>Setting off for a spot of this same place that has been talked of: tell the DM which, so that they get there instead of talking of it for ever.</summary>
    private string OnTheirWay(string playerText)
    {
        if (!GetsGoing(playerText) && !SetsOff.IsMatch(playerText)) return "";
        var map = State.Map;
        int here = map.TileOrVoid(State.Leader.Pos).Zone;
        foreach (var said in Story.Transcript.Items.Where(u => u.SceneId == Story.Scene.SceneId && u.Kind is "player" or "npc").TakeLast(14).Select(u => u.Text).Append(playerText).Reverse())
        {
            var words = Regex.Split(TextNorm.Fold(said), @"[^\p{L}\p{Nd}]+").ToHashSet();
            for (int z = 0; z < map.Zones.Count; z++)
            {
                if (z == here || !map.Zones[z].Name.StartsWith("the ", StringComparison.OrdinalIgnoreCase)) continue;
                var name = Regex.Split(TextNorm.Fold(map.Zones[z].Name), @"[^\p{L}\p{Nd}]+").Where(w => w.Length >= 4).ToList();
                if (name.Count == 0 || !name.All(words.Contains)) continue;
                return $"=== SETTING OFF ===\nThe last spot here that was spoken of is {map.Zones[z].Name} [zone:{map.Zones[z].Id}]. If that is where they are going, they get there in this answer: `walk_to` with `where: \"zone:{map.Zones[z].Id}\"`, and `move_creature` for each one who goes along. "
                    + "Tell the arrival and what waits there, not the first steps. A question asked on the way is answered on the way.\n";
            }
        }
        return "";
    }

    /// <summary>Further off than this, nobody is at anybody's side.</summary>
    private const int BesideFeet = 40;

    /// <summary>Those spoken to by name who are in this place but a good way off: said with the distance, because the words may take them to be at hand.</summary>
    private string NotAtTheirSide(string playerText)
    {
        var far = Story.Scene.Present.Where(id => !_g.IsPartyMember(id)).Select(id => State.Creatures.GetValueOrDefault(id)).Where(c => c is { Dead: false } && c.LocationId == State.CurrentLocationId)
            .Select(c => c!).Where(c => c.Pos.DistanceFeet(State.Leader.Pos) > BesideFeet && (CallsOrSeeks(playerText, c.Name) || CallsOrSeeks(playerText, c.Name.Split(' ')[0]))).Take(3).ToList();
        return far.Count == 0 ? "" : "(engine: not at the protagonist's side: " + string.Join("; ", far.Select(c =>
                $"{c.Name} [{c.Id}] is {c.Pos.DistanceFeet(State.Leader.Pos)} ft off{(State.Map.TileOrVoid(c.Pos).Zone is >= 0 and var z && z < State.Map.Zones.Count ? $", in {State.Map.Zones[z].Name}" : "")}"))
            + ". If the words take them to be at hand (stay close, come with me, hold this), either they come over now, told in a few words and with `move_creature` near the protagonist, or it is plain from the answer that they are over there. Otherwise it is a call across that distance.)\n";
    }

    /// <summary>Are these words asking somebody to come along?</summary>
    public static bool Invites(string text) => Invitation.IsMatch(text);

    /// <summary>Who among those present could travel with the party, for the DM's prompt; said louder when the player has just asked.</summary>
    private string CouldComeAlong(string? playerText)
    {
        if (State.PartyIds.Count >= 4) return "";
        var free = Story.Relationships.Companions.Where(c => Story.Scene.Present.Contains(c.NpcId) && !_g.IsPartyMember(c.NpcId) && State.Creatures.TryGetValue(c.NpcId, out var body) && !body.Dead && body.Attitude != Rules.Attitude.Hostile)
            .Select(c => c.NpcId).ToList();
        if (free.Count == 0) return "";
        string who = string.Join(", ", free.Select(id => $"{Story.Register.NameOf(id)} [{id}]"));
        return playerText is not null && Invites(playerText)
            ? $"The player is asking somebody to come along. If one of these says yes, by word or by simply falling in beside them, the plan carries the effect `companion_join` with their id (without it they stay behind): {who}. If they will not, or not yet, their answer says why and what would change it.\n"
            : $"Could travel with the party, should it come to that (`companion_join`): {who}.\n";
    }

    private static readonly Regex Waiting = new(@"\b(?:I|we)(?:['’]ll| will| shall|['’]m| am| are)?\b(?!\s*(?:can['’]?t|cannot|won['’]?t|not|don['’]?t|couldn['’]?t|never)\b)(?:\s+(?!not\b|can['’]t\b|ask\b|tell\b|asked\b)[\w'’]+){0,9}?\s+(?:wait|waiting|sit tight|stay put|pass the time)\b(?!\s+(?:on|to (?:see|hear) if you))|\b(?:espero|esperar[eé]|esperamos|esperaremos|me quedo esperando)\b(?!\s+que)",
        SeekOptions | RegexOptions.Compiled);

    /// <summary>Does the player let time go by ("I'll sit by the stove and wait for Loreva")? Then the world moves on to what they wait for.</summary>
    public static bool Waits(string text) => Waiting.IsMatch(text);

    private static string TheyWait(string text) => !Waits(text) ? "" :
        "=== THEY WAIT ===\nThe player means to let time go by. Do not keep them in the same minute with more talk: answer in a line whatever they asked, then go to the moment they are waiting for. "
        + "Put the hours or minutes it takes in an `advance_time` effect and tell in `narration` what is different then: the hour, who has come in (with the effect that brings them), what was due. "
        + "If something on record would come between, stop at that instead. Only if they plainly say they will wait later on, after something else, do they not wait now.\n";

    /// <summary>People called by name who are somewhere else altogether.</summary>
    private List<Creature> CalledButAway(string text) => Story.Register.Seed(text).Hits.Where(h => h.Match == "alias" && !_g.IsPartyMember(h.EntityId) && !Story.Scene.Present.Contains(h.EntityId))
        .Select(h => State.Creatures.GetValueOrDefault(h.EntityId)).Where(c => c is { Dead: false } && c.LocationId != State.CurrentLocationId).Select(c => c!).DistinctBy(c => c.Id)
        .Where(c => CallsOrSeeks(text, c.Name) || CallsOrSeeks(text, c.Name.Split(' ')[0])).ToList();

    /// <summary>Where somebody is, or, before the party has been there, where the adventure puts them.</summary>
    private string? Whereabouts(Creature c) => !string.IsNullOrEmpty(c.LocationId) ? c.LocationId
        : Story.Bible.Npcs.FirstOrDefault(n => n.Id == c.Id) is { Status: "alive", HomeLocationId.Length: > 0 } n ? n.HomeLocationId : null;

    private string NotHere(string text, bool lean)
    {
        var away = CalledButAway(text);
        if (away.Count == 0) return "";
        // Lead-in and ruling are written side by side: only one of them may say it.
        const string Lean = "If this comes to a lead-in, leave their absence out of it: that is told right after.\n";
        var told = away.Where(c => Story.Drama.SaidToBeAway.GetValueOrDefault(c.Id) == Story.Scene.SceneId).ToList();
        if (told.Count == away.Count)
            return "=== CALLED, BUT NOT HERE ===\nThe player has already been told that " + string.Join(" and ", told.Select(c => c.Name)) + (told.Count > 1 ? " are" : " is") + " not here. Do not say it again, not even in passing. "
                + "Take the words as thinking aloud: go straight to what the protagonist knows, sees or can find out here about it, or let somebody present who caught the words answer from what they know, or, if they mean to go somewhere, take them there.\n" + (lean ? Lean : "");
        return "=== CALLED, BUT NOT HERE ===\n" + string.Join("; ", away.Select(c => Whereabouts(c) is { } at ? $"{c.Name} is not here but at {Story.Register.NameOf(at)} [{at}]" : $"{c.Name} is not here, and where is not on record"))
            + ". Nobody here answers in their stead or makes a joke of it. Say it once, in half a sentence, in `narration`: they are not here, and where they are to be found and which way that is, if the party or anybody here could know it. "
            + "A mere thanks or goodbye to them needs no answer at all. If the player's words amount to going to them, they go (`travel_to`). Whatever is said to people who are here is answered as usual.\n" + (lean ? Lean : "");
    }

    /// <summary>Who among those present was not there for which part of the road: they cannot speak of it unless told.</summary>
    private string WereNotThere()
    {
        var items = Story.Transcript.Items;
        var sb = new StringBuilder();
        foreach (string id in Story.Scene.Present.Where(id => !_g.IsPartyMember(id) && items.Any(u => u.SpeakerId == id)).Take(4))
        {
            var missed = items.Where(u => u.LocationId is not null && u.Heard is not null && u.LocationId != State.CurrentLocationId).GroupBy(u => u.LocationId!)
                .Where(g => !g.Any(u => u.Heard!.Contains(id))).Select(g => Story.Register.NameOf(g.Key)).ToList();
            if (missed.Count > 0) sb.Append("- ").Append(Story.Register.NameOf(id)).Append(": ").AppendJoin(", ", missed).Append('\n');
        }
        return sb.Length == 0 ? "" : "# Not with the protagonist there (what was seen, found or said in those places they do not know, and do not speak of, unless somebody has told them here or your cards say they know it)\n" + sb;
    }

    /// <summary>Turns without a check or a fight after which the next event is one that can go wrong.</summary>
    private const int DryAfter = 8;

    /// <summary>What the DM is asked when the characters have carried the talk for a while and nothing has changed.</summary>
    /// <summary>So many turns with nothing found, moved, risked or changed, and the world takes its turn.</summary>
    public const int StillAfter = 5;
    /// <summary>And so many without anything coming from outside, however many dice were thrown over trifles meanwhile.</summary>
    public const int QuietAfter = 7;

    private static readonly HashSet<string> LeavesThingsAsTheyWere = new(StringComparer.Ordinal) { "walk_to", "adjust_relationship", "adjust_attitude", "set_attitude", "advance_time" };

    /// <summary>Alone it goes faster: nobody is there to give the talk a turn. Seen: six turns of digging in snow that held nothing.</summary>
    public const int AloneStillAfter = 3;

    private bool NobodyElseHere() => !State.Creatures.Values.Any(c => !c.Dead && c.LocationId == State.CurrentLocationId && !_g.IsPartyMember(c.Id));

    private void MarkStill(bool changed, TurnPlan plan)
    {
        Story.Drama.StillTurns = changed ? 0 : Story.Drama.StillTurns + 1;
        if (QueueMoveIfDue(plan)) return;
        bool still = Story.Drama.StillTurns >= StillAfter, quiet = Story.Drama.Turn - Story.Drama.LastEventTurn >= QuietAfter;
        bool moves = UnderWayIsDue();
        if (!still && Story.Drama.StillTurns >= AloneStillAfter && NobodyElseHere()) still = true;
        if (!still && !quiet && !moves || plan.Resolution == "ask_player" || State.PendingBeats.Any(b => b.Kind != "companion")) return;
        var here = Story.Scene.Present.Where(id => !_g.IsPartyMember(id) && State.Creatures.TryGetValue(id, out var c) && !c.Dead && c.LocationId == State.CurrentLocationId).ToList();
        bool alone = here.Count == 0 && NobodyElseHere();
        if (here.Count == 0 && !(alone && (still || moves))) return;
        State.PendingBeats.Add(new BeatTrigger { Kind = "stir", Detail = moves ? "under_way" : alone ? "alone" : still ? Story.Drama.StillTurns.ToString(System.Globalization.CultureInfo.InvariantCulture) : "quiet", EntityIds = here.Take(2).ToList(), Revision = State.Revision });
        (Story.Drama.StillTurns, Story.Drama.VoicedInRow, Story.Drama.LastEventTurn) = (0, 0, Story.Drama.Turn);
    }

    private static readonly Regex KnowsNothing = new(
        @"\b(?:(?:couldn't|could not|can't|cannot) (?:tell you|say)|(?:didn't|did not|never|haven't|not|'ve not) (?:see|saw|seen|hear|heard)\b|saw (?:nobody|no one|no|nothing|not)\b|(?:don't|do not) know|dunno|no idea|no (?:lo |la |te |le )*(?:sé|conozco|reconozco|consta)\b|(?:no|nadie) me consta|no (?:he visto|vi|oí|sabría|me he fijado)|ni idea|(?:don't|do not) recogni[sz]e)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool IsEmptyAnswer(string text) => KnowsNothing.IsMatch(text.Replace('\u2019', '\''));

    /// <summary>One witness after another who saw nothing is a wall. After two such answers the next one is worth the asking.</summary>
    private string WorthAsking()
    {
        var last = Story.Transcript.Items.Where(u => u.Kind == "npc" && u.SceneId == Story.Scene.SceneId).TakeLast(8).ToList();
        if (last.Count(u => IsEmptyAnswer(u.Text)) < 2) return "";
        return "=== AN ANSWER WORTH THE ASKING ===\nThe last people asked here knew nothing and saw nobody. This time whoever answers gives something that can be used, out of what they really know: "
            + "what struck them as odd, who had a reason, who was not where they should have been, who would know and where to find them, or what they want for telling. "
            + "It must agree with everything on record and with what they said before; if it touches what they hide, they let slip that there is something they would rather not say. They begin with that thing, not with what they do not know: \"I don't know\", \"I saw nobody\" and \"couldn't tell you\" are not said at all this time.\n";
    }

    /// <summary>After so many turns without a word or a deed told of them, somebody who travels with the party is due one.</summary>
    public const int CompanionQuietAfter = 8;

    private string SilentCompanion()
    {
        var items = Story.Transcript.Items;
        foreach (string id in State.PartyIds.Where(id => id != State.PlayerId))
        {
            if (!State.Creatures.TryGetValue(id, out var c) || c.Dead || c.Hp <= 0 || c.LocationId != State.CurrentLocationId) continue;
            string first = c.Name.Split(' ')[0];
            int quiet = 0;
            bool known = false;
            for (int i = items.Count - 1; i >= 0 && !known; i--)
            {
                if (items[i].Kind == "player") quiet++;
                else known = items[i].SpeakerId == id || items[i].Kind == "dm" && items[i].Text.Contains(first, StringComparison.OrdinalIgnoreCase);
            }
            if (known && quiet >= CompanionQuietAfter)
                return $"=== AT THE PROTAGONIST'S SIDE ===\n{c.Name} [{id}] is right here and has neither said nor done anything for {quiet} turns. This time they take part: one line or one deed of their own, out of what they want and what has just happened here. "
                    + "They do not answer a question put to somebody else, and do not sum up or comment on the protagonist.\n";
        }
        return "";
    }

    /// <summary>What was told of the way here, when the leaving already ran on into the place: it is not told twice.</summary>
    private string ToldOnTheWay()
    {
        var last = Story.Transcript.Items.LastOrDefault(u => u.Kind is "dm" or "player");
        return last is { Kind: "dm" } ? $" The player has just read this: \"{Clip(last.Text, 700)}\" The scene goes on from its last word: nothing it already showed (a sight, a smell, a thing, somebody's gesture) is shown or done again." : "";
    }

    private static readonly string[] StirKinds =
    {
        "somebody arrives who has business here, with news or a demand of their own.",
        "something that has lain out of sight comes to light, and somebody present would rather it had not.",
        "the weather, the water, the fire, a beast or the building itself does something nobody ordered.",
        "two people here fall out over something they both have a stake in, and one of them goes too far.",
        "something due on a clock or a calendar comes round: a bell, a tide, a shift, a count, a boat.",
        "somebody acts on what the protagonist said or did earlier, for better or worse.",
        "somebody who seemed to be of no account turns out to want something, and offers something for it.",
        "a thing people here rely on is missing, wrong, or in somebody else's hands.",
    };

    /// <summary>Which kind of event is due: every kind once, in an order of this campaign's own, before any comes again.</summary>
    public static string StirKind(string seed, int count)
    {
        int n = StirKinds.Length;
        ulong h = Dm.Core.Common.StableHash.Hash64(seed);
        // An odd stride walks through all eight.
        return StirKinds[(int)((h % 8 + (ulong)count * (1 + 2 * (h / 8 % 4))) % (ulong)n)];
    }

    /// <summary>
    /// Letters, books and tokens the adventure keeps somewhere else. An event that needs "a paper" made up its own copy of one of
    /// them, in other hands and with other words in it, and the real one was worth nothing after that.
    /// </summary>
    private string KeptElsewhere()
    {
        var kept = new List<string>();
        foreach (var clue in Story.Bible.Clues.Where(c => !Story.CluesUsed.Contains(c.Id) && c.Anchors.Any(a => a.StartsWith("item:", StringComparison.Ordinal))))
        {
            var places = clue.Anchors.Where(a => !a.StartsWith("item:", StringComparison.Ordinal)).ToList();
            if (places.Contains(State.CurrentLocationId)) continue;
            kept.Add($"{string.Join(", ", clue.Anchors.Where(a => a.StartsWith("item:", StringComparison.Ordinal)).Select(Story.Register.NameOf))}{(places.Count > 0 ? " (" + string.Join(", ", places.Select(Story.Register.NameOf)) + ")" : "")}: {Clip(clue.Form, 130)}");
        }
        return kept.Count == 0 ? "" : "Kept elsewhere, still unfound, and staying there (DM-only): " + string.Join(" | ", kept.Take(6))
            + " None of these turns up in this event, nobody here has it, and no other paper or thing that says or proves the same appears in its stead. ";
    }

    private string StirInstruction(BeatTrigger beat)
    {
        if (UnderWayHere() is { } motion) return UnderWayBeat(motion);
        var threads = Story.Trackers.Threads.Where(t => t.IsOpen).OrderBy(t => t.LastTouchedTurn).Take(4).Select(t => t.Title).ToList();
        var found = Story.CluesUsed.Select(id => Story.Bible.Clues.FirstOrDefault(c => c.Id == id)).Where(c => c is not null && !(Story.Trackers.Secret(c.Reveals)?.Revealed ?? false)).TakeLast(3).Select(c => Clip(c!.Form, 200)).ToList();
        var away = Story.Offstage.TakeLast(3).Select(o => $"{Story.Register.NameOf(o.NpcId)}: {o.Did}").ToList();
        string who = string.Join(" and ", beat.EntityIds.Select(Story.Register.NameOf));
        return (beat.Detail == "alone" ? "The protagonist is here without anybody else, and several attempts in a row have led nowhere. That is enough of it: now the world gives them something to go on. What they have been after shows a part of itself or proves to have gone somewhere they can follow, "
                + "or somebody comes upon them who has business here or with them (brought in with move_creature or spawn_creature as the first effect), or something happens within sight that cannot be left alone. It is not one more empty answer, nor advice to turn back. "
            : beat.Detail == "quiet" ? $"The protagonist is here with {who}, and for a good while everything has come from them and nothing from the world. Now" : $"The talk with {who} has gone {beat.Detail} rounds and nothing has changed. Now something happens, here, that the protagonist has to reckon with. ")
            + ErrandDue() + "It comes from what is on record and leaves the situation different. This time it is of this kind: " + StirKind(State.Meta.Seed, Story.Drama.StirCount) + " If nothing on record can bear that, take the nearest thing that can. "
            + (Story.Drama.Stirs.Count > 0 ? "These have happened already, and this is none of them over again, nor the same thing snatched, spilt or chased once more: " + string.Join(" | ", Story.Drama.Stirs) + ". Other people, another thing, another spot. " : "")
            + (threads.Count > 0 ? "Left lying longest: " + string.Join("; ", threads) + ". " : "") + (away.Count > 0 ? "Out of sight meanwhile: " + string.Join("; ", away) + ". " : "")
            + (found.Count > 0 ? "The protagonist has found these and nobody has taken them up: " + string.Join("; ", found) + ". Somebody with a stake in one of them may have noticed, may miss it, or may act before it is understood (never explain it). " : "")
            + KeptElsewhere() + LostSightOf() + ErrandLeftAlone()
            // What was set going may arrive, but not time after time: one event out of two is new.
            + (Story.Drama.LastStir.Length > 0 && Story.Drama.StirCount % 2 == 1 ? $"The last time something happened it was this: \"{Story.Drama.LastStir}\" If that set something going which has not arrived yet (somebody on their way, a thing about to be found), it arrives now, before anything new. " : "")
            + (Story.Drama.Turn - Story.Drama.LastRollTurn >= DryAfter ? "Nobody's luck has been tried for a long while: let it be something that will go badly within moments unless somebody does something about it, and that words alone will not mend "
                + "(a thing giving way, somebody bolting with something, a beast loose, a fire catching, a hand going where it should not). Stop before it is decided and leave the deed to the protagonist. " : "")
            + "Choose one, make it concrete, and carry it out with effects (who comes in, what changes hands or state). 2-4 sentences and at most two spoken lines; end with it still in motion. "
            + "Do not repeat what was said in the talk, do not have anybody remind the protagonist of a task or tell them what to do, and decide nothing for them.";
    }

    private void WalkUpToWhoeverIsCalled(string text)
    {
        if (State.Leader.IsDown) return;
        var named = Story.Register.Seed(text).Hits.Where(h => h.Match == "alias" && !_g.IsPartyMember(h.EntityId) && Story.Register.Get(h.EntityId) is { Kind: EntityKinds.Npc })
            .Select(h => h.EntityId).Distinct().ToList();
        // Somebody here is being spoken to as well: the talk stays where it is.
        if (named.Any(Story.Scene.Present.Contains)) return;
        foreach (string id in named)
        {
            if (!State.Creatures.TryGetValue(id, out var c) || c.Dead || c.LocationId != State.CurrentLocationId || c.Attitude == Rules.Attitude.Hostile || Stats.ConditionIds(Packs.Rules, c).Contains("hidden")) continue;
            if (!CallsOrSeeks(text, c.Name) && !CallsOrSeeks(text, c.Name.Split(' ')[0])) continue;
            if (EffectOps.ResolveWhere(_g, "near:" + id, x => x ?? "", State.PlayerId) is not { } goal) return;
            _g.WalkWithin(goal);
            if (_g.PartySees(c)) State.ConversationWith = id;
            return;
        }
    }
}
