using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Data;
using Dm.Core.Story;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using DmGame.UI;
using DmGame.UI.Models;

namespace DmGame.Game;

// Shell view models (title, shelf, pause, saves, new campaign, ending, death). Real data only; fields the engine
// has no source for (play time, "last decision") stay empty.
public static partial class Adapters
{
    static string ShClock(long minutes) { long m = ((minutes % 1440) + 1440) % 1440; return $"{m / 60:00}:{m % 60:00}"; }

    static string ShWhen(long minutes) => When(minutes);

    static string ShDayPart(long minutes)
    {
        string s = WorldTime.Format(minutes);
        int a = s.IndexOf('('), b = s.IndexOf(')');
        return a >= 0 && b > a ? s[(a + 1)..b] : "";
    }

    static string ShRealTime(string utc)
    {
        if (!DateTime.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t)) return utc;
        var local = t.ToLocalTime();
        var today = DateTime.Now.Date;
        if (local.Date == today) return "Today, " + local.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (local.Date == today.AddDays(-1)) return "Yesterday, " + local.ToString("HH:mm", CultureInfo.InvariantCulture);
        return local.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
    }

    static string ShThemeOf(string theme, string kind)
    {
        string t = (theme + " " + kind).ToLowerInvariant();
        if (t.Contains("snow") || t.Contains("ice") || t.Contains("frost") || t.Contains("winter")) return "frost";
        if (t.Contains("swamp") || t.Contains("forest") || t.Contains("wild") || t.Contains("village")) return "moss";
        if (t.Contains("crypt") || t.Contains("temple")) return "violet";
        if (t.Contains("mine") || t.Contains("cave") || t.Contains("tavern")) return "ember";
        if (t.Contains("ruin") || t.Contains("road") || t.Contains("camp")) return "sand";
        return "frost";
    }

    /// <summary>Latest branch (by revision) of every campaign.</summary>
    static List<CampaignHeader> ShLatest(CampaignStore store) =>
        store.ListCampaigns().GroupBy(c => c.CampaignId).Select(g => g.OrderByDescending(c => c.Revision).First())
            .OrderByDescending(c => c.UpdatedUtc, StringComparer.Ordinal).ToList();

    static CampaignState? ShState(CampaignStore store, CampaignHeader h)
    {
        try { return CampaignState.Deserialize(store.Load(h.CampaignId, h.BranchId).StateJson); }
        catch (Exception) { return null; }
    }

    public static (string CampaignId, string BranchId) SplitCardId(string cardId)
    {
        int i = cardId.LastIndexOf('|');
        return i < 0 ? (cardId, "main") : (cardId[..i], cardId[(i + 1)..]);
    }

    public static TitleVm Title(GamePacks packs, CampaignStore store, ModelStatusVm model)
    {
        var latest = ShLatest(store);
        ContinueVm? cont = null;
        if (latest.Count > 0)
        {
            var h = latest[0];
            var st = ShState(store, h);
            string place = st is not null && st.Locations.TryGetValue(st.CurrentLocationId, out var map) ? map.Name : "";
            if (st?.Ended is null) cont = new ContinueVm($"{h.CampaignId}|{h.BranchId}", h.Title, place, ShWhen(h.WorldMinutes));
        }
        return new TitleVm(CampaignState.EngineVersion, model, cont, latest.Count > 0);
    }

    public static ShelfVm Shelf(GamePacks packs, CampaignStore store)
    {
        var cards = new List<CampaignCardVm>();
        foreach (var h in ShLatest(store))
        {
            var st = ShState(store, h);
            string place = "", theme = "frost";
            int level = 1;
            var faces = new List<PartyFaceVm>();
            if (st is not null)
            {
                if (st.Locations.TryGetValue(st.CurrentLocationId, out var map)) { place = map.Name; theme = ShThemeOf(map.Theme, map.Kind); }
                foreach (var m in st.Party) faces.Add(new PartyFaceVm(m.Name, PortraitKey(m.Id), m.Dead));
                if (st.Creatures.TryGetValue(st.PlayerId, out var pc)) level = pc.Level;
            }
            cards.Add(new CampaignCardVm($"{h.CampaignId}|{h.BranchId}", h.Title, place, WorldTime.Day(h.WorldMinutes), "", h.Summary ?? "", level, theme, faces,
                ShRealTime(h.UpdatedUtc), st?.Ended is not null));
        }
        return new ShelfVm(cards, cards.Count > 0 ? cards[0].Id : "");
    }

    public static PauseVm Pause(SceneView v, string lastSaved) => new(v.Title, v.LocationName, ShWhen(v.WorldMinutes), v.Ended is null, lastSaved);

    public static SaveTimelineVm Saves(GameSession session)
    {
        var all = session.ListCheckpoints().OrderBy(c => c.CreatedUtc, StringComparer.Ordinal).ThenBy(c => c.Revision).ToList();
        var lanes = new Dictionary<string, int>();
        var lastOnBranch = new Dictionary<string, string>();
        var nodes = new List<SaveNodeVm>();
        var places = session.CheckpointPlaces();
        string place = session.State.Locations.TryGetValue(session.State.CurrentLocationId, out var map) ? map.Name : "";
        foreach (var c in all)
        {
            if (!lanes.TryGetValue(c.BranchId, out int lane)) lanes[c.BranchId] = lane = lanes.Count;
            // A new branch hangs off the newest earlier checkpoint with a lower-or-equal revision (the engine does not store the fork point).
            string? parent = lastOnBranch.GetValueOrDefault(c.BranchId)
                             ?? nodes.LastOrDefault(n => all.First(x => x.CheckpointId == n.Id).Revision <= c.Revision)?.Id;
            string label = c.Label;
            string kind = c.Auto ? (label.StartsWith("Arrived", StringComparison.OrdinalIgnoreCase) ? "scene" : "auto") : "manual";
            string where = label.StartsWith("Arrived at ", StringComparison.OrdinalIgnoreCase) ? label["Arrived at ".Length..] : "";
            var at = places.GetValueOrDefault(c.CheckpointId);
            if (where.Length == 0) where = at.LocationName ?? "";
            nodes.Add(new SaveNodeVm(c.CheckpointId, parent, lane, c.BranchId, WorldTime.Day(at.WorldMinutes), ShClock(at.WorldMinutes), where, label, kind, ShRealTime(c.CreatedUtc), ""));
            lastOnBranch[c.BranchId] = c.CheckpointId;
        }
        // Head: the newest checkpoint on the branch being played (the engine does not mark a head).
        string head = nodes.LastOrDefault(n => n.BranchName == session.BranchId)?.Id ?? nodes.LastOrDefault()?.Id ?? "";
        return new SaveTimelineVm(session.State.Meta.Title, nodes, head, head);
    }

    static string ShAbilities(IEnumerable<Ability> list) => string.Join(", ", list.Select(a => a.ToString().ToUpperInvariant()));

    static string ShFirstSentence(string text)
    {
        text = (text ?? "").Trim();
        int i = text.IndexOf(". ", StringComparison.Ordinal);
        return i > 0 && i < 160 ? text[..(i + 1)] : text.Length > 160 ? text[..157] + "…" : text;
    }

    static string ShIcon(string preferred, string fallback) => Icons.Has(preferred) ? preferred : fallback;

    /// <summary>
    /// The Spanish name of a rulepack species, class or background. The rulepack is English (SRD 5.2.1 text); these
    /// are the names only, so the choices read in the player's language. Descriptions stay as the rulepack has them.
    /// </summary>
    public static string RuleName(string id, string name) => Loc.Language != "es" ? name : id switch
    {
        "dwarf" => "Enano", "elf" => "Elfo", "halfling" => "Mediano", "human" => "Humano", "orc" => "Orco", "gnome" => "Gnomo", "dragonborn" => "Dracónido", "tiefling" => "Tiefling", "goliath" => "Goliat",
        "cleric" => "Clérigo", "fighter" => "Guerrero", "rogue" => "Pícaro", "wizard" => "Mago", "barbarian" => "Bárbaro", "bard" => "Bardo", "druid" => "Druida", "monk" => "Monje",
        "paladin" => "Paladín", "ranger" => "Explorador", "sorcerer" => "Hechicero", "warlock" => "Brujo",
        "acolyte" => "Acólito", "criminal" => "Criminal", "sage" => "Erudito", "soldier" => "Soldado",
        _ => name,
    };

    public static NewCampaignVm NewCampaign(GamePacks packs, string language)
    {
        var rules = packs.Rules;
        var species = rules.Species.Values.OrderBy(s => s.Name).Select(s => new OptionVm(s.Id, RuleName(s.Id, s.Name), ShFirstSentence(s.Description), ShIcon(s.Id, "sheet"),
            string.Join(", ", s.Traits.Take(3).Select(t => rules.Features.TryGetValue(t, out var f) ? f.Name : Title(t))),
            s.Lineages.Count == 0 ? null : s.Lineages.Select(l => new OptionVm(l.Id, l.Name, l.Description)).ToList())).ToList();
        var classes = rules.Classes.Values.OrderBy(c => c.Name).Select(c => new OptionVm(c.Id, RuleName(c.Id, c.Name), ShFirstSentence(c.Description),
            ShIcon(c.Id, c.Id switch { "fighter" or "barbarian" or "paladin" or "ranger" or "monk" => "attack", "rogue" => "hide", "cleric" => "radiant", _ => "spell" }))).ToList();
        var backgrounds = rules.Backgrounds.Values.OrderBy(b => b.Name).Select(b => new OptionVm(b.Id, RuleName(b.Id, b.Name), ShFirstSentence(b.Description), ShIcon(b.Id, "sheet"),
            string.Join(", ", b.SkillProficiencies.Select(s => rules.Skills.TryGetValue(s, out var sd) ? sd.Name : Title(s))))).ToList();
        var abilities = new Dictionary<string, AbilitySummaryVm>();
        foreach (var c in rules.Classes.Values)
        {
            var a = c.Defaults.Abilities ?? new AbilityScores();
            abilities[c.Id] = new AbilitySummaryVm(new[] { a.Str, a.Dex, a.Con, a.Int, a.Wis, a.Cha }, c.HitDie, ShAbilities(c.SaveProficiencies), ShAbilities(c.PrimaryAbilities), c.Defaults.Background);
        }

        var names = new List<string>();
        try
        {
            var rng = new Rng((ulong)DateTime.UtcNow.Ticks);
            var registry = new NameRegistry();
            var cultures = packs.Names.CultureIds;
            for (int i = 0; i < 6 && cultures.Count > 0; i++)
            {
                var minted = packs.NameGenerator.Mint(new NameRequest(NameKind.Person, cultures[i % cultures.Count]), rng, registry);
                if (minted.Full.Length > 0) names.Add(minted.Full);
            }
        }
        catch (Exception) { /* suggestions are optional */ }

        bool es = language == "es";
        var tones = (es
            ? new[] { ("warm", "Cálido", "Hogares, comidas y motes; lo amenazado merece conservarse."), ("grim", "Sombrío", "Inviernos duros, decisiones duras."), ("eerie", "Inquietante", "Algo va mal al borde de la luz."),
                      ("heroic", "Heroico", "Mucho en juego y gestas valientes."), ("intrigue", "Intriga", "Favores, libros de cuentas y enemigos sonrientes."), ("mystery", "Misterio", "Pistas, mentiras y una verdad que las explica."),
                      ("whimsical", "Fantasioso", "No se descartan los gansos parlantes."), ("bawdy", "Pícaro", "Humor terrenal y dignidades pinchadas."), ("tragic", "Trágico", "Buena gente, malas cartas.") }
            : new[] { ("warm", "Warm", "Hearths, meals and nicknames; the threat is to something worth keeping."), ("grim", "Grim", "Hard winters, hard choices, and costs that stay paid."), ("eerie", "Eerie", "Wrongness at the edge of the lamplight."),
                      ("heroic", "Heroic", "Big stakes, brave stands."), ("intrigue", "Intrigue", "Favours, ledgers and smiling enemies."), ("mystery", "Mystery", "Clues, lies and a truth that fits all of them."),
                      ("whimsical", "Whimsical", "Talking geese are not out of the question."), ("bawdy", "Bawdy", "Earthy humour, dignity punctured early and often."), ("tragic", "Tragic", "Good people, bad odds.") })
            .Select(t => new OptionVm(t.Item1, t.Item2, t.Item3)).ToList();
        var lengths = (es
            ? new[] { ("short", "Una velada", "Unas tres horas: una situación apretada."), ("medium", "Varias sesiones", "Unas diez horas."), ("long", "Un camino largo", "Un arco de campaña.") }
            : new[] { ("short", "One evening", "About three hours: one tight situation."), ("medium", "A few sessions", "Ten hours or so."), ("long", "A long road", "A campaign arc.") })
            .Select(t => new OptionVm(t.Item1, t.Item2, t.Item3)).ToList();
        var challenges = (es
            ? new[] { ("gentle", "Suave", "Combates indulgentes."), ("balanced", "Equilibrado", "Las reglas tal cual; se puede morir."), ("harsh", "Duro", "Poco descanso, enemigos listos.") }
            : new[] { ("gentle", "Gentle", "Forgiving fights."), ("balanced", "Balanced", "The rules as written; death is possible."), ("harsh", "Harsh", "Scarce rest, clever enemies.") })
            .Select(t => new OptionVm(t.Item1, t.Item2, t.Item3)).ToList();
        var premises = es
            ? new[] { "Un pueblo de canal helado donde la persona más amable no deja marcharse a nadie.", "Una feria de aldea, un premio robado y un juez que miente.", "Una mina cerrada de la que sigue saliendo humo." }
            : new[] { "A frozen canal town where the kindest person in it will not let anyone leave.", "A village fair, a stolen prize and a judge who is lying.", "A sealed mine that still breathes smoke." };
        var heroes = es
            ? new[] { "una clériga enana testaruda que fue soldado", "un pícaro mediano que debe dinero a todo el mundo", "una maga joven que huyó de su maestro" }
            : new[] { "a stubborn dwarf cleric who used to be a soldier", "a halfling rogue who owes everyone money", "a young wizard who ran away from her master" };

        string defSpecies = rules.Species.ContainsKey("human") ? "human" : species.FirstOrDefault()?.Id ?? "";
        string defClass = rules.Classes.ContainsKey("fighter") ? "fighter" : classes.FirstOrDefault()?.Id ?? "";
        string defBackground = rules.Classes.TryGetValue(defClass, out var dc) && rules.Backgrounds.ContainsKey(dc.Defaults.Background) ? dc.Defaults.Background : backgrounds.FirstOrDefault()?.Id ?? "";
        var defaults = new NewCampaignRequestVm("", false, es ? "es" : "en", new[] { "warm" }, "short", "balanced", "guided", "", defSpecies, defClass, defBackground, names.FirstOrDefault() ?? "");
        return new NewCampaignVm(tones, lengths, challenges, species, classes, backgrounds, abilities, premises, heroes, names, defaults);
    }

    public static EndingVm Ending(GameSession session, SceneView v)
    {
        var state = session.State;
        var story = state.Story;
        var end = v.Ended ?? state.Ended;
        var bibleEnding = end is null ? null : story.Bible.Endings.FirstOrDefault(e => e.Id == end.EndingId);
        string outcome = end?.Label is { Length: > 0 } l ? l : bibleEnding?.Label ?? "";
        bool playerDead = state.Creatures.TryGetValue(state.PlayerId, out var pc) && pc.Dead;
        string id = (end?.EndingId ?? "").ToLowerInvariant();
        string tone = playerDead || id.Contains("defeat") || id.Contains("death") ? "tragic" : id.Contains("victory") || id.Contains("triumph") ? "triumph" : "open";

        var sum = session.EndingSummary();
        var epilogue = new List<string>(sum?.Epilogue ?? new());
        if (epilogue.Count == 0)
        {
            // An ending the engine declared by itself has no epilogue: its reason ("defeat" and "death" are the
            // engine's own words, not prose) and the last narration the player read.
            if (end?.Reason is { Length: > 0 } reason && reason is not ("defeat" or "death")) epilogue.Add(reason);
            foreach (var j in state.Journal.Where(j => j.Kind == "narration").TakeLast(2)) epilogue.Add(j.Text);
        }

        var fates = new List<FateVm>();
        foreach (var m in state.Party) fates.Add(new FateVm(m.Name, PortraitKey(m.Id), "", m.Dead ? "dead" : "alive"));
        foreach (var e in story.Register.OfKind(EntityKinds.Npc).Where(e => e.KnownToParty && e.LastSeenScene >= 0 && !state.PartyIds.Contains(e.Id)).Take(8))
        {
            bool dead = (state.Creatures.TryGetValue(e.Id, out var c) && c.Dead) || !story.IsAlive(e.Id);
            fates.Add(new FateVm(story.PublicName(e.Id), PortraitKey(e.Id), PlayerJournal.Occupation(story, e.Id), dead ? "dead" : "alive"));
        }
        var clocks = (sum?.Clocks ?? new()).Select(c => new EndingClockVm(c.Name, c.Segments, c.Filled, c.Consequence)).ToList();
        var loose = (sum?.LooseThreads ?? new()).Concat(sum?.OpenPromises ?? new()).ToList();
        bool es = session.State.Meta.Language == "es";
        string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        var stats = new List<StatVm>
        {
            new(es ? "Días" : "Days", N(sum?.Day ?? WorldTime.Day(state.WorldMinutes)), "clock"),
            new(es ? "Turnos" : "Turns", N(state.TurnCount), "story"),
            new(es ? "Tiradas" : "Checks rolled", N(sum?.Checks ?? 0), "d20"),
            new(es ? "Lugares vistos" : "Places seen", N(state.Locations.Count), "map"),
        };
        if (pc is not null) stats.Add(new StatVm(es ? "Nivel" : "Level", N(pc.Level), "star"));
        return new EndingVm(state.Meta.Title, outcome, tone, epilogue, fates, clocks, loose, stats, !playerDead);
    }

    public static DeathVm Death(SceneView v)
    {
        var pc = v.Party.FirstOrDefault(p => p.IsPlayer) ?? v.Party.FirstOrDefault();
        var companions = v.Party.Where(p => !p.IsPlayer).Select(p =>
        {
            bool ok = !p.Sheet.Dead;
            return new SuccessorVm(p.Sheet.Id, p.Sheet.Name, PortraitKey(p.Sheet.Id), $"Level {p.Sheet.Level}", ok, ok ? "" : "Dead");
        }).ToList();
        return new DeathVm(pc?.Sheet.Name ?? "", pc is null ? "" : PortraitKey(pc.Sheet.Id), "", "", v.LocationName, companions);
    }
}
