using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;

namespace DmGame.Actors;

public enum BodyType { Male, Female }

/// <summary>How the whole figure is shaded.</summary>
public enum LookVariant
{
    Normal,
    /// <summary>Dark translucent fresnel body (shadow, ghoul-as-shade, spectre).</summary>
    Ghost,
    /// <summary>No skin, everything metal, glowing eyes (animated armor).</summary>
    HollowArmor,
    /// <summary>No flesh: a sculpted skeleton on the shared rig (see <see cref="BoneBody"/>).</summary>
    Skeleton,
}

/// <summary>
/// Pure data describing a humanoid's appearance. Serialisable (<see cref="ToText"/> / <see cref="FromText"/>),
/// hashable (<see cref="StableHash"/>) and deterministic from a seed (<see cref="Archetypes.FromSeed"/>).
/// Colours are sRGB.
/// </summary>
public sealed record ActorLook
{
    public string Archetype { get; init; } = "commoner";
    public BodyType Body { get; init; } = BodyType.Male;
    public Color Skin { get; init; } = new(0.76f, 0.50f, 0.37f);
    /// <summary>"" (bald) | Long | Buns | Buzzed | BuzzedFemale | SimpleParted</summary>
    public string Hair { get; init; } = "SimpleParted";
    public bool Beard { get; init; }
    public Color HairColor { get; init; } = new(0.25f, 0.16f, 0.10f);
    public Color EyeGlow { get; init; } = new(0, 0, 0);
    public float EyeGlowEnergy { get; init; }

    // Outfit slots: "" (bare) | "Peasant" | "Ranger"
    public string Torso { get; init; } = "Peasant";
    public string Arms { get; init; } = "Peasant";
    public string Legs { get; init; } = "Peasant";
    public string Feet { get; init; } = "Peasant";
    public bool Hood { get; init; }
    public bool Pauldrons { get; init; }
    public bool Bracers { get; init; }
    public bool Belts { get; init; }
    public bool Kneepads { get; init; }

    // Palette
    public Color Cloth { get; init; } = new(0.45f, 0.42f, 0.32f);
    public Color Cloth2 { get; init; } = new(0.3f, 0.25f, 0.2f);
    public Color Leather { get; init; } = new(0.30f, 0.19f, 0.11f);
    public Color Metal { get; init; } = new(0.72f, 0.74f, 0.78f);
    /// <summary>Slots rendered as metal plate: any of "torso","arms","legs","feet".</summary>
    public string ArmoredSlots { get; init; } = "";
    public float Grime { get; init; }

    public string MainHand { get; init; } = "";
    public string OffHand { get; init; } = "";

    // Proportions. Scale sets leg length/overall size; the rest are relative to it.
    public float Scale { get; init; } = 1f;
    public float Head { get; init; } = 1f;
    public float TorsoWidth { get; init; } = 1f;
    public float TorsoHeight { get; init; } = 1f;
    public float TorsoDepth { get; init; } = 1f;
    public float ArmLength { get; init; } = 1f;
    public float LimbThickness { get; init; } = 1f;
    public float HandSize { get; init; } = 1f;
    /// <summary>Carriage, degrees, applied after animation: forward bend of the spine and forward thrust of the neck.</summary>
    public float Hunch { get; init; }
    public float HeadForward { get; init; }
    /// <summary>Opt out of the linen chemise that covers the female peasant top's neckline and midriff.</summary>
    public bool BareMidriff { get; init; }
    /// <summary>Winter: a visible breath puff while alive (also settable at runtime on the ActorView).</summary>
    public bool Breath { get; init; }

    /// <summary>Comma list of procedural add-ons, see <see cref="AddOns"/>: ears_goblin, ears_long, tusks, nose_long,
    /// snout, tail, horns, wizard_hat, robe, tabard, apron, cape, helmet1..3, shoulderpads, holy_symbol, crown, mask.</summary>
    public string AddOns { get; init; } = "";
    public LookVariant Variant { get; init; } = LookVariant.Normal;
    /// <summary>Animation flavour: "human" | "zombie".</summary>
    public string Gait { get; init; } = "human";
    /// <summary>Two-handed main weapon (affects attack clip choice).</summary>
    public bool TwoHanded { get; init; }

    public bool HasAddOn(string id) => AddOns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(id);
    public bool IsArmored(string slot) => ArmoredSlots.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(slot);

    static string Hex(Color c) => c.ToHtml(false);

    /// <summary>Line-based "key=value" text; stable across runs and versions that only add fields.</summary>
    public string ToText()
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        void A(string k, string v) => sb.Append(k).Append('=').Append(v).Append('\n');
        void F(string k, float v) => A(k, v.ToString("0.###", inv));
        A("archetype", Archetype); A("body", Body.ToString()); A("skin", Hex(Skin)); A("hair", Hair); A("beard", Beard ? "1" : "0");
        A("hairColor", Hex(HairColor)); A("eyeGlow", Hex(EyeGlow)); F("eyeGlowEnergy", EyeGlowEnergy);
        A("torso", Torso); A("arms", Arms); A("legs", Legs); A("feet", Feet);
        A("hood", Hood ? "1" : "0"); A("pauldrons", Pauldrons ? "1" : "0"); A("bracers", Bracers ? "1" : "0"); A("belts", Belts ? "1" : "0"); A("kneepads", Kneepads ? "1" : "0");
        A("cloth", Hex(Cloth)); A("cloth2", Hex(Cloth2)); A("leather", Hex(Leather)); A("metal", Hex(Metal)); A("armored", ArmoredSlots); F("grime", Grime);
        A("mainHand", MainHand); A("offHand", OffHand);
        F("scale", Scale); F("head", Head); F("torsoW", TorsoWidth); F("torsoH", TorsoHeight); F("torsoD", TorsoDepth); F("armLen", ArmLength); F("limbThick", LimbThickness); F("hand", HandSize);
        A("addOns", AddOns); A("variant", Variant.ToString()); A("gait", Gait); A("twoHanded", TwoHanded ? "1" : "0");
        F("hunch", Hunch); F("headForward", HeadForward); A("bareMidriff", BareMidriff ? "1" : "0"); A("breath", Breath ? "1" : "0");
        return sb.ToString();
    }

    public static ActorLook FromText(string text)
    {
        var d = new Dictionary<string, string>();
        foreach (var line in text.Split('\n'))
        {
            int i = line.IndexOf('=');
            if (i > 0) d[line[..i].Trim()] = line[(i + 1)..].Trim();
        }
        var def = new ActorLook();
        var inv = CultureInfo.InvariantCulture;
        string S(string k, string dv) => d.TryGetValue(k, out var v) ? v : dv;
        bool B(string k, bool dv) => d.TryGetValue(k, out var v) ? v == "1" : dv;
        float F(string k, float dv) => d.TryGetValue(k, out var v) && float.TryParse(v, NumberStyles.Float, inv, out var f) ? f : dv;
        Color C(string k, Color dv) => d.TryGetValue(k, out var v) && v.Length >= 6 ? new Color(v) : dv;
        return new ActorLook
        {
            Archetype = S("archetype", def.Archetype), Body = Enum.TryParse<BodyType>(S("body", "Male"), out var b) ? b : BodyType.Male,
            Skin = C("skin", def.Skin), Hair = S("hair", def.Hair), Beard = B("beard", false), HairColor = C("hairColor", def.HairColor),
            EyeGlow = C("eyeGlow", def.EyeGlow), EyeGlowEnergy = F("eyeGlowEnergy", 0),
            Torso = S("torso", def.Torso), Arms = S("arms", def.Arms), Legs = S("legs", def.Legs), Feet = S("feet", def.Feet),
            Hood = B("hood", false), Pauldrons = B("pauldrons", false), Bracers = B("bracers", false), Belts = B("belts", false), Kneepads = B("kneepads", false),
            Cloth = C("cloth", def.Cloth), Cloth2 = C("cloth2", def.Cloth2), Leather = C("leather", def.Leather), Metal = C("metal", def.Metal),
            ArmoredSlots = S("armored", ""), Grime = F("grime", 0), MainHand = S("mainHand", ""), OffHand = S("offHand", ""),
            Scale = F("scale", 1), Head = F("head", 1), TorsoWidth = F("torsoW", 1), TorsoHeight = F("torsoH", 1), TorsoDepth = F("torsoD", 1),
            ArmLength = F("armLen", 1), LimbThickness = F("limbThick", 1), HandSize = F("hand", 1),
            AddOns = S("addOns", ""), Variant = Enum.TryParse<LookVariant>(S("variant", "Normal"), out var v2) ? v2 : LookVariant.Normal,
            Gait = S("gait", "human"), TwoHanded = B("twoHanded", false),
            Hunch = F("hunch", 0), HeadForward = F("headForward", 0), BareMidriff = B("bareMidriff", false), Breath = B("breath", false),
        };
    }

    /// <summary>FNV-1a over <see cref="ToText"/>; identical looks share caches (materials, portraits).</summary>
    public ulong StableHash()
    {
        ulong h = 14695981039346656037UL;
        foreach (char ch in ToText()) { h ^= ch; h *= 1099511628211UL; }
        return h;
    }
}

/// <summary>Small deterministic generator (SplitMix64) so looks never depend on engine RNG state.</summary>
public struct LookRng
{
    ulong _s;
    public LookRng(ulong seed) { _s = seed; }
    public ulong Next()
    {
        ulong z = _s += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
    public float F() => (Next() >> 40) / (float)(1 << 24);
    public float Range(float a, float b) => a + (b - a) * F();
    public int Int(int n) => (int)(Next() % (ulong)n);
    public bool Chance(float p) => F() < p;
    public T Pick<T>(params T[] items) => items[Int(items.Length)];
}

/// <summary>Deterministic look generators per archetype.</summary>
public static class Archetypes
{
    public static readonly string[] PlayerClasses = { "fighter", "rogue", "wizard", "cleric", "bard", "ranger", "paladin", "barbarian", "sorcerer", "warlock", "monk", "druid" };
    public static readonly string[] Townsfolk = { "commoner", "villager", "guard", "noble", "merchant", "innkeeper", "priest" };
    public static readonly string[] Hostiles = { "bandit", "cultist", "zombie", "goblin", "kobold", "hobgoblin", "bugbear", "gnoll", "orc", "ogre", "ogre_zombie", "ghoul", "shadow", "animated_armor", "skeleton", "skeleton_minion", "skeleton_archer", "skeleton_mage" };
    public static IEnumerable<string> All => PlayerClasses.Concat(Townsfolk).Concat(Hostiles);

    static Color C(string hex) => new(hex);

    static readonly Color[] SkinTones =
    {
        C("f1c9a5"), C("e4b48c"), C("d49d74"), C("c68a5e"), C("b0764c"), C("94603c"), C("75472b"), C("593521"), C("e8bfa0"), C("cfa27e"),
    };
    static readonly Color[] HairTones = { C("1b1512"), C("2e1f16"), C("4a2f1c"), C("6b4423"), C("8a5a2b"), C("b38a4a"), C("d9b56c"), C("7a2e16"), C("a2401c"), C("8c8c8c"), C("b8b8b0") };
    /// <summary>Hair that goes with darker skin when the story says nothing: near black to dark brown, now and then grey.</summary>
    static readonly Color[] DarkHairTones = { C("14100e"), C("1b1512"), C("1b1512"), C("241812"), C("2e1f16"), C("2e1f16"), C("3a261a"), C("4a2f1c"), C("8c8c8c") };
    static readonly Color[] PeasantCloth = { C("b9ae8f"), C("a39a7c"), C("8c9a78"), C("7f93a3"), C("a88a6a"), C("b08f8f"), C("9a8fa6"), C("c9c2a8"), C("8fa39a"), C("ad9c63") };
    static readonly Color[] PeasantDark = { C("4a3524"), C("3b3a2c"), C("2f3b3a"), C("4b2f2a"), C("3a3246"), C("54432a"), C("2e3a28") };
    static readonly Color[] Leathers = { C("5a3a22"), C("4a2f1c"), C("6b4a2c"), C("3a2618"), C("70502f") };

    static ulong Mix(ulong seed, string s)
    {
        ulong h = seed ^ 0xCBF29CE484222325UL;
        foreach (char ch in s) { h ^= ch; h *= 1099511628211UL; }
        return h;
    }

    [ThreadStatic] static BodyType? _body;

    static ActorLook Human(ref LookRng r, string archetype, BodyType? force = null)
    {
        var body = force ?? _body ?? (r.Chance(0.5f) ? BodyType.Male : BodyType.Female);
        string hair = body == BodyType.Male
            ? r.Pick("SimpleParted", "SimpleParted", "Buzzed", "Long", "", "Buzzed")
            : r.Pick("Long", "Long", "Buns", "Buns", "SimpleParted", "BuzzedFemale");
        var skin = r.Pick(SkinTones);
        return new ActorLook
        {
            Archetype = archetype, Body = body, Skin = skin, Hair = hair,
            Beard = body == BodyType.Male && r.Chance(0.4f), HairColor = r.Pick(skin.V < 0.72f ? DarkHairTones : HairTones),
            Cloth = r.Pick(PeasantCloth), Cloth2 = r.Pick(PeasantDark), Leather = r.Pick(Leathers),
            Scale = r.Range(0.96f, 1.04f), TorsoWidth = r.Range(0.96f, 1.06f), Head = r.Range(0.98f, 1.03f),
        };
    }

    /// <summary>Deterministic look for an archetype. Unknown archetypes fall back to a commoner.</summary>
    /// <summary>
    /// Whether looks made by <see cref="FromSeed"/> are dressed for the cold. Null (default) follows the level
    /// season (<c>ThemeKit.DefaultSeason</c>, which the game sets from the adventure); set true/false to force it.
    /// </summary>
    public static bool? Winter { get; set; }

    static readonly Color[] WoolTones = { C("4a4238"), C("5a4a3a"), C("3e4650"), C("584038"), C("46503e"), C("6a5a48"), C("3a3a44") };
    static readonly Color[] FurTones = { C("8a7a66"), C("6e5a44"), C("b0a595"), C("54463a"), C("9c8c70") };

    /// <summary>
    /// The same person dressed for winter: sleeves, no bare midriff, a heavy cloak with a fur collar or a scarf, hood
    /// up or a fur cap, breath showing. Deterministic from the seed. Undead, shades and constructs are left as they are.
    /// </summary>
    public static ActorLook Winterise(ActorLook l, ulong seed)
    {
        if (l.Variant != LookVariant.Normal || l.Archetype is "zombie" or "ghoul" or "shadow" or "animated_armor") return l;
        var r = new LookRng(Mix(seed, "winter:" + l.Archetype));
        var adds = l.AddOns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        adds.Remove("straw_hat"); adds.Remove("apron"); adds.Remove("cape");
        bool robed = adds.Contains("robe");
        bool helmeted = adds.Any(a => a.StartsWith("helmet", StringComparison.Ordinal) || a is "wizard_hat" or "crown" or "feathered_cap");
        bool monster = (Hostiles.Contains(l.Archetype) && l.Archetype is not ("bandit" or "cultist")) || adds.Contains("head_orc") || adds.Contains("ears_long");   // nothing over their heads
        adds.Add("cloak");
        string warm = r.Chance(monster ? 0.8f : 0.55f) ? "fur_collar" : "scarf";
        if (!adds.Any(a => a is "fur_collar" or "fur_collar_dark" or "fur_cloak")) adds.Add(warm);   // one thing round the neck, not two
        bool hood = l.Hood || (!helmeted && !monster && r.Chance(0.4f));
        if (!hood && !helmeted && !monster && r.Chance(0.6f)) adds.Add("fur_cap");
        if (!l.IsArmored("arms") && !monster) adds.Add("mittens");
        return l with
        {
            Torso = l.Torso == "" ? "Peasant" : l.Torso, Arms = l.Arms == "" ? (l.Torso == "Ranger" ? "Ranger" : "Peasant") : l.Arms,
            Legs = l.Legs == "" ? "Peasant" : l.Legs, Feet = l.Feet == "" ? "Peasant" : l.Feet,
            BareMidriff = false, Hood = hood, Breath = true, Bracers = true,   // wrapped forearms under the rolled peasant sleeve
            Cloth2 = robed ? l.Cloth2 : r.Pick(WoolTones), Leather = l.Leather,
            AddOns = string.Join(",", adds.Distinct()),
        };
    }

    public static Color FurTone(ActorLook l) => FurTones[(int)((uint)l.StableHash() % (uint)FurTones.Length)];

    public static ActorLook FromSeed(ulong seed, string archetype)
    {
        int hash = archetype.IndexOf('#');
        var look = FromSeedPlain(seed, hash < 0 ? archetype : archetype[..hash]);
        if (hash >= 0) look = InHand(look, archetype[(hash + 1)..].Split(','));
        bool winter = Winter ?? DmGame.World.ThemeKit.DefaultSeason == "winter";
        return winter ? Winterise(look, seed) : look;
    }

    /// <summary>
    /// Arms a look with what is really in its hands ("claymore", "" or "shield" for the class's own shield). Empty hands
    /// keep a caster's staff, which is a focus and not a weapon; a staff stays the one that suits the class.
    /// </summary>
    static ActorLook InHand(ActorLook l, string[] hands)
    {
        string main = hands[0], off = hands.Length > 1 ? hands[1] : "";
        if (ItemCatalog.Find(l.MainHand)?.Kind == ItemKind.Staff && main is "" or "staff" && l.MainHand != "") main = l.MainHand;
        if (off == "shield") off = ItemCatalog.Find(l.OffHand)?.Kind == ItemKind.Shield ? l.OffHand : "shield_round";
        bool two = ItemCatalog.Find(main)?.TwoHanded ?? false;
        return l with { MainHand = main, OffHand = two ? "" : off, TwoHanded = two };
    }

    /// <summary>Species with a build of their own; written after the archetype as "fighter+dwarf".</summary>
    public static readonly string[] SpeciesKinds = { "dwarf", "elf", "halfling", "orc", "tiefling", "dragonborn", "gnome", "goliath" };

    /// <summary>The colour of a dragonborn's scales, written after the kind as "scale_red".</summary>
    static readonly Dictionary<string, Color> ScaleWords = new()
    {
        ["black"] = C("2c2c32"), ["blue"] = C("28486f"), ["brass"] = C("8f7038"), ["bronze"] = C("6e4d28"), ["copper"] = C("86472a"),
        ["gold"] = C("a5822c"), ["green"] = C("345a38"), ["red"] = C("742820"), ["silver"] = C("7d858f"), ["white"] = C("b4babd"),
    };

    /// <summary>
    /// The same person as a dwarf, elf, halfling or orc: height, build, ears or head. What would hide the
    /// difference (closed helm, hood) is taken off elves and orcs.
    /// </summary>
    static ActorLook AsSpecies(ActorLook l, string species, ulong seed)
    {
        var r = new LookRng(Mix(seed, "species:" + species));
        var adds = l.AddOns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        void Bare() => adds.RemoveAll(a => a.StartsWith("helmet", StringComparison.Ordinal) || a is "mask");
        string Joined() => string.Join(",", adds.Distinct());
        switch (species)
        {
            case "dwarf":
                Bare();
                return l with
                {
                    Scale = l.Scale * 0.76f, Head = 1.2f, TorsoWidth = l.TorsoWidth * 1.24f, TorsoDepth = 1.22f, LimbThickness = 1.24f, HandSize = 1.15f, ArmLength = 0.96f,
                    Beard = l.Body == BodyType.Male, Hood = false, Hair = l.Body == BodyType.Male ? r.Pick("Buzzed", "SimpleParted", "") : "Buns",
                    HairColor = r.Pick(C("8a3a1a"), C("5a2f18"), C("a86a2a"), C("8a8a84"), C("2a1c14")), AddOns = Joined(),
                };
            case "halfling":
                Bare();
                return l with
                {
                    Scale = l.Scale * 0.6f, Head = 1.3f, TorsoWidth = l.TorsoWidth * 1.05f, LimbThickness = 1.06f, HandSize = 1.1f, Beard = false, Hood = false,
                    Feet = "", ArmoredSlots = string.Join(",", l.ArmoredSlots.Split(',').Where(a => a is not ("feet" or ""))), Kneepads = false,   // bare feet
                    HairColor = r.Pick(C("5a3418"), C("7a4a22"), C("3a2414")), AddOns = Joined(),
                };
            case "elf":
                Bare(); adds.Add("ears_long");
                return l with
                {
                    Scale = l.Scale * 1.01f, Head = 0.97f, TorsoWidth = l.TorsoWidth * 0.9f, TorsoDepth = 0.92f, LimbThickness = 0.9f, Beard = false, Hood = false,
                    Hair = "Long", HairColor = r.Pick(C("d8c890"), C("e4e0d4"), C("2a1a14"), C("7a3a1c")), AddOns = Joined(),
                };
            case "orc":
                // An orc of the player's own kind is a person: a face that can be read, tusks and pointed ears. The beast's head is for the raiders.
                Bare(); adds.Add("tusks"); adds.Add("ears_long");
                return l with
                {
                    Skin = r.Pick(C("7e8a70"), C("75836a"), C("6f7f74"), C("8a9279")), HairColor = r.Pick(C("14120f"), C("2a1c14"), C("4a4640")), Hood = false,
                    Hair = l.Body == BodyType.Male ? r.Pick("Buzzed", "SimpleParted", "Long") : adds.Contains("wizard_hat") ? "Long" : r.Pick("Long", "Buns"),
                    Scale = l.Scale * 1.05f, Head = 1.04f, TorsoWidth = l.TorsoWidth * 1.14f, TorsoDepth = 1.1f, LimbThickness = 1.15f, HandSize = 1.12f, AddOns = Joined(),
                };
            case "tiefling":
                Bare(); adds.Add("horns_curved"); adds.Add("tail_spade"); adds.Remove("wizard_hat"); adds.Remove("feathered_cap");
                return l with
                {
                    Skin = r.Pick(C("a8443e"), C("8e3a52"), C("7a5a9a"), C("5f6f9e"), C("b8685a")), HairColor = r.Pick(C("14101a"), C("2a1430"), C("3a0f14"), C("d8d4dc")), Hood = false,
                    TorsoWidth = l.TorsoWidth * 0.97f, AddOns = Joined(),
                };
            case "gnome":
                Bare(); adds.Add("nose_round"); adds.Add("ears_long");
                return l with
                {
                    Scale = l.Scale * 0.6f, Head = 1.38f, TorsoWidth = l.TorsoWidth * 1.0f, LimbThickness = 0.98f, HandSize = 1.12f, Hood = false,
                    Beard = l.Body == BodyType.Male && r.Chance(0.7f), Hair = l.Body == BodyType.Male ? r.Pick("SimpleParted", "", "Buzzed") : "Buns",
                    HairColor = r.Pick(C("e8e4da"), C("c46a2a"), C("b8b4a8"), C("a8506a"), C("4a6a7a")), AddOns = Joined(),
                };
            case "goliath":
                Bare();
                return l with
                {
                    Skin = r.Pick(C("8d878a"), C("968c8c"), C("7b767c"), C("a09698")), Hair = l.Body == BodyType.Male ? r.Pick("", "", "Buzzed") : r.Pick("Buns", "BuzzedFemale"),
                    HairColor = r.Pick(C("16161a"), C("3a3634")), Hood = false, Scale = l.Scale * 1.15f, Head = 0.95f, TorsoWidth = l.TorsoWidth * 1.16f, TorsoDepth = 1.12f,
                    LimbThickness = 1.18f, HandSize = 1.1f, AddOns = Joined(),
                };
            case "dragonborn":
                Bare(); adds.Remove("wizard_hat"); adds.Remove("feathered_cap"); adds.Add("head_dragon");
                return l with
                {
                    Skin = r.Pick(C("742820"), C("28486f"), C("345a38"), C("8f7038"), C("7d858f")), Hair = "", Beard = false, Hood = false, HairColor = C("20201e"),
                    EyeGlow = C("ffb03a"), EyeGlowEnergy = 0.8f, Scale = l.Scale * 1.05f, TorsoWidth = l.TorsoWidth * 1.08f, LimbThickness = 1.08f, HandSize = 1.12f, AddOns = Joined(),
                };
            default: return l;
        }
    }

    static readonly Dictionary<string, Color> HairWords = new()
    {
        ["white"] = C("d8d6cf"), ["grey"] = C("8f8f8c"), ["red"] = C("a2401c"), ["yellow"] = C("d9b56c"), ["black"] = C("1b1512"), ["brown"] = C("5a3820"),
    };
    static readonly Dictionary<string, Color> ClothWords = new()
    {
        ["white"] = C("d8d2c2"), ["grey"] = C("6e7074"), ["red"] = C("8c2a22"), ["yellow"] = C("b8923e"), ["black"] = C("26262a"), ["brown"] = C("6a4a30"),
        ["green"] = C("3f6a42"), ["blue"] = C("34527e"), ["purple"] = C("5a3a6e"),
    };

    /// <summary>
    /// The same person as their description has them: age, build, carriage, hair and dress (the words come from the
    /// engine's PersonTraits). Children are drawn small, large-headed, plainly dressed and unarmed.
    /// </summary>
    static ActorLook AsDescribed(ActorLook l, string[] t, ulong seed)
    {
        var r = new LookRng(Mix(seed, "described"));
        bool Has(string w) => t.Contains(w);
        var adds = l.AddOns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        void Bare() => adds.RemoveAll(a => a.StartsWith("helmet", StringComparison.Ordinal) || a is "mask" or "crown" or "fur_cap" or "straw_hat" or "wizard_hat");
        bool male = l.Body == BodyType.Male;

        if (Has("tall")) l = l with { Scale = l.Scale * 1.07f, Head = l.Head * 0.97f };
        else if (Has("small")) l = l with { Scale = l.Scale * 0.9f, Head = l.Head * 1.04f };
        if (Has("broad")) l = l with { TorsoWidth = l.TorsoWidth * 1.16f, TorsoDepth = l.TorsoDepth * 1.12f, LimbThickness = l.LimbThickness * 1.14f };
        else if (Has("round")) l = l with { TorsoWidth = l.TorsoWidth * 1.18f, TorsoDepth = l.TorsoDepth * 1.34f, LimbThickness = l.LimbThickness * 1.08f };
        else if (Has("lean")) l = l with { TorsoWidth = l.TorsoWidth * 0.88f, TorsoDepth = l.TorsoDepth * 0.88f, LimbThickness = l.LimbThickness * 0.86f };
        if (Has("old"))
        {
            l = l with
            {
                HairColor = r.Pick(C("d8d6cf"), C("b9b8b2"), C("8f8f8c")), Scale = l.Scale * 0.965f, LimbThickness = l.LimbThickness * 0.92f,
                Hunch = Has("upright") ? 0f : 8f, HeadForward = Has("upright") ? 0f : 7f, Hair = male ? l.Hair : r.Pick("Buns", "Buns", "Long"),
            };
            if (male && r.Chance(0.5f)) l = l with { Beard = true };
        }
        if (Has("stooped")) l = l with { Hunch = Mathf.Max(l.Hunch, 13f), HeadForward = Mathf.Max(l.HeadForward, 10f) };
        if (Has("young") || Has("child"))
        {
            l = l with { Beard = false };
            if (l.HairColor.S < 0.12f && l.HairColor.V > 0.4f) l = l with { HairColor = r.Pick(C("4a2f1c"), C("6b4423"), C("b38a4a"), C("1b1512")) };   // no grey yet
        }
        if (Has("child"))
        {
            Bare(); adds.RemoveAll(a => a is "shoulderpads" or "holy_symbol" or "amulet" or "robe" or "tabard" or "cape");
            l = l with
            {
                Body = BodyType.Male, Scale = 0.68f * r.Range(0.95f, 1.06f), Head = 1.27f, TorsoWidth = 0.86f, TorsoDepth = 0.88f, LimbThickness = 0.84f, HandSize = 1.0f, ArmLength = 0.97f, Hunch = 0f, HeadForward = 0f,
                Torso = "Peasant", Arms = "Peasant", Legs = "Peasant", Feet = "Peasant", Hood = false, Pauldrons = false, Belts = false, Kneepads = false, ArmoredSlots = "", MainHand = "", OffHand = "", TwoHanded = false,
                Hair = male ? r.Pick("SimpleParted", "SimpleParted", "Buzzed") : r.Pick("Buns", "Long"),
            };
        }
        if (Has("bald")) l = l with { Hair = male ? "" : "BuzzedFemale" };
        else if (Has("bun")) l = l with { Hair = "Buns" };
        else if (Has("long_hair")) l = l with { Hair = Has("child") ? "Buns" : "Long" };
        if (Has("beard") && male && !Has("child")) l = l with { Beard = true };
        else if (Has("shaven")) l = l with { Beard = false };
        foreach (var w in t)
        {
            if (w.StartsWith("hair_", StringComparison.Ordinal) && HairWords.TryGetValue(w[5..], out var hc)) l = l with { HairColor = hc };
            if (w.StartsWith("coat_", StringComparison.Ordinal) && ClothWords.TryGetValue(w[5..], out var cc)) l = l with { Cloth = cc, Cloth2 = cc.Darkened(0.35f) };
        }
        if (Has("abed")) { Bare(); l = l with { Hood = false, MainHand = "", OffHand = "" }; }   // nobody wears a hat or a pickaxe to bed
        if (Has("bald") || Has("long_hair") || Has("bun")) Bare();   // the words must be visible
        if (Has("abed")) { }
        else if (Has("straw_hat")) { Bare(); adds.Add("straw_hat"); l = l with { Hood = false }; }
        else if (Has("hat")) { Bare(); adds.Add("fur_cap"); l = l with { Hood = false }; }
        else if (Has("hood")) { Bare(); l = l with { Hood = true }; }
        else if (l.Hood && (Has("bald") || Has("old") || Has("long_hair") || Has("bun") || t.Any(w => w.StartsWith("hair_", StringComparison.Ordinal)))) l = l with { Hood = false };
        if (Has("apron")) adds.Add("apron");
        return l with { AddOns = string.Join(",", adds.Distinct()) };
    }

    /// <summary>The archetype's look without seasonal dress.</summary>
    public static ActorLook FromSeedPlain(ulong seed, string archetype)
    {
        archetype = archetype.ToLowerInvariant();
        if (archetype.IndexOf('+') is > 0 and var plus)
        {
            var bits = archetype[(plus + 1)..].Split('+', StringSplitOptions.RemoveEmptyEntries);
            _body = bits.Contains("f") ? BodyType.Female : bits.Contains("m") ? BodyType.Male : null;
            ActorLook l;
            try { l = FromSeedPlain(seed, archetype[..plus]); } finally { _body = null; }
            if (bits.Any(b => !SpeciesKinds.Contains(b) && !b.StartsWith("scale_", StringComparison.Ordinal)))
            {
                // a described person keeps one face whatever they wear: skin, hair and beard come from who they are, not from the outfit
                var id = new LookRng(Mix(seed, "face"));
                var face = Human(ref id, l.Archetype, l.Body);
                l = l with { Skin = face.Skin, HairColor = face.HairColor, Beard = face.Beard, Hair = face.Hair };
            }
            foreach (var b in bits.Where(SpeciesKinds.Contains)) l = AsSpecies(l, b, seed);
            foreach (var b in bits) if (b.StartsWith("scale_", StringComparison.Ordinal) && ScaleWords.TryGetValue(b[6..], out var scale)) l = l with { Skin = scale };
            return AsDescribed(l, bits, seed);
        }
        var r = new LookRng(Mix(seed, archetype));
        switch (archetype)
        {
            case "fighter":
            {
                var l = Human(ref r, archetype);
                return l with
                {
                    Torso = "Ranger", Arms = "Ranger", Legs = "Ranger", Feet = "Ranger", Pauldrons = true, Bracers = true, Belts = true, Kneepads = true,
                    ArmoredSlots = "torso,arms,feet", Metal = r.Pick(C("c4c8d0"), C("b8bcc4"), C("a9b1bd")), Cloth = r.Pick(C("8c1f1f"), C("1f3f8c"), C("246b3a")), Cloth2 = C("2b2b33"),
                    Leather = C("3a2a1e"), MainHand = r.Pick("sword", "sword", "sword_big", "axe"), OffHand = r.Pick("shield_heater", "shield_heater2"),
                    AddOns = "shoulderpads,cape" + (r.Chance(0.5f) ? ",helmet" + (1 + r.Int(3)) : ""), TorsoWidth = 1.08f, Scale = r.Range(1.0f, 1.06f),
                    Hair = l.Body == BodyType.Male ? r.Pick("Buzzed", "SimpleParted") : r.Pick("Buns", "BuzzedFemale"),
                };
            }
            case "rogue":
            {
                var l = Human(ref r, archetype);
                return l with
                {
                    Torso = "Ranger", Arms = "Ranger", Legs = "Ranger", Feet = "Ranger", Hood = true, Bracers = true, Belts = true,
                    Cloth = r.Pick(C("23262e"), C("2a2433"), C("1f2a2a")), Cloth2 = C("15161a"), Leather = C("2a1d16"), Metal = C("6c7078"),
                    MainHand = "dagger", OffHand = "dagger2", AddOns = r.Chance(0.5f) ? "mask" : "", Scale = r.Range(0.95f, 1.0f), TorsoWidth = 0.97f, Beard = false,
                };
            }
            case "bard":
            {
                // the one who wants to be looked at: bright cloth, a feather in the cap, a lute on the back
                var l = Human(ref r, archetype);
                var silk = r.Pick(C("8a1f4a"), C("1f6a6a"), C("b0621a"), C("5a2a8a"), C("2f7a3a"));
                return l with
                {
                    Torso = "Ranger", Arms = "Peasant", Legs = "Ranger", Feet = "Ranger", Belts = true,
                    Cloth = silk, Cloth2 = r.Pick(C("d8b04a"), C("e6dcc2"), C("2a2740")), Leather = C("5a3a22"), Metal = C("d8b45a"),
                    MainHand = "dagger", OffHand = "", AddOns = "feathered_cap,lute", TorsoWidth = 0.98f, Beard = l.Body == BodyType.Male && r.Chance(0.35f),
                    Hair = l.Body == BodyType.Male ? r.Pick("Long", "SimpleParted") : r.Pick("Long", "Buns"),
                };
            }
            case "ranger":
            {
                var l = Human(ref r, archetype);
                return l with
                {
                    Torso = "Ranger", Arms = "Ranger", Legs = "Ranger", Feet = "Ranger", Hood = r.Chance(0.6f), Bracers = true, Belts = true, Kneepads = true,
                    Cloth = r.Pick(C("3a5a2c"), C("4a5a34"), C("5a4a2a"), C("2f4f46")), Cloth2 = r.Pick(C("3a2f22"), C("2c3a28")), Leather = C("5a4028"), Metal = C("7c8078"),
                    MainHand = "bow", OffHand = "", AddOns = "quiver,cape", Scale = r.Range(0.99f, 1.05f),
                };
            }
            case "paladin":
            {
                var l = Human(ref r, archetype);
                return l with
                {
                    Torso = "Ranger", Arms = "Ranger", Legs = "Ranger", Feet = "Ranger", Pauldrons = true, Bracers = true, Belts = true, Kneepads = true,
                    ArmoredSlots = "torso,arms,legs,feet", Metal = r.Pick(C("dfe3ea"), C("e6d9b0")), Cloth = r.Pick(C("e8e2d0"), C("2a4a9a"), C("9a2a2a")), Cloth2 = r.Pick(C("c9a23a"), C("d8dce2")),
                    Leather = C("4a3524"), MainHand = "sword", OffHand = "shield_heater", AddOns = "shoulderpads,tabard,holy_symbol,cape", TorsoWidth = 1.08f, Scale = r.Range(1.01f, 1.06f),
                    Hair = l.Body == BodyType.Male ? r.Pick("Buzzed", "SimpleParted", "Long") : r.Pick("Buns", "Long"),
                };
            }
            case "barbarian":
            {
                var l = Human(ref r, archetype);
                return l with
                {
                    Torso = l.Body == BodyType.Male ? "" : "Peasant", Arms = "", Legs = "Ranger", Feet = "Ranger", Bracers = true, Belts = true, Kneepads = true,
                    Cloth = r.Pick(C("6a3a22"), C("4a4236"), C("5a2a22")), Cloth2 = C("3a2e24"), Leather = C("4a3220"), Metal = C("8a8880"), Grime = 0.25f,
                    MainHand = "axe", OffHand = "", AddOns = "fur_collar_dark", TorsoWidth = 1.14f, LimbThickness = 1.14f, Scale = r.Range(1.05f, 1.1f),
                    Hair = "Long", Beard = l.Body == BodyType.Male,
                };
            }
            case "monk":
            {
                // nothing to hide behind: a plain tunic, a broad sash, wrapped forearms and a string of beads
                var l = Human(ref r, archetype);
                var habit = r.Pick(C("b0581c"), C("8a2a1c"), C("c2952e"), C("3a4f6a"), C("6a6a52"));
                return l with
                {
                    Torso = l.Body == BodyType.Male ? "Peasant" : "Ranger", Arms = "", Legs = "Peasant", Feet = "Peasant", Bracers = true, Belts = false,
                    Cloth = habit, Cloth2 = r.Pick(C("3a2a20"), C("d8ccac"), C("2c2c34")), Leather = C("cfc2a2"), Metal = C("a89868"),
                    MainHand = "", OffHand = "", AddOns = "sash,beads", TorsoWidth = 0.99f, Scale = r.Range(0.98f, 1.03f), Beard = l.Body == BodyType.Male && r.Chance(0.3f),
                    Hair = l.Body == BodyType.Male ? r.Pick("", "", "Buzzed") : r.Pick("Buns", "BuzzedFemale"),
                };
            }
            case "wizard":
            {
                var l = Human(ref r, archetype);
                var robe = r.Pick(C("2a2f7a"), C("3b2473"), C("1f4a80"), C("4a1f6b"));
                return l with
                {
                    Torso = "Ranger", Arms = "Ranger", Legs = "Peasant", Feet = "Peasant", Belts = true,
                    Cloth = robe, Cloth2 = robe.Darkened(0.35f), Leather = C("4a3a2a"), Metal = C("d8b45a"),
                    MainHand = r.Pick("staff", "staff_b"), OffHand = "", AddOns = "robe,wizard_hat", TwoHanded = false,
                    Hair = l.Body == BodyType.Male ? r.Pick("Long", "SimpleParted") : "Long", Beard = l.Body == BodyType.Male && r.Chance(0.7f),
                    HairColor = r.Chance(0.4f) ? C("b8b8b0") : l.HairColor, TorsoWidth = 0.96f,
                };
            }
            case "sorcerer":
            {
                // magic by birth, not by study: no hat and no book, a coat like embers and a spark that will not leave the hand
                var l = Human(ref r, archetype);
                var coat = r.Pick(C("8f2318"), C("a8481a"), C("14566b"), C("6a1f5a"));
                return l with
                {
                    Torso = "Ranger", Arms = "Peasant", Legs = "Ranger", Feet = "Ranger", Bracers = true, Belts = true,
                    Cloth = coat, Cloth2 = r.Pick(C("e0b04a"), C("e8dcc0")), Leather = C("3a2418"), Metal = C("e0b858"),
                    MainHand = "spear", OffHand = "", AddOns = "cape,amulet,spark", TwoHanded = false, TorsoWidth = 0.97f, Beard = l.Body == BodyType.Male && r.Chance(0.3f),
                    Hair = l.Body == BodyType.Male ? r.Pick("Long", "SimpleParted") : r.Pick("Long", "Buns"),
                    HairColor = r.Chance(0.5f) ? r.Pick(C("b8431a"), C("e6e2d8"), C("d8a040")) : l.HairColor,
                };
            }
            case "druid":
            {
                // the wood has a say in what they wear: moss and bark colours, antlers on the brow, a mantle of leaves, a crooked staff
                var l = Human(ref r, archetype);
                var cloth = r.Pick(C("3f5a2a"), C("5a4a26"), C("4a3a2c"), C("2f5548"));
                return l with
                {
                    Torso = l.Body == BodyType.Male ? "Peasant" : "Ranger", Arms = "", Legs = "Ranger", Feet = "Ranger", Bracers = true, Belts = true,
                    Cloth = cloth, Cloth2 = r.Pick(C("5c4a26"), C("5a2a18"), C("3c4a2a")), Leather = C("4a3220"), Metal = C("8a7a52"),
                    MainHand = "crook", OffHand = "", AddOns = "antlers,leaf_mantle", TwoHanded = false, TorsoWidth = 0.99f, Beard = l.Body == BodyType.Male && r.Chance(0.65f),
                    Hair = l.Body == BodyType.Male ? r.Pick("Long", "Long", "SimpleParted") : "Long",
                    HairColor = r.Chance(0.3f) ? r.Pick(C("8a8a80"), C("7a4a1e")) : l.HairColor,
                };
            }
            case "warlock":
            {
                // somebody who signed something: dark robe, deep hood, and the patron's eye floating at the left hand
                var l = Human(ref r, archetype);
                var robe = r.Pick(C("35194f"), C("571521"), C("17403f"));
                return l with
                {
                    Torso = "Ranger", Arms = "Ranger", Legs = "Ranger", Feet = "Ranger", Hood = true, Bracers = true, Belts = true,
                    Cloth = robe, Cloth2 = r.Pick(C("5a2a7a"), C("2f6b4a"), C("7a1f2a")), Leather = C("241a16"), Metal = C("8a8f9a"),
                    MainHand = "dagger", OffHand = "", AddOns = "robe,amulet,eldritch_orb", TwoHanded = false, TorsoWidth = 0.95f, Beard = l.Body == BodyType.Male && r.Chance(0.4f),
                };
            }
            case "cleric":
            {
                var l = Human(ref r, archetype);
                return l with
                {
                    Torso = "Ranger", Arms = "Ranger", Legs = "Ranger", Feet = "Ranger", Pauldrons = true, Bracers = true,
                    ArmoredSlots = "arms,feet", Cloth = C("e6dfc8"), Cloth2 = C("b9a56a"), Leather = C("7a5a34"), Metal = r.Pick(C("d9c27a"), C("cfd3da")),
                    MainHand = "mace", OffHand = "shield_round", AddOns = "tabard,holy_symbol,shoulderpads", TorsoWidth = 1.04f,
                };
            }
            case "guard":
            {
                var l = Human(ref r, archetype);
                return l with
                {
                    Torso = "Ranger", Arms = "Ranger", Legs = "Ranger", Feet = "Ranger", Bracers = true, Kneepads = true, Belts = true, ArmoredSlots = "torso",
                    Cloth = C("7a2020"), Cloth2 = C("2b2b33"), Leather = C("4a3320"), Metal = C("9ea3ab"),
                    MainHand = "spear", OffHand = "shield_round2", AddOns = "helmet" + (1 + r.Int(2)) + ",tabard", TwoHanded = false, TorsoWidth = 1.05f,
                };
            }
            case "noble":
            {
                var l = Human(ref r, archetype);
                var rich = r.Pick(C("6b1f4a"), C("1f4a6b"), C("7a1f1f"), C("2f6b3a"), C("4a2a7a"));
                return l with
                {
                    Torso = "Ranger", Arms = "Peasant", Legs = "Peasant", Feet = "Ranger", Belts = true,
                    Cloth = rich, Cloth2 = rich.Darkened(0.5f), Leather = C("2a1a12"), Metal = C("e0c060"),
                    AddOns = "cape" + (r.Chance(0.35f) ? ",crown" : ""), Hair = l.Body == BodyType.Male ? r.Pick("Long", "SimpleParted") : r.Pick("Buns", "Long"),
                };
            }
            case "merchant":
            {
                var l = Human(ref r, archetype);
                return l with { Torso = "Peasant", Arms = "Peasant", Legs = "Peasant", Feet = "Ranger", Cloth = r.Pick(C("c9a04a"), C("a3584a"), C("5a8a7a")), Cloth2 = r.Pick(C("3a2a4a"), C("2a3a4a")), AddOns = "apron,pouch", TorsoWidth = 1.1f, TorsoDepth = 1.12f };
            }
            case "innkeeper":
            {
                var l = Human(ref r, archetype);
                return l with { Torso = "Peasant", Arms = "Peasant", Legs = "Peasant", Feet = "Peasant", Cloth = C("d0c8b0"), Cloth2 = C("4a3524"), AddOns = "apron", MainHand = "mug", TorsoWidth = 1.14f, TorsoDepth = 1.18f, Beard = l.Body == BodyType.Male };
            }
            case "priest":
            {
                var l = Human(ref r, archetype);
                return l with { Torso = "Peasant", Arms = "Peasant", Legs = "Peasant", Feet = "Peasant", Cloth = C("efe9d6"), Cloth2 = C("d8d0b4"), Leather = C("8a6a3a"), Metal = C("e0c060"), AddOns = "robe,tabard,holy_symbol", Hair = l.Body == BodyType.Male ? r.Pick("", "Buzzed") : "Buns" };
            }
            case "bandit":
            {
                var l = Human(ref r, archetype);
                bool hood = r.Chance(0.5f);
                return l with
                {
                    Torso = r.Pick("Ranger", "Peasant"), Arms = r.Pick("Ranger", "Peasant"), Legs = r.Pick("Ranger", "Peasant"), Feet = "Ranger", Hood = hood, Bracers = r.Chance(0.6f), Belts = true,
                    Cloth = r.Pick(C("5a4a32"), C("4a3a3a"), C("3f4a3a"), C("5a3a2a")), Cloth2 = C("2a2420"), Leather = C("3a2618"), Metal = C("7c7c80"), Grime = 0.45f,
                    MainHand = r.Pick("sword2", "axe_small", "club", "dagger"), OffHand = r.Chance(0.3f) ? "shield_wooden" : "", AddOns = r.Chance(0.6f) ? "mask" : "", Beard = l.Body == BodyType.Male && r.Chance(0.7f),
                };
            }
            case "cultist":
            {
                var l = Human(ref r, archetype);
                var robe = r.Pick(C("4a0f14"), C("2a0f2f"), C("1a1a1f"));
                return l with
                {
                    Torso = "Ranger", Arms = "Ranger", Legs = "Peasant", Feet = "Peasant", Hood = true, Cloth = robe, Cloth2 = robe.Darkened(0.4f), Leather = C("1a1412"), Metal = C("a08040"),
                    MainHand = r.Pick("dagger", "scythe", "dagger"), AddOns = "robe,amulet", Hair = "", Beard = false, EyeGlow = C("ff3020"), EyeGlowEnergy = r.Chance(0.5f) ? 1.5f : 0f,
                };
            }
            case "zombie":
            {
                var l = Human(ref r, archetype);
                return l with
                {
                    Skin = r.Pick(C("7f9a78"), C("8a9a86"), C("6f8a7a"), C("96a08a")), Torso = r.Pick("Peasant", "", "Peasant"), Arms = r.Pick("Peasant", ""), Legs = "Peasant", Feet = r.Pick("Peasant", ""),
                    Cloth = C("8a8a70"), Cloth2 = C("5a5648"), Leather = C("2a2018"), Grime = 0.8f, Gait = "zombie", HairColor = C("3a3a32"), Hair = r.Pick("", "Buzzed", "Long"), Beard = false,
                    EyeGlow = C("c8ff9a"), EyeGlowEnergy = 0.6f,
                };
            }
            case "goblin":
            {
                var l = Human(ref r, archetype, BodyType.Male);
                return l with
                {
                    Skin = r.Pick(C("8a9460"), C("7d8c5c"), C("949a66"), C("76885e")), Hair = "", Beard = false, Torso = r.Pick("Peasant", "Ranger"), Arms = "", Legs = "Peasant", Feet = "",
                    Hood = r.Chance(0.25f), Cloth = r.Pick(C("5a4a32"), C("4a3a2a"), C("6a3a2a")), Cloth2 = C("2f2a22"), Leather = C("3a2a1a"), Metal = C("6a6a60"), Grime = 0.6f,
                    Scale = r.Range(0.56f, 0.62f), Head = r.Range(1.5f, 1.62f), TorsoWidth = 1.12f, TorsoHeight = 1.0f, ArmLength = 1.14f, HandSize = 1.25f, LimbThickness = 1.1f,
                    AddOns = "head_goblin,bulk_goblin", MainHand = r.Pick("dagger", "axe_small", "club", "sword2"), OffHand = r.Chance(0.4f) ? "shield_wooden" : "", EyeGlow = C("ffd040"), EyeGlowEnergy = 0.5f,
                };
            }
            case "kobold":
            {
                var l = Human(ref r, archetype, BodyType.Male);
                return l with
                {
                    Skin = r.Pick(C("a8552a"), C("9a4a2a"), C("b06a30"), C("8a3a2a")), Hair = "", Beard = false, Torso = "Peasant", Arms = "", Legs = "", Feet = "",
                    Cloth = C("6a5a3a"), Cloth2 = C("3a3020"), Leather = C("3a2a1a"), Grime = 0.5f,
                    Scale = r.Range(0.46f, 0.5f), Head = 1.45f, TorsoWidth = 1.0f, TorsoHeight = 1.05f, ArmLength = 1.05f, LimbThickness = 0.95f, HandSize = 1.2f,
                    AddOns = "head_kobold,tail", MainHand = r.Pick("dagger", "spear_short"), EyeGlow = C("ffb020"), EyeGlowEnergy = 0.6f,
                };
            }
            case "hobgoblin":
            {
                var l = Human(ref r, archetype, BodyType.Male);
                return l with
                {
                    Skin = r.Pick(C("b5562a"), C("a84a30"), C("c0662a")), Hair = r.Pick("Buzzed", ""), HairColor = C("1b1512"), Beard = false,
                    Torso = "Ranger", Arms = "Ranger", Legs = "Ranger", Feet = "Ranger", Pauldrons = true, Bracers = true, Kneepads = true, Belts = true, ArmoredSlots = "torso,arms",
                    Cloth = C("5a1a1a"), Cloth2 = C("1f1f24"), Leather = C("2a1d16"), Metal = C("8a8e96"),
                    Scale = r.Range(1.0f, 1.05f), Head = 1.08f, TorsoWidth = 1.12f, AddOns = "head_hobgoblin", MainHand = "sword_big", OffHand = "shield_heater2",
                };
            }
            case "bugbear":
            {
                var l = Human(ref r, archetype, BodyType.Male);
                return l with
                {
                    Skin = r.Pick(C("7a5a34"), C("6a4a2a"), C("8a6a3a")), Hair = "Long", HairColor = C("3a2a18"), Beard = true,
                    Torso = "Peasant", Arms = "", Legs = "Peasant", Feet = "", Cloth = C("4a3f30"), Cloth2 = C("2f2820"), Leather = C("2a1d12"), Grime = 0.7f,
                    Scale = r.Range(1.16f, 1.22f), Head = 1.12f, TorsoWidth = 1.22f, TorsoDepth = 1.2f, ArmLength = 1.14f, LimbThickness = 1.2f, HandSize = 1.2f,
                    AddOns = "head_bugbear,bulk_bugbear", MainHand = "morningstar", TwoHanded = false,
                };
            }
            case "gnoll":
            {
                var l = Human(ref r, archetype, BodyType.Male);
                return l with
                {
                    Skin = r.Pick(C("8a6f48"), C("94784e"), C("7c6644")), Hair = "", HairColor = C("5a4228"), Beard = false,
                    Torso = "Peasant", Arms = "", Legs = "Peasant", Feet = "", Bracers = true, Belts = true, Cloth = C("5a3a2a"), Cloth2 = C("33291f"), Leather = C("33241a"), Grime = 0.7f,
                    Scale = r.Range(1.1f, 1.18f), Head = 1.1f, TorsoWidth = 1.05f, TorsoDepth = 1.08f, ArmLength = 1.12f, LimbThickness = 0.98f, HandSize = 1.12f,
                    AddOns = "head_gnoll", MainHand = "spear", TwoHanded = false,
                };
            }
            case "ogre_zombie":
                return FromSeed(seed, "ogre") with { Archetype = "ogre_zombie", Skin = r.Pick(C("7d8a74"), C("868c80"), C("748078")), Grime = 1f, EyeGlow = C("c8e070"), EyeGlowEnergy = 1.2f };
            case "orc":
            {
                var l = Human(ref r, archetype, BodyType.Male);
                return l with
                {
                    Skin = r.Pick(C("7e8a70"), C("75836a"), C("8a9279")), Hair = r.Pick("Long", "Buzzed", ""), HairColor = C("14120f"), Beard = false,
                    Torso = r.Pick("Ranger", ""), Arms = "", Legs = "Ranger", Feet = "Ranger", Pauldrons = true, Bracers = true, Belts = true,
                    Cloth = C("4a3a2a"), Cloth2 = C("2a2420"), Leather = C("2f2118"), Metal = C("55585e"), Grime = 0.5f,
                    Scale = r.Range(1.06f, 1.12f), Head = 1.05f, TorsoWidth = 1.2f, TorsoDepth = 1.12f, LimbThickness = 1.18f, HandSize = 1.12f,
                    AddOns = "head_orc,bulk_orc", MainHand = "axe_double", TwoHanded = true,
                };
            }
            case "ogre":
            {
                var l = Human(ref r, archetype, BodyType.Male);
                return l with
                {
                    Skin = r.Pick(C("a89a6a"), C("9a8a5a"), C("b0a070")), Hair = r.Pick("", "Buzzed"), HairColor = C("2a2018"), Beard = false,
                    Torso = "Peasant", Arms = "", Legs = "Peasant", Feet = "", Cloth = C("6a5a40"), Cloth2 = C("3a3024"), Leather = C("3a2a1a"), Grime = 0.75f,
                    Scale = r.Range(1.6f, 1.7f), Head = 0.92f, TorsoWidth = 1.3f, TorsoDepth = 1.45f, TorsoHeight = 1.04f, ArmLength = 1.08f, LimbThickness = 1.35f, HandSize = 1.25f,
                    AddOns = "head_ogre,bulk_ogre", MainHand = "club_big", TwoHanded = false,
                };
            }
            case "ghoul":
            {
                var l = Human(ref r, archetype, BodyType.Male);
                return l with
                {
                    Skin = r.Pick(C("9aa0a8"), C("8a94a0"), C("a8a8b0")), Hair = "", Beard = false, Torso = "", Arms = "", Legs = "Peasant", Feet = "",
                    Cloth = C("3a3a3a"), Cloth2 = C("1f1f22"), Grime = 0.8f, Gait = "zombie", Scale = 1.0f, Head = 1.04f, TorsoWidth = 0.92f, ArmLength = 1.16f, LimbThickness = 0.88f, HandSize = 1.3f,
                    AddOns = "ears_long,claws", EyeGlow = C("ff5a30"), EyeGlowEnergy = 2.0f,
                };
            }
            case "skeleton":
            case "skeleton_minion":
            case "skeleton_archer":
            case "skeleton_mage":
            {
                var l = Human(ref r, archetype, BodyType.Male);
                var bare = l with
                {
                    Variant = LookVariant.Skeleton, Skin = r.Pick(C("a8976f"), C("97845c"), C("b0a484"), C("85765a")), Hair = "", Beard = false,
                    Torso = "", Arms = "", Legs = "", Feet = "", TorsoWidth = 1f, Head = 1f, Scale = r.Range(0.96f, 1.03f), Grime = r.Range(0.5f, 0.9f),
                    Cloth = r.Pick(C("4a2a24"), C("2e3a40"), C("3d3a28"), C("35303a")), Cloth2 = C("26221d"), Leather = C("33261b"), Metal = r.Pick(C("6e6a60"), C("7a6e5c"), C("62666a")),
                    EyeGlow = r.Pick(C("8cffa0"), C("7fd8ff"), C("a8ff70")), EyeGlowEnergy = 3f,
                };
                string bones = r.Chance(0.15f) ? "bones_jawless" : "bones";
                return archetype switch
                {
                    "skeleton_minion" => bare with { AddOns = bones, MainHand = r.Pick("axe_small", "dagger", "club") },
                    "skeleton_archer" => bare with { AddOns = bones + (r.Chance(0.5f) ? ",cape" : ""), MainHand = "bow" },
                    "skeleton_mage" => bare with { AddOns = "bones,robe", Head = 0.92f, Torso = "Ranger", Arms = "Ranger", Hood = true, Belts = true, MainHand = "staff", EyeGlow = C("c08cff"), EyeGlowEnergy = 4f },
                    _ => bare with
                    {
                        AddOns = bones + r.Pick("", ",helmet1", ",helmet2") + r.Pick("", ",cape", ",shoulderpads"),
                        MainHand = r.Pick("sword", "sword2", "axe"), OffHand = r.Pick("shield_round", "shield_wooden", "shield_round2", ""),
                    },
                };
            }
            case "shadow":
            {
                var l = Human(ref r, archetype, BodyType.Male);
                return l with
                {
                    Hair = "", Beard = false, Torso = "", Arms = "", Legs = "", Feet = "", Hood = true, Variant = LookVariant.Ghost, Skin = C("08080c"), Cloth = C("0a0a10"),
                    Scale = 1.05f, ArmLength = 1.15f, HandSize = 1.3f, LimbThickness = 0.9f, EyeGlow = C("c0a0ff"), EyeGlowEnergy = 4f, AddOns = "",
                };
            }
            case "animated_armor":
            {
                var l = Human(ref r, archetype, BodyType.Male);
                return l with
                {
                    Hair = "", Beard = false, Torso = "Ranger", Arms = "Ranger", Legs = "Ranger", Feet = "Ranger", Pauldrons = true, Bracers = true, Kneepads = true, Belts = true, Hood = true,
                    ArmoredSlots = "torso,arms,legs,feet", Variant = LookVariant.HollowArmor, Metal = r.Pick(C("8a93a3"), C("7f8a8a")), Cloth = C("30343c"), Leather = C("30343c"),
                    AddOns = "helmet3,shoulderpads", MainHand = "sword_big", OffHand = "shield_heater", EyeGlow = C("40c8ff"), EyeGlowEnergy = 5f, Scale = 1.06f, TorsoWidth = 1.1f,
                };
            }
            case "villager":
            case "commoner":
            default:
            {
                var l = Human(ref r, archetype == "villager" ? "villager" : "commoner");
                bool mixRanger = r.Chance(0.25f);
                return l with
                {
                    Torso = "Peasant", Arms = r.Chance(0.85f) ? "Peasant" : "", Legs = mixRanger ? "Ranger" : "Peasant", Feet = r.Pick("Peasant", "Peasant", "Ranger"),
                    Belts = r.Chance(0.2f), AddOns = r.Pick("", "", "", "apron", "straw_hat", "pouch"), MainHand = r.Pick("", "", "", "", "pickaxe", "torch", "mug"),
                    Grime = r.Range(0f, 0.25f),
                };
            }
        }
    }
}
