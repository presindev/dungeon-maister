using System.Text.RegularExpressions;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>
/// A plain order typed in a fight, read by the engine so that words do what the buttons do: "I hit her with my fist",
/// "ataco al bandido con el hacha", "I end my turn". Anything with more in it than a blow, a target and a weapon (a stunt, a
/// question, a threat, sand in the eyes) is not an order and goes to the DM as before.
/// </summary>
public sealed partial record CombatOrder(string Kind, string? TargetId = null, string? WeaponId = null, string Option = "damage", bool KnockOut = false, bool Fists = false)
{
    public sealed record Foe(string Id, string Name, int DistanceFeet);
    public sealed record Arm(string Id, string Name, bool Ranged, bool InHand);

    private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex Blow = new(
        @"\b(?:attack|hit|strike|stab|slash|swing|punch|kick|headbutt|cut|chop|smash|bash|thrust|lunge|charge|shoot|fire|loose|hack|cleave|skewer|jab|clobber|smack|slap)\b" +
        @"|\b(?:ataco|golpeo|pego|apuñalo|corto|embisto|cargo|disparo|acuchillo|clavo|pateo|abofeteo|atizo|tajo|lanzo|(?:doy|meto|suelto|pego)\s+(?:un[oa]?|otr[oa])\s+(?:puñetazo|golpe|patada|tajo|espadazo|hachazo|estocada|cabezazo|bofetada)|puñetazo|patada)\b", Opt);
    private static readonly Regex Grapple = new(@"\b(?:grapple|wrestle|agarro|sujeto|forcejeo)\b", Opt);
    private static readonly Regex Shove = new(@"\b(?:shove|push|empujo)\b", Opt);
    private static readonly Regex Down = new(@"\b(?:down|over|prone|to the (?:ground|floor)|al suelo|tumb\w+|derrib\w+)\b", Opt);
    private static readonly Regex Bare = new(@"\b(?:fists?|punch|kick|headbutt|slap|bare hands?|knuckles|knee|elbow|puños?|puñetazo|patada|pateo|cabezazo|bofetada|abofeteo|manos desnudas|rodilla|codo)\b", Opt);
    private static readonly Regex WithSteel = new(@"\b(?:attack|strike|stab|slash|chop|hack|cleave|skewer|ataco|apuñalo|corto|acuchillo)\b", Opt);
    private static readonly Regex Clause = new(@"[.,;:!]|\b(?:and|then|y|luego)\b", Opt);
    private static readonly Regex Spare = new(@"\b(?:knock (?:him|her|them|it) out|without killing|not to kill|non-?lethal|flat of|sin matar\w*|no (?:lo|la) mato|de plano|dejar\w* inconsciente)\b", Opt);
    private static readonly Regex Deadly = new(@"\b(?:kill|to death|mat(?:o|ar|arl[oa])|hasta la muerte)\b", Opt);
    private static readonly Regex Shot = new(@"\b(?:shoot|fire|loose|disparo|arrow|bolt|flecha|virote)\b", Opt);
    private static readonly Regex NotAnOrder = new(@"\?|\b(?:if|unless|don'?t|won'?t|can'?t|before|after|while|until|instead|pretend|feint|threaten|si|salvo|antes|mientras|hasta|finjo|amago|amenazo)\b", Opt);
    private static readonly Regex Nearest = new(@"\b(?:closest|nearest|next to me|más cerca\w*|cercan[oa])\b", Opt);

    private static readonly Regex Ends = new(@"^\s*(?:i\s+)?(?:end (?:my )?turn|pass(?: my turn)?|(?:i'm |i am )?done|termino(?: mi)? turno|acabo(?: mi)? turno|paso(?: turno)?|fin de(?:l)? turno)\s*[.!]*\s*$", Opt);
    private static readonly Regex Dodges = new(@"^\s*(?:i\s+)?(?:dodge|take the dodge action|defend myself|(?:me )?esquivo|me defiendo|me cubro)\s*[.!]*\s*$", Opt);

    private static readonly Dictionary<string, string[]> SpanishArms = new(StringComparer.Ordinal)
    {
        ["espada"] = new[] { "sword", "rapier", "scimitar" }, ["espadon"] = new[] { "greatsword" }, ["mandoble"] = new[] { "greatsword" }, ["estoque"] = new[] { "rapier" }, ["cimitarra"] = new[] { "scimitar" },
        ["hacha"] = new[] { "axe" }, ["arco"] = new[] { "bow" }, ["ballesta"] = new[] { "crossbow" }, ["daga"] = new[] { "dagger" }, ["punal"] = new[] { "dagger" }, ["maza"] = new[] { "mace", "maul" },
        ["martillo"] = new[] { "hammer", "maul" }, ["lanza"] = new[] { "spear", "lance", "pike" }, ["jabalina"] = new[] { "javelin" }, ["baston"] = new[] { "staff" }, ["mayal"] = new[] { "flail" }, ["honda"] = new[] { "sling" }, ["garrote"] = new[] { "club" }, ["knife"] = new[] { "dagger", "knife" }, ["cuchillo"] = new[] { "dagger", "knife" }, ["navaja"] = new[] { "dagger", "knife" },
    };

    // What a blow may be dressed in and still be only a blow.
    private static readonly HashSet<string> Dressing = new((
        "i i'm im my we the a an at to on of in with and then again once more now this that his her him them it its their he she they me myself you your for from up out into against another other one first last go going "
        + "hard harder as hard can could fast quick quickly full force all strength weight might back try step move close run rush dash over towards toward swing swinging my draw drawn raise lift bring both hands hand another death muerte blow time still just right straight "
        + "attack hit strike stab slash swing punch kick headbutt cut chop smash bash thrust lunge charge shoot fire loose hack cleave skewer jab clobber smack slap grapple wrestle shove push down prone ground floor knock kill killing without lethal nonlethal flat out "
        + "face head chest ribs belly gut stomach jaw nose arm leg shoulder side throat neck knee shin fist fists elbow bare knuckles weapon blade arrow bolt closest nearest whoever whichever is are nearby enemy foe target "
        + "yo mi mis tu tus el la los las un una unos lo le les al del de en con contra y e a otra otro vez mas ya ahora fuerte fuerza toda todas mis fuerzas todo su sus se me voy hacia sobre por encima acerco corro saco levanto alzo cara cabeza pecho costillas vientre "
        + "estomago mandibula nariz brazo pierna hombro cuello garganta rodilla codo puno punos punetazo golpe patada tajo espadazo hachazo estocada cabezazo bofetada mano manos desnudas arma hoja flecha virote cerca cercano cercana enemigo enemiga que este esta esa ese "
        + "ataco golpeo pego apunalo corto embisto cargo disparo acuchillo clavo pateo abofeteo atizo lanzo doy meto suelto agarro sujeto forcejeo empujo suelo sin matar matarlo matarla mato plano dejarlo dejarla inconsciente").Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

    /// <summary>The enemy the player named last, looking back through what they have said.</summary>
    public static string? LastNamed(IEnumerable<string> saidNewestFirst, IReadOnlyList<Foe> foes)
    {
        foreach (var words in saidNewestFirst.Select(t => Regex.Split(TextNorm.Fold(t), @"[^\p{L}\p{Nd}]+").ToHashSet(StringComparer.Ordinal)))
            if (foes.Select(f => (f.Id, n: Regex.Split(TextNorm.Fold(f.Name), @"[^\p{L}\p{Nd}]+").Count(w => w.Length >= 3 && w != "the" && words.Contains(w)))).Where(x => x.n > 0).OrderByDescending(x => x.n).Select(x => x.Id).FirstOrDefault() is { } id)
                return id;
        return null;
    }

    private static bool Called(Arm a, string word)
    {
        string name = TextNorm.Fold(a.Name);
        if (word.Length >= 3 && Regex.Split(name, @"[^\p{L}]+").Any(p => p == word || p.EndsWith(word, StringComparison.Ordinal) && word is "sword" or "axe" or "bow" or "staff" or "hammer")) return true;
        return SpanishArms.TryGetValue(word, out var kinds) && kinds.Any(name.Contains);
    }

    /// <summary>
    /// The blow that began a fight, already understood and confirmed: only whom and with what is read from the words, however much else is in
    /// them. Newest first: "yes, I mean it" leaves both to what was said before it. Null when it was no blow with a weapon or a fist.
    /// </summary>
    public static CombatOrder? Declared(IEnumerable<string?> saidNewestFirst, IReadOnlyList<Foe> foes, IReadOnlyList<Arm> arms)
    {
        var said = saidNewestFirst.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!).ToList();
        if (foes.Count == 0 || !said.Any(Blow.IsMatch) || said.Any(t => Grapple.IsMatch(t) || Shove.IsMatch(t))) return null;
        string target = LastNamed(said, foes) ?? foes.OrderBy(f => f.DistanceFeet).ThenBy(f => f.Id, StringComparer.Ordinal).First().Id;
        foreach (string text in said)
        {
            var words = Regex.Split(TextNorm.Fold(text), @"[^\p{L}\p{Nd}']+").Where(w => w.Length > 0).ToHashSet(StringComparer.Ordinal);
            if (arms.Where(a => words.Any(w => Called(a, w))).OrderByDescending(a => a.InHand).FirstOrDefault() is { } arm) return new CombatOrder("attack", target, arm.Id, KnockOut: Spare.IsMatch(text));
            // "I kick the barrels over and attack": the kick was for the barrels.
            bool apart = Clause.Split(text).Any(c => WithSteel.IsMatch(c) && !Bare.IsMatch(c));
            if (!apart && Bare.IsMatch(text)) return new CombatOrder("attack", target, null, KnockOut: Spare.IsMatch(text) || !Deadly.IsMatch(text), Fists: true);
        }
        return new CombatOrder("attack", target, arms.FirstOrDefault(a => a.InHand)?.Id, KnockOut: said.Any(Spare.IsMatch), Fists: !arms.Any(a => a.InHand));
    }

    /// <summary>The order in the words, or null when they are no plain order. <paramref name="others"/>: names of people here who are not enemies.</summary>
    public static CombatOrder? Read(string? text, IReadOnlyList<Foe> foes, IReadOnlyList<Arm> arms, IEnumerable<string> others, string? lastId = null)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 160) return null;
        if (Ends.IsMatch(text)) return new CombatOrder("end");
        if (Dodges.IsMatch(text)) return new CombatOrder("dodge");
        bool grapple = Grapple.IsMatch(text), shove = Shove.IsMatch(text);
        if (NotAnOrder.IsMatch(text) || text.Contains('"') || foes.Count == 0 || !(Blow.IsMatch(text) || grapple || shove)) return null;

        var said = Regex.Split(TextNorm.Fold(text), @"[^\p{L}\p{Nd}']+").Where(w => w.Length > 0).ToList();
        static HashSet<string> Parts(string name) => Regex.Split(TextNorm.Fold(name), @"[^\p{L}\p{Nd}]+").Where(w => w.Length >= 3 && w is not ("the" or "and" or "los" or "las" or "del")).ToHashSet(StringComparer.Ordinal);

        var foeParts = foes.Select(f => (f, parts: Parts(f.Name))).ToList();
        var spokenOfFoes = foeParts.SelectMany(x => x.parts).ToHashSet(StringComparer.Ordinal);
        // Somebody who is no enemy is named: that is not a blow to strike without a word about it.
        if (others.SelectMany(Parts).Where(p => !spokenOfFoes.Contains(p) && !Dressing.Contains(p)).Any(said.Contains)) return null;

        var named = foeParts.Select(x => (x.f, n: x.parts.Count(said.Contains))).Where(x => x.n > 0).ToList();
        // "I kick it again" may as well be the brazier.
        if (named.Count == 0 && said.Contains("it") && (said.Contains("kick") || shove)) return null;
        Foe target = named.Count > 0
            ? named.OrderByDescending(x => x.n).ThenBy(x => x.f.DistanceFeet).ThenBy(x => x.f.Id, StringComparer.Ordinal).First().f
            // "I punch her again": whoever the last words were about, unless the nearest is asked for.
            : foes.OrderBy(f => f.Id == lastId && !Nearest.IsMatch(text) ? 0 : 1).ThenBy(f => f.DistanceFeet).ThenBy(f => f.Id, StringComparer.Ordinal).First();

        var armWords = said.Where(w => arms.Any(a => Called(a, w))).ToHashSet(StringComparer.Ordinal);

        // More in it than a blow, a target and a weapon: the DM's.
        var rest = said.Where(w => !Dressing.Contains(w) && !spokenOfFoes.Contains(w) && !armWords.Contains(w)).Distinct().ToList();
        if (rest.Count > 0) return null;

        if (grapple) return new CombatOrder("attack", target.Id, null, "grapple", Fists: true);
        if (shove) return new CombatOrder("attack", target.Id, null, Down.IsMatch(text) ? "shove_prone" : "shove_push", Fists: true);
        bool spare = Spare.IsMatch(text);
        if (armWords.Count > 0)
            return new CombatOrder("attack", target.Id, arms.Where(a => armWords.Any(w => Called(a, w))).OrderByDescending(a => armWords.Count(w => Called(a, w))).ThenByDescending(a => a.InHand).First().Id, KnockOut: spare);
        // Fists fell people; they do not kill them unless that is what was said (SRD: a melee attacker may choose to knock out).
        if (Bare.IsMatch(text)) return new CombatOrder("attack", target.Id, null, KnockOut: spare || !Deadly.IsMatch(text), Fists: true);
        if (Shot.IsMatch(text)) return arms.OrderByDescending(a => a.InHand).FirstOrDefault(a => a.Ranged) is { } bow ? new CombatOrder("attack", target.Id, bow.Id) : null;
        return new CombatOrder("attack", target.Id, arms.FirstOrDefault(a => a.InHand)?.Id, KnockOut: spare, Fists: !arms.Any(a => a.InHand));
    }
}
