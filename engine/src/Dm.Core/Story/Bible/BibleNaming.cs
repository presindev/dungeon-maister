using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Dm.Core.Common;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using Dm.Core.World;

namespace Dm.Core.Story.Bible;

public sealed class NamingResult
{
    public AdventureBible Bible { get; set; } = new();
    /// <summary>Entity id → minted name, in minting order.</summary>
    public List<KeyValuePair<string, string>> Minted { get; set; } = new();
    /// <summary>Tokens found in text that name no bible entity.</summary>
    public List<string> UnresolvedTokens { get; set; } = new();
}

/// <summary>
/// The engine's naming pass. The model writes "{npc:reeve}" (full name) or "{npc:reeve.short}" (given name)
/// wherever it means a person, place or faction; this pass mints every name from the culture generators and
/// substitutes the tokens everywhere. The model never types a proper noun.
/// </summary>
public static class BibleNaming
{
    /// <summary>name_hint value for a location that is known only by its epithet.</summary>
    public const string PlainName = "plain";

    public static readonly Regex Token = new(@"\{((?:npc|loc|fac|item):[A-Za-z0-9_\-]+)(\.short)?\}", RegexOptions.Compiled);

    public static NamingResult Apply(AdventureBible draft, NameGenerator generator, Rng rng, NameRegistry registry, string? defaultCulture = null)
    {
        var bible = Json.Clone(draft);
        var result = new NamingResult { Bible = bible };
        var shortNames = new Dictionary<string, string>();
        string fallback = defaultCulture ?? bible.Factions.Select(f => f.Culture).Concat(bible.Npcs.Select(n => n.Culture)).FirstOrDefault(c => c.Length > 0) ?? "";

        void Record(string id, MintedName minted)
        {
            bible.NameMap[id] = minted.Full;
            shortNames[id] = string.IsNullOrEmpty(minted.Short) ? minted.Full : minted.Short;
            result.Minted.Add(new(id, minted.Full));
        }

        // Fixed order (factions, places, people) so the same draft and seed always yield the same names.
        foreach (var f in bible.Factions)
        {
            if (f.Name.Length > 0) { bible.NameMap[f.Id] = f.Name; shortNames[f.Id] = f.Name; continue; }
            if (f.Culture.Length == 0) f.Culture = fallback;
            var m = generator.Mint(new NameRequest { Kind = NameKind.Faction, Culture = f.Culture, Hint = f.Kind }, rng, registry);
            f.Name = m.Full;
            Record(f.Id, m);
        }
        foreach (var l in bible.Locations)
        {
            if (l.Name.Length > 0) { bible.NameMap[l.Id] = l.Name; shortNames[l.Id] = l.Name; continue; }
            if (l.Culture.Length == 0) l.Culture = fallback;
            if (l.NameHint == PlainName && l.Epithet.Length > 0)
            {
                // Known by a common noun ("the counting house"): no proper name is minted.
                l.Name = l.Epithet;
                bible.NameMap[l.Id] = l.Name;
                shortNames[l.Id] = l.Name;
                continue;
            }
            string hint = l.NameHint.Length > 0 ? l.NameHint : l.Spec.Kind;
            var kind = hint.ToLowerInvariant() switch
            {
                "tavern" or "inn" or "alehouse" => NameKind.Tavern,
                "shop" or "store" or "workshop" => NameKind.Shop,
                _ => NameKind.Place,
            };
            var m = generator.Mint(new NameRequest { Kind = kind, Culture = l.Culture, Hint = hint }, rng, registry);
            l.Name = m.Full;
            Record(l.Id, m);
        }
        foreach (var n in bible.Npcs)
        {
            if (n.Name.Length > 0) { bible.NameMap[n.Id] = n.Name; shortNames[n.Id] = n.ShortName ?? n.Name; continue; }
            if (n.Culture.Length == 0) n.Culture = bible.Faction(n.FactionId)?.Culture is { Length: > 0 } c ? c : fallback;
            var m = generator.Mint(new NameRequest { Kind = NameKind.Person, Culture = n.Culture, Gender = n.Gender is "f" or "m" ? n.Gender : null, Hint = n.Role }, rng, registry);
            n.Name = m.Full;
            n.ShortName = m.Short;
            Record(n.Id, m);
        }
        foreach (var i in bible.Items)
            if (i.Name.Length > 0) { bible.NameMap[i.Id] = i.Name; shortNames[i.Id] = i.Name; }

        // Substitute tokens in every string of the document.
        var node = JsonNode.Parse(Json.Serialize(bible))!;
        var unresolved = new SortedSet<string>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(bible.NameMap);
        ReplaceTokens(node, names, shortNames, unresolved);
        var named = Json.Deserialize<AdventureBible>(node.ToJsonString(Json.Options));
        named.Named = true;
        named.ShortNameMap = new Dictionary<string, string>(shortNames);
        SyncSpecs(named);
        result.Bible = named;
        result.UnresolvedTokens = unresolved.ToList();
        return result;
    }

    /// <summary>Replaces name tokens in one string using the bible's name map. Used for late text (e.g. generated rumours).</summary>
    public static string Fill(string text, AdventureBible bible) =>
        Token.Replace(text, m =>
        {
            string id = m.Groups[1].Value;
            if (m.Groups[2].Success && bible.ShortNameMap.TryGetValue(id, out var s)) return s;
            return bible.NameMap.TryGetValue(id, out var name) ? name : m.Value;
        });

    public static IEnumerable<string> TokensIn(string? text)
    {
        if (string.IsNullOrEmpty(text)) yield break;
        foreach (Match m in Token.Matches(text)) yield return m.Groups[1].Value;
    }

    private static void ReplaceTokens(JsonNode node, Dictionary<string, string> names, Dictionary<string, string> shortNames, SortedSet<string> unresolved)
    {
        string Sub(string s) => Token.Replace(s, m =>
        {
            string id = m.Groups[1].Value;
            if (m.Groups[2].Success && shortNames.TryGetValue(id, out var sh)) return sh;
            if (names.TryGetValue(id, out var full)) return full;
            unresolved.Add(m.Value);
            return m.Value;
        });

        if (node is JsonObject obj)
        {
            foreach (var key in obj.Select(p => p.Key).ToList())
            {
                var child = obj[key];
                if (child is JsonValue v && v.TryGetValue<string>(out var s)) { if (s.Contains('{')) obj[key] = Sub(s); }
                else if (child is not null) ReplaceTokens(child, names, shortNames, unresolved);
            }
        }
        else if (node is JsonArray arr)
        {
            for (int i = 0; i < arr.Count; i++)
            {
                var child = arr[i];
                if (child is JsonValue v && v.TryGetValue<string>(out var s)) { if (s.Contains('{')) arr[i] = Sub(s); }
                else if (child is not null) ReplaceTokens(child, names, shortNames, unresolved);
            }
        }
    }

    /// <summary>
    /// Makes each location's <see cref="LocationSpec"/> agree with the bible: id and name copied, one exit per
    /// graph connection in both directions, NPCs placed as occupants of their home zone.
    /// </summary>
    public static void SyncSpecs(AdventureBible bible)
    {
        foreach (var l in bible.Locations)
        {
            l.Spec.Id = l.Id;
            if (l.Name.Length > 0) l.Spec.Name = l.Name;
            if (l.Spec.Description.Length == 0) l.Spec.Description = l.Summary;
        }
        // The exit that leads INTO a location carries that entrance's hidden/locked flags; the way back out is plain.
        foreach (var l in bible.Locations)
            foreach (var e in l.Entrances)
                if (bible.Location(e.From) is { } from) EnsureExit(from, l, e, inbound: false);
        foreach (var l in bible.Locations)
            foreach (var e in l.Entrances)
                if (bible.Location(e.From) is { } from) EnsureExit(l, from, e, inbound: true);
        foreach (var n in bible.Npcs)
        {
            var home = bible.Location(n.HomeLocationId);
            if (home is null || home.Spec.Zones.Count == 0) continue;
            var zone = home.Spec.Zones.FirstOrDefault(z => z.Id == n.HomeZoneId);
            if (zone is null || home.Spec.Zones.Any(z => z.Occupants.Contains(n.Id))) continue;
            zone.Occupants.Add(n.Id);
        }
    }

    private static void EnsureExit(BibleLocation at, BibleLocation to, BibleEntrance e, bool inbound)
    {
        if (at.Spec.Exits.Any(x => x.ToLocationId == to.Id)) return;
        at.Spec.Exits.Add(new ExitSpec
        {
            Id = "exit_" + Ids.Local(to.Id),
            Label = (to.Name.Length > 0 ? to.Name : to.Epithet) + (e.Kind.Length > 0 ? $" ({e.Kind})" : ""),
            ToLocationId = to.Id,
            Locked = e.Locked,
            // A hidden way in is hidden from the outside; from the inside it is just a way out.
            Hidden = e.Hidden && !inbound,
        });
    }
}
