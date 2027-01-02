using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dm.Core.Llm;
using Dm.Core.Story.Context;

namespace Dm.Core.Director;

/// <summary>
/// The second reader of an answer. The fixed checks compare words, so a secret told in other words and a character who
/// quotes what they never heard pass them. A small model call reads the answer against the secrets still kept, the
/// speakers' files and the lines they missed. It can only send an answer back; it never changes one, and when it
/// fails or quotes words that are not in the answer, the answer stands.
/// </summary>
public sealed partial class TurnDirector
{
    private const string KeeperSchema = """{"type":"object","properties":{"problems":{"type":"array","items":{"type":"object","properties":{"kind":{"type":"string"},"speaker":{"type":"string"},"secret":{"type":"string"},"quote":{"type":"string"},"why":{"type":"string"}},"required":["kind","speaker","secret","quote","why"],"additionalProperties":false}},"not_settled":{"type":"array","items":{"type":"string"}},"unearned":{"type":"array","items":{"type":"string"}},"said_before":{"type":"array","items":{"type":"object","properties":{"speaker":{"type":"string"},"quote":{"type":"string"},"earlier":{"type":"string"}},"required":["speaker","quote","earlier"],"additionalProperties":false}}},"required":["problems","not_settled","unearned","said_before"],"additionalProperties":false}""";

    private static string Flat(string s) => Regex.Replace(s, @"[\s\p{P}]+", " ").Trim().ToLowerInvariant();

    private async Task<List<(string Code, string Message)>> KeeperAsync(IEnumerable<(string? Speaker, string Text)> said, IEnumerable<string> revealing, TurnTrace trace, CancellationToken ct,
        List<(string Id, string Title)>? settling = null, HashSet<string>? notSettled = null, IReadOnlyCollection<string>? givenFreely = null, string? playerText = null)
    {
        var found = new List<(string, string)>();
        if (!_g.Options.Keeper) return found;
        var parts = said.Where(p => !string.IsNullOrWhiteSpace(p.Text)).ToList();
        if (parts.Count == 0) return found;
        string user, answer = Flat(string.Join(" ", parts.Select(p => p.Text)));
        HashSet<string> kept, wanted = new();
        bool onRecord = false;
        lock (_stateLock)
        {
            var told = revealing.ToHashSet();
            var secrets = Story.Trackers.Secrets.Where(s => !s.Revealed && !told.Contains(s.Id)).ToList();
            var speakers = parts.Where(p => p.Speaker is not null && p.Speaker != State.PlayerId).Select(p => p.Speaker!).Distinct().ToList();
            string unheard = NotHeardHere();
            // Nothing to keep and nobody who could have missed anything: no call.

            kept = secrets.Select(s => s.Id).ToHashSet();
            var sb = new StringBuilder("# Secrets that have not come out\n");
            foreach (var s in secrets)
                sb.Append(s.Id).Append(": ").Append(s.Text).Append(" (known to: ").Append(s.KnownBy.Where(k => k != Dm.Core.Story.Memory.Ids.Party).Select(Story.Register.NameOf) is var who && who.Any() ? string.Join(", ", who) : "nobody").Append(")\n");
            if (secrets.Count == 0) sb.Append("none\n");
            sb.Append("\n# Who speaks in the answer, and their file\n");
            foreach (string id in speakers)
                sb.Append("## ").Append(id).Append(": ").Append(Story.Register.NameOf(id)).Append('\n')
                  .Append(Story.Files.TryGetValue(id, out var file) && file.Count > 0 ? string.Join('\n', file.TakeLast(12).Select(FileLine)) : "- nothing on file yet").Append('\n');
            if (speakers.Count == 0) sb.Append("only the narrator\n");
            // The latest lines are below; these are the older ones, where a speech made twice fifty lines apart is found.
            var older = Story.Transcript.Items.Where(u => u.Kind == "npc" && u.SpeakerId is not null && speakers.Contains(u.SpeakerId)).ToList();
            if (older.Count > 0)
            {
                sb.Append("\n# What these speakers have said before (oldest first)\n");
                foreach (string id in speakers)
                    foreach (var u in older.Where(u => u.SpeakerId == id).TakeLast(30)) sb.Append('[').Append(u.Id).Append("] ").Append(Story.Register.NameOf(id)).Append(": ").Append(Clip(u.Text, 220)).Append('\n');
            }
            sb.Append("\n# The latest lines of the table\n").Append(Transcript.Render(Story.Transcript.Items.Where(u => u.Kind != "system").TakeLast(24))).Append("\n\n");
            sb.Append(unheard.Length > 0 ? unheard : "# Out of whose hearing\nEverybody here heard all of it.\n").Append(WereNotThere());
            // What is on record about the things and people the answer names: where a thing is, who has it, what it is, what somebody carries.
            string whole = string.Join(" ", parts.Select(x => x.Text));
            string things = StoryObjects(new HashSet<string>()), asTold = Story.AsTold.Count == 0 ? "" : "Settled in the telling so far (all of it: the reader finds what bears on the answer by meaning, whatever words it uses):\n"
                + string.Join('\n', Story.AsTold.TakeLast(80).Select(a => $"- {a.About}: {a.Text} (turn {a.Turn})")) + "\n";
            var shownAs = Story.Bible.Npcs.Where(n => n.Appearance.Length > 0 && State.Creatures.TryGetValue(n.Id, out var c) && !c.Dead && whole.Contains(c.Name.Split(' ')[0], StringComparison.OrdinalIgnoreCase)).Take(6).ToList();
            // The engine's own word on where people are: somebody told as here who is elsewhere, or the other way round.
            var placed = Story.Bible.Npcs.Where(n => State.Creatures.TryGetValue(n.Id, out var c) && whole.Contains(c.Name.Split(' ')[0], StringComparison.OrdinalIgnoreCase)).Take(8)
                .Select(n => State.Creatures[n.Id]).Select(c => $"- {c.Name}: {(c.Dead ? "dead" : c.LocationId == State.CurrentLocationId ? "here" : "not here, at " + Story.Register.NameOf(c.LocationId ?? ""))}").ToList();
            // What each one here has to hand, by the engine: a roped prisoner fought with a spear and laid down a bow nobody had given him.
            var armed = _g.PresentCreatures().Where(c => !c.Dead && (c.Id == State.PlayerId || whole.Contains(c.Name.Split(' ')[0], StringComparison.OrdinalIgnoreCase))).Take(8)
                .Select(c => $"- {c.Name}: {(c.Actions.Where(a => a.Attack is not null).Select(a => a.Name).Distinct().Take(4).ToList() is { Count: > 0 } w ? string.Join(", ", w) : "no weapon")}"
                    + (Dm.Core.Rules.Stats.ConditionIds(Packs.Rules, c) is { Count: > 0 } cs ? $" · {string.Join(", ", cs)}" : "")).ToList();
            if (things.Length + asTold.Length > 0 || shownAs.Count > 0 || placed.Count > 0 || armed.Count > 0)
            {
                sb.Append("\n# On record (the answer may not say otherwise unless it shows the change happening)\n").Append(things).Append(asTold);
                if (armed.Count > 0) sb.Append("What those here have to fight with, by the engine (nobody draws, looses, drops or is disarmed of a weapon that is not in this list or in the settled record, unless the answer shows them getting it; a bow left lying is not on a back):\n").AppendJoin('\n', armed).Append('\n');
                if (placed.Count > 0) sb.Append("Where the people the answer names are, by the engine (somebody who is not here can be spoken of, but does not act, speak or stand here unless the answer tells them arriving):\n").AppendJoin('\n', placed).Append('\n');
                foreach (var n in shownAs) sb.Append("- ").Append(Story.Register.NameOf(n.Id)).Append(", as shown from the start: ").Append(n.Appearance).Append('\n');
                onRecord = true;
            }
            if (settling is { Count: > 0 })
                sb.Append("\n# Loose ends the answer claims to have settled\n").AppendJoin('\n', settling.Select(t => $"{t.Id}: {t.Title}")).Append('\n');
            var freely = (givenFreely ?? []).Select(Story.Trackers.Secret).Where(s => s is { Revealed: false }).ToList();
            if (freely.Count > 0)
            {
                sb.Append("\n# Secrets this answer brings out on purpose, without a roll\n");
                foreach (var s in freely) sb.Append(s!.Id).Append(": ").Append(s.Text).Append(s.RevealConditions.Length > 0 ? " (meant to come out when: " + s.RevealConditions + ")" : "").Append(" (clues found so far: ").Append(s.CluesPlanted.Count).Append(")\n");
                wanted = freely.Select(s => s!.Id).ToHashSet();
            }
            if (playerText is { Length: > 0 }) sb.Append("\n# What the player just did or said\n").Append(playerText.Trim()).Append('\n');
            sb.Append("\n# The answer to check\n");
            foreach (var (speaker, text) in parts) sb.Append(speaker is null ? "NARRATOR" : $"{speaker} ({Story.Register.NameOf(speaker)})").Append(": ").Append(text.Trim()).Append('\n');
            user = sb.ToString();
        }
        long started = trace.Clock.ElapsedMilliseconds;
        ModelResponse response;
        try
        {
            response = await _g.Model.CompleteAsync(new ModelRequest
            {
                Role = "keeper", System = "You check a Dungeon Master's answer. Answer with one JSON object.", StablePrefix = new[] { Packs.Task("keeper") },
                User = user, JsonSchema = KeeperSchema, MaxOutputTokens = 500, Timeout = TimeSpan.FromSeconds(45),
            }, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return found; }
        AddStage(trace, "keeper", response, started, -1);
        if (!response.Ok) return found;
        if (response.Structured is not { } root && !JsonExtractor.TryExtractObject(response.Text, out root)) return found;
        if (notSettled is not null && settling is not null && root.TryGetProperty("not_settled", out var open) && open.ValueKind == JsonValueKind.Array)
            foreach (var id in open.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(id => settling.Any(t => t.Id == id))) notSettled.Add(id);
        if (root.TryGetProperty("unearned", out var free) && free.ValueKind == JsonValueKind.Array)
            foreach (string id in free.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(wanted.Contains).Distinct())
                found.Add(("SECRET_UNEARNED", $"The answer hands over {id} and nothing the player did brought it out: nobody tells what they have kept hidden to somebody who has not asked, pressed, proved or paid for it. "
                    + "Take reveal_secret and those words out; the character may show a trace of it, lie, admit the one part the player has already proved, or turn the talk. If the player is asking or pressing for it, make it a check with the telling in on_success."));
        if (root.TryGetProperty("said_before", out var again) && again.ValueKind == JsonValueKind.Array)
            foreach (var p in again.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Object).Take(1))
            {
                string G(string k) => p.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
                if (Flat(G("quote")).Length < 12 || !answer.Contains(Flat(G("quote"))) || !parts.Any(x => x.Speaker == G("speaker"))) continue;
                found.Add(("BEAT_REPEATED", $"{Story.Register.NameOf(G("speaker"))} has made this speech before ({Clip(G("earlier"), 160)}), and says it again: \"{Clip(G("quote"), 160)}\". Everybody heard it the first time. "
                    + "This time they do the next thing instead: act on it, raise or drop the demand, answer what was actually asked, or say nothing of it."));
            }
        if (!root.TryGetProperty("problems", out var list) || list.ValueKind != JsonValueKind.Array) return found;
        foreach (var p in list.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Object).Take(2))
        {
            string S(string k) => p.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
            string quote = S("quote"), why = Clip(S("why"), 240);
            // Words that are not in the answer are no finding: the keeper is held to the text as the DM is.
            if (Flat(quote).Length < 8 || !answer.Contains(Flat(quote))) continue;
            if (S("kind") == "secret_told" && kept.Contains(S("secret")))
                found.Add(("SECRET_LEAK", $"This gives away DM-only {S("secret")} in other words: \"{Clip(quote, 200)}\". {why} Take it out, or leave a trace that does not name the answer and lets the player work it out. "
                    + "Nobody blurts it out unasked. If the player has truly earned it now, say so with reveal_secret."));
            else if (S("kind") == "against_the_record" && onRecord)
                found.Add(("RECORD_CONTRADICTED", $"This goes against what is on record: \"{Clip(quote, 200)}\". {why} Tell it as the record has it (the same thing, in the same place, in the same hands, by the same name), "
                    + "or show in this answer how it came to change."));
            else if (S("kind") == "speaks_beyond_knowledge" && S("speaker") is { Length: > 0 } who && parts.Any(x => x.Speaker == who))
                found.Add(("KNOWLEDGE_BOUNDARY", $"{Story.Register.NameOf(who)} says what they cannot know: \"{Clip(quote, 200)}\". {why} They were not near enough to hear it and nobody has told them: "
                    + "they do not quote it or act on it. They may ask, guess or be wrong."));
        }
        return found;
    }

    private const string AgreesSchema = """{"type":"object","properties":{"agrees":{"type":"boolean"},"why":{"type":"string"}},"required":["agrees","why"],"additionalProperties":false}""";

    /// <summary>
    /// A line of colour for a fight is read against what the dice did: a rake that missed "bit into your side". A line
    /// that tells another result is dropped; the plain lines have already told what happened. Any failure lets it stand.
    /// </summary>
    private async Task<bool> AgreesWithTheDiceAsync(IReadOnlyCollection<string> facts, string line, TurnTrace trace, CancellationToken ct)
    {
        if (!_g.Options.Keeper || facts.Count == 0) return true;
        long started = trace.Clock.ElapsedMilliseconds;
        try
        {
            var response = await _g.Model.CompleteAsync(new ModelRequest
            {
                Role = "keeper", System = "You check one line of a fight's telling against what the dice did. Answer with one JSON object.",
                User = "What the engine resolved (exact):\n- " + string.Join("\n- ", facts) + $"\n\n\"You\" in the line is {State.Player.Name} and nobody else.\n\nThe line:\n" + line
                    + "\n\n`agrees` is false only if the line tells a different result: a blow that missed lands or wounds, a blow that hit misses, the wrong one strikes or is struck (a blow the engine gave to another is told as \"yours\", or the other way round), a weapon other than the one the engine names is used, somebody falls, dies, flees or is disarmed who did not, "
                    + "or the fallen or senseless see, speak or act. Colour, scenery and how a miss looked are fine. `why`: a few words.",
                JsonSchema = AgreesSchema, MaxOutputTokens = 120, Timeout = TimeSpan.FromSeconds(30),
            }, ct).ConfigureAwait(false);
            AddStage(trace, "keeper", response, started, -1);
            if (!response.Ok) return true;
            if (response.Structured is not { } root && !JsonExtractor.TryExtractObject(response.Text, out root)) return true;
            bool agrees = !root.TryGetProperty("agrees", out var a) || a.ValueKind != JsonValueKind.False;
            if (!agrees) trace.Rejections.Add("AGAINST_THE_DICE");
            return agrees;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return true; }
    }
}
