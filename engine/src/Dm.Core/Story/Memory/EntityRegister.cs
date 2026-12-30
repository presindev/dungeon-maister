using System.Text.Json.Serialization;
using Dm.Core.Story.Text;

namespace Dm.Core.Story.Memory;

public static class EntityKinds
{
    public const string Npc = "npc", Pc = "pc", Location = "location", Item = "item", Faction = "faction", Thread = "thread",
        Promise = "promise", Secret = "secret", Clock = "clock";
    public static readonly string[] All = { Npc, Pc, Location, Item, Faction, Thread, Promise, Secret, Clock };

    public static string FromId(string id) => Ids.Prefix(id) switch
    {
        Ids.Npc => Npc, Ids.Pc => Pc, Ids.Location => Location, Ids.Item => Item, Ids.Faction => Faction,
        Ids.Thread => Thread, Ids.Promise => Promise, Ids.Secret => Secret, Ids.Clock => Clock, _ => "",
    };
}

public static class AliasKinds
{
    public const string Name = "name", Nickname = "nickname", Description = "description", PlayerPhrase = "player_phrase";
}

public sealed class Alias
{
    public string Text { get; set; } = "";
    public string Kind { get; set; } = AliasKinds.Name;
    /// <summary>Event or utterance id that introduced the alias.</summary>
    public string? Origin { get; set; }
}

public sealed class VoiceSheet
{
    public string Register { get; set; } = "";
    public List<string> Tics { get; set; } = new();
    public List<string> NeverSays { get; set; } = new();
    public string Sample { get; set; } = "";
}

/// <summary>Descriptive, non-factual sheet data for people: how they sound and look. Facts hold what is true about them.</summary>
public sealed class NpcSheet
{
    public string Role { get; set; } = "";
    public string? Culture { get; set; }
    public string? Gender { get; set; }
    public string? FactionId { get; set; }
    public string Method { get; set; } = "";
    public string Appearance { get; set; } = "";
    public VoiceSheet Voice { get; set; } = new();
    public string? StatBlockRef { get; set; }
    public bool Companion { get; set; }
}

public sealed class Entity
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Given name for people, natural short form otherwise.</summary>
    public string? ShortName { get; set; }
    public string OneLine { get; set; } = "";
    public List<Alias> Aliases { get; set; } = new();
    public NpcSheet? Sheet { get; set; }
    public string IntroducedEvent { get; set; } = "";
    /// <summary>False until the party has met or heard of it; unknown entities never seed from player text.</summary>
    public bool KnownToParty { get; set; } = true;
    /// <summary>Scene number in which the entity was last present or touched.</summary>
    public int LastSeenScene { get; set; } = -1;
    public long? LastSeenWorldMinutes { get; set; }

    public IEnumerable<string> AllNames()
    {
        if (Name.Length > 0) yield return Name;
        if (!string.IsNullOrEmpty(ShortName)) yield return ShortName!;
        foreach (var a in Aliases) yield return a.Text;
    }
}

public sealed class SeedHit
{
    public string EntityId { get; set; } = "";
    /// <summary>The alias or tokens that fired.</summary>
    public string Alias { get; set; } = "";
    /// <summary>"alias" for an exact folded alias match, "overlap" for token overlap.</summary>
    public string Match { get; set; } = "alias";
    /// <summary>Other entities the same alias resolves to; non-empty means the reference is ambiguous.</summary>
    public List<string> Alternatives { get; set; } = new();
    public int TokenIndex { get; set; }
    public int TokenCount { get; set; }
}

public sealed class SeedMiss
{
    public string Phrase { get; set; } = "";
    public string? NearestId { get; set; }
}

public sealed class SeedResult
{
    public List<SeedHit> Hits { get; set; } = new();
    public List<SeedMiss> Misses { get; set; } = new();
}

/// <summary>
/// Every named thing in the campaign, with the aliases people actually use for it. Lookup is case- and
/// accent-folded. This is the dictionary the name validator and the context seeder both read.
/// </summary>
public sealed class EntityRegister
{
    public List<Entity> Entities { get; set; } = new();
    /// <summary>Capitalised terms that are not entities but are legitimate in narration (culture names, titles of festivals, deity names).</summary>
    public List<string> Vocabulary { get; set; } = new();

    private Dictionary<string, Entity>? _byId;
    private Dictionary<string, List<string>>? _aliasIndex;   // folded alias → entity ids
    private int _aliasStamp = -1;

    private static readonly HashSet<string> Titles = new(StringComparer.Ordinal)
    {
        "brother","sister","father","mother","captain","sergeant","lord","lady","sir","dame","master","mistress","elder","bailiff","warden","judge",
        "doctor","old","young","aunt","uncle","granny","abbot","abbess","prior","reeve","factor","magistrate","widow","goodman","goodwife",
        "hermano","hermana","padre","madre","capitan","sargento","don","dona","senor","senora","maestro","maestra","viejo","vieja","tio","tia","abuela","abuelo","juez",
    };

    public static bool IsTitle(string folded) => Titles.Contains(folded);

    private Dictionary<string, Entity> ById()
    {
        if (_byId is null || _byId.Count != Entities.Count)
        {
            _byId = new Dictionary<string, Entity>(Entities.Count);
            foreach (var e in Entities) _byId[e.Id] = e;
        }
        return _byId;
    }

    public Entity? Get(string? id) => id is not null && ById().TryGetValue(id, out var e) ? e : null;
    public bool Contains(string? id) => Get(id) is not null;
    public string NameOf(string? id) => Get(id)?.Name is { Length: > 0 } n ? n : id ?? "";

    public Entity Add(Entity entity)
    {
        if (string.IsNullOrWhiteSpace(entity.Id)) throw new ArgumentException("Entity needs an id.");
        if (Contains(entity.Id)) throw new InvalidOperationException($"Entity '{entity.Id}' is already registered.");
        if (entity.Kind.Length == 0) entity.Kind = EntityKinds.FromId(entity.Id);
        Entities.Add(entity);
        Invalidate();
        return entity;
    }

    public bool AddAlias(string entityId, string alias, string kind = AliasKinds.Nickname, string? origin = null)
    {
        var e = Get(entityId);
        string folded = TextNorm.Fold(alias);
        if (e is null || folded.Length == 0) return false;
        if (e.AllNames().Any(n => TextNorm.Fold(n) == folded)) return false;
        e.Aliases.Add(new Alias { Text = alias.Trim(), Kind = kind, Origin = origin });
        Invalidate();
        return true;
    }

    public void Invalidate()
    {
        _byId = null;
        _aliasIndex = null;
    }

    private static int Stamp(List<Entity> entities)
    {
        int s = entities.Count;
        foreach (var e in entities) s = unchecked(s * 31 + e.Aliases.Count + e.Name.Length);
        return s;
    }

    /// <summary>
    /// Folded lookup keys of an entity: every name and alias, each also without leading articles and titles,
    /// and for people the individual name parts (so "Kell" finds "Ostrava Kell").
    /// </summary>
    private static IEnumerable<string> Keys(Entity e)
    {
        foreach (var name in e.AllNames())
        {
            var tokens = TextNorm.Tokens(name);
            if (tokens.Count == 0) continue;
            yield return string.Join(' ', tokens);
            int skip = 0;
            while (skip < tokens.Count - 1 && (TextNorm.IsStopword(tokens[skip]) || IsTitle(tokens[skip]))) skip++;
            if (skip > 0) yield return string.Join(' ', tokens.Skip(skip));
        }
        if (e.Kind is EntityKinds.Npc or EntityKinds.Pc)
        {
            foreach (var t in TextNorm.Tokens(e.Name))
                if (t.Length >= 3 && !TextNorm.IsStopword(t) && !IsTitle(t)) yield return t;
        }
    }

    private Dictionary<string, List<string>> AliasIndex()
    {
        int stamp = Stamp(Entities);
        if (_aliasIndex is not null && stamp == _aliasStamp) return _aliasIndex;
        var index = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var e in Entities)
            foreach (var key in Keys(e).Distinct())
            {
                if (!index.TryGetValue(key, out var ids)) index[key] = ids = new List<string>();
                if (!ids.Contains(e.Id)) ids.Add(e.Id);
            }
        _aliasIndex = index;
        _aliasStamp = stamp;
        return index;
    }

    /// <summary>All entities an exact (folded) name or alias refers to. More than one means ambiguous.</summary>
    public IReadOnlyList<string> Resolve(string text)
    {
        var tokens = TextNorm.Tokens(text);
        if (tokens.Count == 0) return Array.Empty<string>();
        var index = AliasIndex();
        if (index.TryGetValue(string.Join(' ', tokens), out var ids)) return ids;
        int skip = 0;
        while (skip < tokens.Count - 1 && (TextNorm.IsStopword(tokens[skip]) || IsTitle(tokens[skip]))) skip++;
        if (skip > 0 && index.TryGetValue(string.Join(' ', tokens.Skip(skip)), out ids)) return ids;
        return Array.Empty<string>();
    }

    /// <summary>
    /// Whether these words, in this order, are a piece of a registered name as people shorten them: "the Propsetters" and "Brak Pit"
    /// for "The Propsetters of Brak Pit", "Bran" for "Brannoc". Only words the name itself capitalises count.
    /// </summary>
    public bool IsPartOfAName(IReadOnlyList<string> tokens)
    {
        if (tokens.Count == 0) return false;
        foreach (var e in Entities)
            foreach (string name in e.AllNames())
            {
                var words = TextNorm.Words(name);
                for (int i = 0; i + tokens.Count <= words.Count; i++)
                {
                    bool same = true;
                    for (int k = 0; k < tokens.Count && same; k++) same = words[i + k].Raw.Length > 0 && char.IsUpper(words[i + k].Raw[0]) && words[i + k].Folded == tokens[k];
                    if (same) return true;
                }
                if (tokens.Count == 1 && tokens[0].Length >= 4 && e.Kind is EntityKinds.Npc or EntityKinds.Pc && words.Count > 0 && words[0].Folded.StartsWith(tokens[0], StringComparison.Ordinal) && words[0].Folded.Length - tokens[0].Length >= 2) return true;
            }
        return false;
    }

    public bool IsVocabulary(string phrase)
    {
        string folded = TextNorm.Fold(phrase);
        foreach (var v in Vocabulary) if (TextNorm.Fold(v) == folded) return true;
        return false;
    }

    /// <summary>
    /// Finds entity references in free text. Aliases are matched longest first on folded tokens; what is left
    /// is matched by token overlap against alias and one-line words. Phrases that look like a reference but
    /// resolve to nothing are returned as misses with the nearest entity.
    /// </summary>
    /// <param name="prefer">Ranks ambiguous candidates (higher first): typically present &gt; alive &gt; recently seen.</param>
    /// <param name="partyOnly">Only seed entities the party knows of.</param>
    public SeedResult Seed(string? text, Func<string, int>? prefer = null, bool partyOnly = false)
    {
        var result = new SeedResult();
        var words = TextNorm.Words(text);
        if (words.Count == 0) return result;
        var index = AliasIndex();
        int maxLen = 1;
        foreach (var k in index.Keys) maxLen = Math.Max(maxLen, k.Count(c => c == ' ') + 1);
        var used = new bool[words.Count];
        var seen = new HashSet<string>();

        List<string> Filter(List<string> ids)
        {
            var list = partyOnly ? ids.Where(id => Get(id)?.KnownToParty ?? false).ToList() : new List<string>(ids);
            if (prefer is not null && list.Count > 1)
            {
                int best = list.Max(prefer);
                var top = list.Where(id => prefer(id) == best).ToList();
                // Keep the losers as alternatives so the caller can still say the reference was ambiguous.
                list = top.Concat(list.Where(id => prefer(id) != best)).ToList();
                if (top.Count == 1) return new List<string> { top[0] }.Concat(list.Skip(1).Select(x => "~" + x)).ToList();
            }
            return list;
        }

        for (int i = 0; i < words.Count; i++)
        {
            for (int len = Math.Min(maxLen, words.Count - i); len >= 1; len--)
            {
                string key = string.Join(' ', words.Skip(i).Take(len).Select(w => w.Folded));
                if (!index.TryGetValue(key, out var ids)) continue;
                if (len == 1 && TextNorm.IsStopword(key)) continue;
                var filtered = Filter(ids);
                if (filtered.Count == 0) continue;
                var winners = filtered.Where(x => !x.StartsWith('~')).ToList();
                var losers = filtered.Where(x => x.StartsWith('~')).Select(x => x[1..]).ToList();
                foreach (var id in winners)
                {
                    if (!seen.Add(id)) continue;
                    result.Hits.Add(new SeedHit
                    {
                        EntityId = id, Alias = key, Match = "alias", TokenIndex = i, TokenCount = len,
                        Alternatives = winners.Where(x => x != id).Concat(losers).ToList(),
                    });
                }
                for (int k = i; k < i + len; k++) used[k] = true;
                i += len - 1;
                break;
            }
        }

        // Noun phrases the alias pass did not consume: "the red priest", "ese monje viejo", or a capitalised unknown name.
        foreach (var (start, count, proper) in ReferencePhrases(words, used))
        {
            var phraseWords = words.Skip(start).Take(count).ToList();
            var content = phraseWords.Select(w => TextNorm.Stem(w.Folded)).Where(t => t.Length >= 3 && !TextNorm.IsStopword(t)).Distinct().ToList();
            if (content.Count == 0) continue;
            string phrase = string.Join(' ', phraseWords.Select(w => w.Raw));
            string? bestId = null;
            int bestScore = 0;
            bool bestFull = false;
            foreach (var e in Entities)
            {
                if (partyOnly && !e.KnownToParty) continue;
                var bag = new HashSet<string>(StringComparer.Ordinal);
                foreach (var n in e.AllNames()) foreach (var t in TextNorm.ContentTokens(n)) bag.Add(t);
                int nameScore = content.Count(bag.Contains);
                foreach (var t in TextNorm.ContentTokens(e.OneLine)) bag.Add(t);
                if (e.Sheet is not null) foreach (var t in TextNorm.ContentTokens(e.Sheet.Role)) bag.Add(t);
                int score = content.Count(bag.Contains) * 2 + nameScore + (prefer?.Invoke(e.Id) > 0 ? 1 : 0);
                bool full = content.All(bag.Contains);
                if (content.Count(bag.Contains) == 0) continue;
                if (score > bestScore || (score == bestScore && full && !bestFull))
                {
                    bestScore = score;
                    bestId = e.Id;
                    bestFull = full;
                }
            }
            if (bestId is not null && bestFull)
            {
                if (seen.Add(bestId))
                    result.Hits.Add(new SeedHit { EntityId = bestId, Alias = phrase, Match = "overlap", TokenIndex = start, TokenCount = count });
            }
            else if (bestId is not null)
                result.Misses.Add(new SeedMiss { Phrase = phrase, NearestId = bestId });
            else if (proper && !IsVocabulary(phrase))
                result.Misses.Add(new SeedMiss { Phrase = phrase, NearestId = NearestByName(phrase, partyOnly) });
        }
        return result;
    }

    private static readonly HashSet<string> Determiners = new(StringComparer.Ordinal)
    {
        "the","that","this","those","these","el","la","los","las","ese","esa","esos","esas","aquel","aquella","este","esta","al","del",
    };

    /// <summary>Candidate reference phrases among unused words: determiner + up to three content words, or a run of capitalised words that is not sentence-initial.</summary>
    private static IEnumerable<(int Start, int Count, bool Proper)> ReferencePhrases(List<Word> words, bool[] used)
    {
        int i = 0;
        while (i < words.Count)
        {
            if (used[i]) { i++; continue; }
            var w = words[i];
            if (Determiners.Contains(w.Folded))
            {
                int j = i + 1;
                while (j < words.Count && j - i <= 3 && !used[j] && !TextNorm.IsStopword(words[j].Folded) && ContiguousWords(words, j - 1, j)) j++;
                if (j > i + 1) { yield return (i + 1, j - i - 1, false); i = j; continue; }
            }
            else if (!w.SentenceStart && w.Raw.Length > 1 && char.IsUpper(w.Raw[0]) && !TextNorm.IsStopword(w.Folded))
            {
                int j = i + 1;
                while (j < words.Count && !used[j] && char.IsUpper(words[j].Raw[0]) && ContiguousWords(words, j - 1, j)) j++;
                yield return (i, j - i, true);
                i = j;
                continue;
            }
            i++;
        }
    }

    /// <summary>True when no sentence break separates the two words (the later one is not flagged as a sentence start).</summary>
    private static bool ContiguousWords(List<Word> words, int a, int b) => !words[b].SentenceStart;

    /// <summary>Closest entity by edit distance on names; used for the "nearest" half of a miss line.</summary>
    public string? NearestByName(string phrase, bool partyOnly = false)
    {
        string folded = TextNorm.Fold(phrase);
        string? best = null;
        double bestScore = 0.45;   // below this similarity we report no neighbour at all
        foreach (var e in Entities)
        {
            if (partyOnly && !e.KnownToParty) continue;
            foreach (var key in Keys(e))
            {
                int dist = TextNorm.Levenshtein(folded, key);
                double sim = 1.0 - (double)dist / Math.Max(folded.Length, key.Length);
                if (sim > bestScore) { bestScore = sim; best = e.Id; }
            }
        }
        return best;
    }

    public IEnumerable<Entity> OfKind(string kind) => Entities.Where(e => e.Kind == kind);
}
