using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>
/// Turns a <see cref="LocationSpec"/> into a concrete, validated <see cref="LocationMap"/>, deterministically
/// from the given <see cref="Rng"/>. Exactly two 32-bit draws are taken from the caller's stream (a master seed);
/// every attempt and pass then runs on its own sub-stream, so the caller's stream position never depends on
/// how hard the map was to build. Never throws on odd specs: unknown keys are dropped, sizes adapted, and a
/// simple guaranteed layout is used as the last resort — all recorded in the <see cref="GenerationReport"/>.
/// </summary>
public static class MapGenerator
{
    private static readonly System.Text.RegularExpressions.Regex UnderTheSky = new(
        @"\b(?:open to the (?:sky|air|weather|rain|stars)|open[- ]air|under the (?:open )?sky|roofless|no roof|without a roof|(?:cut|carved|hewn) (?:in|into) (?:the )?(?:\w+ )?(?:rock|cliff|hill|hillside|quarry)(?: face| wall)?|quarry wall|cliff face|hilltop|al aire libre|a cielo abierto|sin techo|(?:tallad|excavad|labrad)[oa] en (?:la )?(?:roca|ladera))\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex Buried = new(
        @"\b(?:underground|buried|beneath|sunken|crypts?|vaults?|vaulted|caverns?|cellars?|catacombs?|subterr[aá]ne[oa]s?|enterrad[oa]s?|criptas?|b[oó]vedas?|cavernas?)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex BathWords = new(
        @"\b(?:bath(?:s|ing|ers?| hall| house|house)?|hot (?:room|pool|spring)|plunge pool|caldarium|thermae|baños?|termas|bañistas?|sala caliente|piscina)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private const System.Text.RegularExpressions.RegexOptions Loose = System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant;
    private static readonly System.Text.RegularExpressions.Regex MillWords = new(
        @"\b(?:(?:water|corn|flour|grist|saw)?-?mill|(?:grinding|milling) (?:floor|room)|wheel[ -]?house|molino|aceña|sala de molienda)\b", Loose);
    private static readonly System.Text.RegularExpressions.Regex HammerWords = new(
        @"\b(?:hammer (?:floor|room)|(?:fulling|paper|stamp) ?-?(?:mill|floor)|bat[áa]n|sala de mazos)\b", Loose);
    private static readonly System.Text.RegularExpressions.Regex DyeWords = new(@"\b(?:dye[ -]?(?:house|works|room|shop)|dyer'?s|tintorer[íi]a|tinte)\b", Loose);

    public const int MaxAttempts = 6;
    /// <summary>Beyond this many zones the regular layouts are skipped in favour of the simple grid layout.</summary>
    public const int MaxZonesForRegularLayout = 24;
    public const int MaxZones = 64;
    public const int MaxExits = 12;

    public static LocationMap Generate(LocationSpec spec, Rng rng, WorldCatalog catalog) => Generate(spec, rng, catalog, out _);

    public static LocationMap Generate(LocationSpec spec, Rng rng, WorldCatalog catalog, out GenerationReport report)
    {
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentNullException.ThrowIfNull(catalog);
        report = new GenerationReport();
        ulong master = ((ulong)rng.NextUInt() << 32) | rng.NextUInt();
        var clean = Sanitise(spec ?? new LocationSpec(), catalog, report, new Rng(master, 1000));
        report.EffectiveSpec = clean;
        var kind = catalog.FindLocationKind(clean.Kind) ?? catalog.LocationKinds[WorldCatalog.FallbackLocationKind];
        report.Family = kind.Family;

        if (clean.Zones.Count <= MaxZonesForRegularLayout)
        {
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                report.Attempts = attempt + 1;
                var attemptReport = new GenerationReport();
                try
                {
                    var ctx = new GenContext(clean, kind, catalog, new Rng(master, (ulong)(attempt + 1)), attemptReport);
                    int bump = attempt >= 4 ? 2 : attempt >= 2 ? 1 : 0;
                    if (bump > 0) attemptReport.Warn("Map enlarged after failed layout attempts.");
                    var dims = Planner.Plan(ctx, bump);
                    switch (kind.Family)
                    {
                        case "cave": CaveLayout.Build(ctx, dims.W, dims.H); break;
                        case "wilderness": WildernessLayout.Build(ctx, dims.W, dims.H); break;
                        case "village": VillageLayout.Build(ctx, dims.W, dims.H); break;
                        case "interior": InteriorLayout.Build(ctx, attempt); break;
                        default: RoomsLayout.Build(ctx, dims.W, dims.H); break;
                    }
                    Furnisher.Furnish(ctx);
                    FlagGatedZones(ctx.Map, attemptReport);
                    var issues = MapValidator.Validate(ctx.Map, clean);
                    // A zone the story did not lock must not end up behind someone else's lock.
                    foreach (var zone in ctx.Map.Zones)
                        if (zone.Tags.Contains("behind_locked_door") && !zone.Tags.Contains("locked") && !zone.Tags.Contains("secret") && !zone.Tags.Contains("hidden"))
                            issues.Add($"zone {zone.Id} was gated by accident");
                    if (issues.Count == 0)
                    {
                        Merge(report, attemptReport);
                        return ctx.Map;
                    }
                    report.RejectedAttempts.Add($"attempt {attempt + 1}: " + string.Join("; ", issues.Take(4)));
                }
                catch (LayoutFailedException e)
                {
                    report.RejectedAttempts.Add($"attempt {attempt + 1}: {e.Message}");
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    report.RejectedAttempts.Add($"attempt {attempt + 1}: internal error {e.GetType().Name}: {e.Message}");
                }
            }
            report.Warn("Every regular layout attempt failed; a simple grid layout was used instead.");
        }
        else report.Warn($"{clean.Zones.Count} zones exceed the regular layout limit of {MaxZonesForRegularLayout}; a simple grid layout was used.");

        report.UsedFallback = true;
        report.Family = "fallback";
        LocationMap? last = null;
        foreach (bool props in new[] { true, false })
        {
            try
            {
                var attemptReport = new GenerationReport();
                var ctx = new GenContext(clean, kind, catalog, new Rng(master, props ? 500UL : 501UL), attemptReport, "fallback");
                Planner.Plan(ctx, 0);
                ctx.Requests.RemoveAll(r => r.Filler);
                FallbackLayout.Build(ctx);
                Furnisher.Furnish(ctx, props);
                FlagGatedZones(ctx.Map, attemptReport);
                last = ctx.Map;
                var issues = MapValidator.Validate(ctx.Map, clean);
                if (issues.Count == 0)
                {
                    Merge(report, attemptReport);
                    return ctx.Map;
                }
                report.RemainingIssues = issues;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                report.RemainingIssues = new List<string> { $"fallback failed: {e.GetType().Name}: {e.Message}" };
            }
        }
        if (last != null) return last;
        // Absolute last resort: one bare room. Reaching this indicates a bug; the report says so.
        var bare = new LocationMap(clean.Id, 9, 9) { Name = clean.Name, Kind = kind.Key, Theme = kind.Theme, Description = clean.Description };
        for (int y = 1; y < 8; y++)
            for (int x = 1; x < 8; x++)
                bare.Tiles[y * 9 + x].Kind = TileKind.Floor;
        for (int i = 0; i < bare.Tiles.Length; i++) if (bare.Tiles[i].Kind == TileKind.Void) bare.Tiles[i].Kind = TileKind.Wall;
        bare.Exits.Add(new MapExit { Id = "exit_1", Label = "Way out", Kind = "door", Cells = { new GridPos(4, 7) } });
        for (int k = 0; k < 4; k++) bare.Spawns.Add(new SpawnPoint { Id = $"spawn_{k + 1}", Pos = new GridPos(3 + k % 2, 5 + k / 2), Tag = "party" });
        return bare;
    }

    private static void Merge(GenerationReport into, GenerationReport from)
    {
        foreach (string w in from.Warnings) into.Warn(w);
        foreach (string d in from.DroppedKeys) if (!into.DroppedKeys.Contains(d)) into.DroppedKeys.Add(d);
    }

    /// <summary>Tags zones that can only be reached through a locked or hidden door, so the DM knows a key or search is needed.</summary>
    private static void FlagGatedZones(LocationMap map, GenerationReport report)
    {
        var party = map.Spawns.Find(s => s.Tag == "party");
        if (party == null) return;
        int W = map.Width;
        var blocked = new bool[map.Tiles.Length];
        var gated = new bool[map.Tiles.Length];
        foreach (var o in map.Objects)
        {
            bool isDoor = o.Tags.Contains("door");
            foreach (var c in o.Cells())
            {
                if (!map.InBounds(c)) continue;
                if (isDoor) { if (o.Flag("locked") || o.Flag("hidden")) gated[map.Index(c)] = true; }
                else if (o.BlocksMove) blocked[map.Index(c)] = true;
            }
        }
        var seen = new bool[map.Tiles.Length];
        var stack = new Stack<int>();
        int s0 = map.Index(party.Pos);
        seen[s0] = true;
        stack.Push(s0);
        while (stack.Count > 0)
        {
            int c = stack.Pop();
            if (gated[c] && c != s0) continue;
            var p = new GridPos(c % W, c / W);
            foreach (var d in GridPos.Orthogonal)
            {
                var n = p + d;
                if (!map.InBounds(n)) continue;
                int ni = map.Index(n);
                if (seen[ni] || !map.Tiles[ni].Walkable || blocked[ni]) continue;
                seen[ni] = true;
                stack.Push(ni);
            }
        }
        var reached = new bool[map.Zones.Count];
        var has = new bool[map.Zones.Count];
        for (int i = 0; i < map.Tiles.Length; i++)
        {
            int z = map.Tiles[i].Zone;
            if (z < 0 || z >= map.Zones.Count || !map.Tiles[i].Walkable) continue;
            has[z] = true;
            if (seen[i]) reached[z] = true;
        }
        for (int z = 0; z < map.Zones.Count; z++)
        {
            if (!has[z] || reached[z]) continue;
            var zone = map.Zones[z];
            if (!zone.Tags.Contains("behind_locked_door")) zone.Tags.Add("behind_locked_door");
            report.Warn($"Zone '{zone.Id}' can only be reached through a locked or hidden door.");
        }
    }

    // ------------------------------------------------------------------ sanitising

    private static readonly (string Feature, System.Text.RegularExpressions.Regex Words)[] NamedLandmarks =
    {
        ("harbour", new(@"\b(harbou?r|wharf|wharves|docks|quay|quays|quayside|piers?|puerto|muelles?|embarcadero)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)),
        ("waterfall", new(@"\b(waterfalls?|cataract|cascadas?|the falls)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)),
        ("broken_bridge", new(@"\b(fallen|broken|ruined|collapsed|wrecked|burnt|burned|shattered|downed) (\w+ )?bridge\b|\bbridge (is|lies|has) (\w+ )?(down|gone|out|broken|wrecked|fallen|collapsed)\b|\bpuente (\w+ )?(roto|ca[ií]do|hundido|derrumbado|quemado|destruido)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)),
        ("ferry", new(@"\b(ferry|ferries|ferry-landing|balsa|barcaza|transbordador)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)),
        ("quarry", new(@"\b(quarry|quarries|canteras?)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)),
    };

    private static readonly string[] ExitKinds = { "door", "double_door", "gate", "portcullis", "road", "path", "stairs_up", "stairs_down", "ladder", "trapdoor", "cave_mouth", "portal" };

    /// <summary>
    /// Returns a cleaned copy of the spec: known kind/theme/size/time/weather, catalog-only features, props and
    /// zone purposes, unique non-empty ids, at least one zone and one exit. Everything changed is reported.
    /// </summary>
    public static LocationSpec Sanitise(LocationSpec spec, WorldCatalog catalog, GenerationReport report, Rng? rng = null)
    {
        rng ??= new Rng(StableHash.Hash64(spec.Id ?? ""), 7);
        var clean = new LocationSpec
        {
            Id = string.IsNullOrWhiteSpace(spec.Id) ? "location" : spec.Id.Trim(),
            Name = spec.Name?.Trim() ?? "",
            Description = spec.Description ?? "",
            Mood = string.IsNullOrWhiteSpace(spec.Mood) ? "neutral" : spec.Mood.Trim().ToLowerInvariant(),
        };
        var kind = catalog.FindLocationKind(spec.Kind);
        if (kind == null)
        {
            report.Drop("location_kind", spec.Kind ?? "", $"unknown location kind, using '{WorldCatalog.FallbackLocationKind}'");
            kind = catalog.LocationKinds[WorldCatalog.FallbackLocationKind];
        }
        // A sacred place told as open to the sky is not a sealed hall: gulls, weather and daylight belong to it.
        string? openTheme = null;
        string toldOf = string.Join(" | ", (spec.Zones ?? new()).Where(z => z != null).Select(z => z.Name + ". " + z.Description).Prepend(spec.Name + ". " + spec.Description));
        if (kind.Key == "temple" && WorldCatalog.NormaliseKey(spec.Theme ?? "") is not ("dark_temple" or "sunken_temple") && UnderTheSky.IsMatch(toldOf) && !Buried.IsMatch(toldOf)
            && catalog.FindLocationKind("ruin") is { } open && open.Themes.Contains("open_shrine"))
            (kind, openTheme) = (open, "open_shrine");
        clean.Kind = kind.Key;
        if (clean.Name == "") clean.Name = Planner.Title(kind.Key);

        if (openTheme is not null) clean.Theme = openTheme;
        else if (!string.IsNullOrWhiteSpace(spec.Theme))
        {
            string theme = WorldCatalog.NormaliseKey(spec.Theme);
            if (theme == kind.Theme || kind.Themes.Contains(theme)) clean.Theme = theme;
            else report.Drop("theme", spec.Theme, $"not a theme of '{kind.Key}', using '{kind.Theme}'");
        }
        clean.Theme ??= kind.Theme;

        clean.Size = NormaliseSize(spec.Size, "location", report);
        string time = WorldCatalog.NormaliseKey(spec.TimeOfDay ?? "day");
        clean.TimeOfDay = time switch
        {
            "dawn" or "sunrise" => "dawn", "day" or "morning" or "noon" or "afternoon" or "midday" => "day",
            "dusk" or "evening" or "sunset" or "twilight" => "dusk", "night" or "midnight" => "night", _ => "",
        };
        if (clean.TimeOfDay == "") { report.Drop("time_of_day", spec.TimeOfDay ?? "", "unknown, using 'day'"); clean.TimeOfDay = "day"; }
        string weather = WorldCatalog.NormaliseKey(spec.Weather ?? "clear");
        clean.Weather = weather is "clear" or "overcast" or "rain" or "storm" or "fog" or "snow" ? weather : "";
        if (clean.Weather == "") { report.Drop("weather", spec.Weather ?? "", "unknown, using 'clear'"); clean.Weather = "clear"; }

        foreach (string raw in spec.Features ?? new List<string>())
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string key = WorldCatalog.NormaliseKey(raw);
            var feature = catalog.FindFeature(key);
            if (feature == null) { report.Drop("feature", raw, "unknown feature"); continue; }
            if (!feature.Families.Contains(kind.Family)) { report.Drop("feature", raw, $"not available for '{kind.Key}' locations"); continue; }
            if (!clean.Features.Contains(key)) clean.Features.Add(key);
        }

        // What the place or one of its zones is called must be there to see, asked for or not.
        string signs = string.Join(" | ", (spec.Zones ?? new()).Where(z => z != null).Select(z => z.Name ?? "").Prepend(spec.Name));
        // A bridge that is down is told in the description more often than in a name.
        string told = signs + " | " + spec.Description + " | " + string.Join(" | ", (spec.Zones ?? new()).Where(z => z != null).Select(z => z.Description ?? ""));
        foreach (var (key, words) in NamedLandmarks)
            if (words.IsMatch(key == "broken_bridge" ? told : signs) && !clean.Features.Contains(key) && catalog.FindFeature(key)?.Families.Contains(kind.Family) == true) clean.Features.Add(key);

        var zoneIds = new HashSet<string>();
        var occupants = new HashSet<string>();
        var idMap = new Dictionary<string, string>();
        int zn = 0;
        foreach (var z in spec.Zones ?? new List<ZoneSpec>())
        {
            if (z == null) continue;
            zn++;
            if (clean.Zones.Count >= MaxZones) { report.Warn($"Only the first {MaxZones} zones were kept."); break; }
            var purpose = catalog.FindZonePurpose(z.Kind);
            if (purpose == null)
            {
                report.Drop("zone_kind", z.Kind ?? "", $"unknown zone purpose in zone '{z.Id}', using '{WorldCatalog.FallbackZonePurpose}'");
                purpose = catalog.ZonePurposes[WorldCatalog.FallbackZonePurpose];
            }
            // "The hot room" of a bath house asked for as a plain hall: the story will speak of its pool, so it gets one.
            if (purpose.Key is "hall" or "room" && kind.ZonePurposes.Contains("bath") && BathWords.IsMatch(z.Name + " " + z.Description) && catalog.FindZonePurpose("bath") is { } bath)
                purpose = bath;
            // Likewise "the corn mill" asked for as a workshop, "the dye house" as a laboratory. The name only: a description may speak of a mill elsewhere.
            if (purpose.Key is "workshop" or "laboratory" or "hall" or "room" && z.Name is { Length: > 0 } called
                && (DyeWords.IsMatch(called) ? "dye_house" : HammerWords.IsMatch(called) ? "hammer_mill" : MillWords.IsMatch(called) ? "mill" : null) is { } trade
                && kind.ZonePurposes.Contains(trade) && catalog.FindZonePurpose(trade) is { } made)
                purpose = made;
            string id = string.IsNullOrWhiteSpace(z.Id) ? $"zone_{zn}" : z.Id.Trim();
            string unique = id;
            for (int k = 2; !zoneIds.Add(unique); k++) unique = $"{id}_{k}";
            if (unique != id) report.Warn($"Duplicate zone id '{id}' renamed to '{unique}'.");
            if (!string.IsNullOrWhiteSpace(z.Id) && !idMap.ContainsKey(z.Id)) idMap[z.Id] = unique;
            var cz = new ZoneSpec
            {
                Id = unique,
                Name = string.IsNullOrWhiteSpace(z.Name) ? Planner.Title(purpose.Key) : z.Name.Trim(),
                Kind = purpose.Key,
                Description = string.IsNullOrWhiteSpace(z.Description) ? purpose.Description : z.Description,
                Size = NormaliseSize(z.Size, $"zone '{unique}'", report),
            };
            foreach (string raw in z.Props ?? new List<string>())
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var def = catalog.FindObjectKind(raw);
                if (def == null) { report.Drop("prop", raw, $"unknown object kind in zone '{unique}'"); continue; }
                if (def.Place == "doorway") { report.Drop("prop", raw, "doors and passages come from the layout; tag the zone 'locked' or 'secret' instead"); continue; }
                if (kind.Outdoors && def.Key is "bridge" or "rope_bridge") { if (!clean.Features.Contains("bridge") && catalog.FindFeature("bridge")?.Families.Contains(kind.Family) == true) clean.Features.Add("bridge"); report.Drop("prop", raw, "bridges are laid where a path crosses water or a gorge: ask for the feature 'bridge'"); continue; }
                if (kind.Outdoors && def.Key is "ship" or "pier") { if (!clean.Features.Contains("harbour") && catalog.FindFeature("harbour")?.Families.Contains(kind.Family) == true) clean.Features.Add("harbour"); report.Drop("prop", raw, "ships lie at a pier: ask for the feature 'harbour'"); continue; }
                if (def.Key == "waterfall") { if (!clean.Features.Contains("waterfall") && catalog.FindFeature("waterfall")?.Families.Contains(kind.Family) == true) clean.Features.Add("waterfall"); report.Drop("prop", raw, "a waterfall needs its cliff: ask for the feature 'waterfall'"); continue; }
                if (cz.Props.Count >= 16) { report.Warn($"Zone '{unique}' keeps only its first 16 requested props."); break; }
                cz.Props.Add(def.Key);
            }
            foreach (string raw in z.Occupants ?? new List<string>())
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string o = raw.Trim();
                // a named person is in one place; "a guard" may stand in the yard and another in the lodge
                string once = o.Contains(':') ? o : unique + "/" + o;
                if (!occupants.Add(once)) { report.Warn($"Occupant '{o}' is listed more than once; only its first zone was kept."); continue; }
                if (cz.Occupants.Count >= 40) { report.Warn($"Zone '{unique}' keeps only its first 40 occupants."); occupants.Remove(once); break; }
                cz.Occupants.Add(o);
            }
            foreach (string raw in z.Tags ?? new List<string>())
                if (!string.IsNullOrWhiteSpace(raw) && !cz.Tags.Contains(WorldCatalog.NormaliseKey(raw))) cz.Tags.Add(WorldCatalog.NormaliseKey(raw));
            clean.Zones.Add(cz);
        }
        if (clean.Zones.Count == 0)
        {
            int k = 1;
            foreach (string key in kind.DefaultZones)
            {
                var purpose = catalog.FindZonePurpose(key);
                if (purpose == null) continue;
                clean.Zones.Add(new ZoneSpec { Id = $"zone_{k++}", Name = Planner.Title(purpose.Key), Kind = purpose.Key, Description = purpose.Description, Size = "medium" });
            }
            if (clean.Zones.Count == 0)
                clean.Zones.Add(new ZoneSpec { Id = "zone_1", Name = "Room", Kind = WorldCatalog.FallbackZonePurpose, Size = "medium" });
            report.Warn("The spec listed no zones; the default zones of the location kind were used.");
        }
        // A zone cannot be locked or secret if it is where the party arrives.
        var exitIds = new HashSet<string>();
        int en = 0;
        foreach (var e in spec.Exits ?? new List<ExitSpec>())
        {
            if (e == null) continue;
            en++;
            if (clean.Exits.Count >= MaxExits) { report.Warn($"Only the first {MaxExits} exits were kept."); break; }
            string id = string.IsNullOrWhiteSpace(e.Id) ? $"exit_{en}" : e.Id.Trim();
            string unique = id;
            for (int k = 2; !exitIds.Add(unique); k++) unique = $"{id}_{k}";
            if (unique != id) report.Warn($"Duplicate exit id '{id}' renamed to '{unique}'.");
            string side = WorldCatalog.NormaliseKey(e.Side ?? "") switch
            {
                "n" or "north" or "top" or "up" => "n", "s" or "south" or "bottom" or "down" => "s",
                "e" or "east" or "right" => "e", "w" or "west" or "left" => "w", "" or "any" or "inside" or "interior" or "none" => "", _ => "?",
            };
            if (side == "?") { report.Drop("exit_side", e.Side ?? "", $"unknown side for exit '{unique}', placed anywhere"); side = ""; }
            string exitKind = WorldCatalog.NormaliseKey(e.Kind ?? "");
            if (exitKind == "stairs") exitKind = "stairs_down";
            if (!ExitKinds.Contains(exitKind))
            {
                if (!string.IsNullOrWhiteSpace(e.Kind)) report.Drop("exit_kind", e.Kind, $"unknown exit kind, using '{kind.ExitKind}'");
                exitKind = kind.ExitKind;
            }
            // Kinds that only make sense inside (stairs, trapdoors…) and have no side are interior exits; a sideless path gets a random side.
            if (side == "" && exitKind is "door" or "double_door" or "gate" or "portcullis" or "road" or "path")
                side = rng.Pick(new[] { "n", "e", "s", "w" });
            string? zoneId = null;
            if (!string.IsNullOrWhiteSpace(e.ZoneId))
            {
                if (idMap.TryGetValue(e.ZoneId, out string? mapped)) zoneId = mapped;
                else if (zoneIds.Contains(e.ZoneId.Trim())) zoneId = e.ZoneId.Trim();
                else report.Warn($"Exit '{unique}' refers to unknown zone '{e.ZoneId}'; it was attached automatically.");
            }
            clean.Exits.Add(new ExitSpec
            {
                Id = unique,
                Label = string.IsNullOrWhiteSpace(e.Label) ? Planner.Title(exitKind) : e.Label.Trim(),
                Kind = exitKind, Side = side, ToLocationId = e.ToLocationId, Locked = e.Locked, Hidden = e.Hidden, ZoneId = zoneId,
            });
        }
        // The party cannot arrive inside a zone that is locked or hidden from the rest of the place.
        if (clean.Exits.Count > 0 && clean.Exits[0].ZoneId is { } arrivalZone && clean.Zones.Find(z => z.Id == arrivalZone) is { } az
            && az.Tags.RemoveAll(t => t is "locked" or "secret" or "hidden") > 0)
            report.Warn($"Zone '{az.Id}' is where the party arrives, so it cannot be locked or secret; the tag was removed.");
        if (clean.Exits.Count == 0)
        {
            string exitKind = kind.ExitKind;
            bool inside = exitKind is "stairs_up" or "stairs_down" or "ladder" or "trapdoor" or "portal";
            clean.Exits.Add(new ExitSpec { Id = "exit_1", Label = "Way out", Kind = exitKind, Side = inside ? "" : rng.Pick(new[] { "n", "e", "s", "w" }) });
            report.Warn("The spec listed no exits; one was added.");
        }
        return clean;
    }

    private static string NormaliseSize(string? size, string owner, GenerationReport report)
    {
        string key = WorldCatalog.NormaliseKey(size ?? "medium");
        switch (key)
        {
            case "small" or "tiny" or "s": return "small";
            case "medium" or "normal" or "m" or "": return "medium";
            case "large" or "big" or "huge" or "l": return "large";
            default:
                report.Drop("size", size ?? "", $"unknown size for {owner}, using 'medium'");
                return "medium";
        }
    }
}
