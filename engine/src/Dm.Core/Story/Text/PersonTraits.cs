using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Dm.Core.Story.Text;

/// <summary>
/// Reads what a person looks like out of their description (English or Spanish) as a short list of plain traits, so a
/// client can draw the body the story talks about: f, m, child, young, old, tall, small, broad, round, lean, stooped,
/// bald, beard, shaven, long_hair, bun, hood, hat, straw_hat, apron, hair_{colour}, coat_{colour}.
/// Words are only trusted where they describe the person ("bald", not "a coat gone bald at the cuffs").
/// </summary>
public static class PersonTraits
{
    const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>What may follow an adjective that is about the person and not about a thing.</summary>
    const string OfPerson = @"(?=\s*(?:[,;.:]|$|\band\b|\by\b|\bbut\b|\bpero\b|\bwith\b|\bcon\b|-?bodied|\b(?:wo)?man\b|\bfigure\b|\bold\b|\byoung\b|\bhombre\b|\bmujer\b|\bgirl\b|\bboy\b))";

    static bool Has(string text, string pattern) => Regex.IsMatch(text, $@"\b(?:{pattern})\b", Opt);
    static bool Is(string text, string adjectives) => Regex.IsMatch(text, $@"\b(?:{adjectives})\b{OfPerson}", Opt);

    static readonly (string Colour, string Words)[] Colours =
    {
        ("white", "white|silver(?:y)?|snowy|blanc[oa]s?|platead[oa]s?|can[oa]s?"), ("grey", "gr[ea]y(?:ing)?|iron|ash(?:en|y)?|gris(?:es)?|entrecan[oa]"),
        ("red", "red|ginger|auburn|copper(?:y)?|crimson|scarlet|roj[oa]s?|pelirroj[oa]s?|cobriz[oa]s?|carmes[ií]|escarlata"), ("yellow", "blonde?|fair|golden|straw|yellow|flaxen|rubi[oa]s?|dorad[oa]s?|amarill[oa]s?"),
        ("black", "black|raven|dark|negr[oa]s?|oscur[oa]s?"), ("brown", "brown|chestnut|russet|casta[ñn][oa]s?|marr[oó]n(?:es)?|pard[oa]s?"),
        ("green", "green|verdes?"), ("blue", "blue|indigo|azul(?:es)?"), ("purple", "purple|violet|plum|morad[oa]s?|violetas?"),
    };

    static string? ColourOf(string text, string nouns)
    {
        foreach (var (colour, words) in Colours)
            if (Regex.IsMatch(text, $@"\b(?:{words})(?:[ -](?!(?:and|y|e|with|con|an?|the|una?|el|la|in|en)\b)[\w-]+){{0,2}}[ -](?:{nouns})\b", Opt) || Regex.IsMatch(text, $@"\b(?:{nouns})(?: [\w-]+){{0,1}} (?:{words})\b", Opt)) return colour;
        return null;
    }

    /// <param name="gender">"f", "m" or anything else for unknown.</param>
    /// <param name="occupation">Only read for age ("schoolgirl", "lamp boy") and gender.</param>
    /// <param name="line">Their one-line summary: only an age it opens with is read ("Seventeen, nine days in the post").</param>
    public static List<string> Of(string? gender, string? occupation, string? appearance, string? line = null)
    {
        string age = Regex.Match(line ?? "", @"^\W*(?:(?:aged|about|barely|just|only|not yet|de|con|apenas|reci[eé]n cumplid[oa]s?)\s+)?([\w-]+(?:\s+y\s+\w+)?(?:[\s-]+(?:years?|a[ñn]os)(?:[\s-]+old)?)?)(?=\s*(?:[,;.]|\band\b|\by\b|$))", Opt).Groups[1].Value;
        string look = (appearance ?? "").Trim(), work = (occupation ?? "").Trim();
        string head = look.Split(new[] { ',', ';', '.', ':' }, 2)[0];   // "A boy of nine, …": who they are comes first
        string who = work + " . " + head;
        var t = new List<string>();

        const string girl = "girl|schoolgirl|lass|ni[ñn]a|muchacha|chiquilla|colegiala|cr[ií]a", boy = "boy|schoolboy|lad|ni[ñn]o|muchacho|chiquillo|colegial|cr[ií]o";
        bool woman = Has(who, $"woman|lady|widow|crone|grandmother|matron|mujer|se[ñn]ora|viuda|anciana|vieja|abuela|{girl}"), man = Has(who, $"man|gentleman|widower|grandfather|hombre|se[ñn]or|viudo|anciano|viejo|abuelo|{boy}");
        if (gender is "f" or "m") t.Add(gender); else if (woman != man) t.Add(woman ? "f" : "m");

        const string small = "four|five|six|seven|eight|nine|ten|eleven|twelve", chico = "cuatro|cinco|seis|siete|ocho|nueve|diez|once|doce";
        bool child = Regex.IsMatch(who, $@"\b(?:child|kid|urchin|pupil|{girl}|{boy})\b(?!['’]s|hood)", Opt)
            || Regex.IsMatch(look, $@"\b(?:(?:{small}|[4-9]|1[0-2])[- ]years?[- ]old|(?:aged|about|perhaps|maybe) (?:{small}|[4-9]|1[0-2])(?= *(?:[,;.]|$))|de (?:unos )?(?:{chico}|[4-9]|1[0-2]) a[ñn]os)\b", Opt);
        bool old = !child && (Has(who, "elderly|aged|ancient|grandmother|grandfather|crone|anciano|anciana|abuelo|abuela|old (?:wo)?man|(?:hombre|mujer) viej[oa]|viej[oa]")
            || Is(look, "old|elderly|ancient|viej[oa]|ancian[oa]") || Has(look, "(?:sixt|sevent|eight|ninet)(?:y|yish|ies|y-\\w+)|sesent(?:a|ón|ona)|setent(?:a|ón|ona)|ochent(?:a|ón|ona)|noventa|(?:sesenta|setenta|ochenta) y \\w+"));
        if (!child && !old && age.Length > 0)
        {
            child = Regex.IsMatch(age, $@"^(?:{small}|{chico}|[4-9]|1[0-2])(?:$|[\s-]+(?:years?|a[ñn]os))", Opt);
            old = Regex.IsMatch(age, @"^(?:(?:sixt|sevent|eight|ninet)(?:y|ish|yish)|sesenta|setenta|ochenta|noventa|[6-9]\d(?!\d))", Opt);
        }
        bool teen = Regex.IsMatch(age, @"^(?:(?:thir|four|fif|six|seven|eigh|nine)teen|trece|catorce|quince|diecis[eé]is|diecisiete|dieciocho|diecinueve|1[3-9](?!\d))", Opt);
        if (child) t.Add("child");
        else if (old) t.Add("old");
        else if (teen || Has(who + " " + look, "teen|teenage|teenaged|teenager|adolescent|adolescente") || Is(look, "young|youthful|joven|(?:thir|four|fif|six|seven|eigh|nine)teen")) t.Add("young");

        if (Is(look, "tall|towering|very tall|alt[oa]|alt[ií]sim[oa]")) t.Add("tall");
        else if (Is(look, "small|short|tiny|diminutive|baj[oa]|bajit[oa]|menud[oa]|peque[ñn][oa]|diminut[oa]")) t.Add("small");
        if (Has(look, "thickset|stout|burly|heavyset|stocky|brawny|barrel-chested|broad-shouldered|fornid[oa]|corpulent[oa]|robust[oa]|reci[oa]|de hombros anchos") || Is(look, "broad|square|big|heavy|anch[oa]")) t.Add("broad");
        else if (Has(look, "plump|portly|rotund|pot-bellied|round-bellied|gord[oa]|regordet[ea]|rolliz[oa]|barrig[óo]n|barrigona") || Is(look, "round|fat|redond[oa]")) t.Add("round");
        else if (Has(look, "lanky|gaunt|skinny|wiry|scrawny|rawboned|delgad[oa]|flac[oa]|enjut[oa]|esbelt[oa]|huesud[oa]|espigad[oa]") || Is(look, "lean|thin|bony|slight|spare|slender|slim|narrow")) t.Add("lean");
        if (Has(look, "stooped|stooping|hunched|hunchbacked|bent-backed|bent double|encorvad[oa]|jorobad[oa]")) t.Add("stooped");
        else if (Has(look, "straight-backed|upright|ramrod|erguid[oa]|muy derech[oa]")) t.Add("upright");

        if (Is(look, "bald|balding|calv[oa]|hairless") || Has(look, "bald-headed|bald head|bald pate|shaven-headed|shaved head|shaven head|cabeza rapada|cabeza calva|medio calv[oa]")) t.Add("bald");
        if (Has(look, "clean-shaven|beardless|lampi[ñn]o|bien afeitado")) t.Add("shaven");
        else if (Has(look, "beard|bearded|whiskers|side-whiskers|barba|barbas|barbudo|perilla")) t.Add("beard");
        if (Has(look, "bun|topknot|mo[ñn]o")) t.Add("bun");
        else if (Has(look, "plaits?|braids?|braided|ponytail|long hair|long-haired|trenzas?|melena|coleta|pelo largo|cabello largo")) t.Add("long_hair");
        const string hair = "hair|haired|braids?|plaits?|curls|bun|mane|locks|beard|pelo|cabellos?|trenzas?|rizos|melena|mo[ñn]o|barba";
        string? tint = Has(look, "pelirroj[oa]|redhead") ? "red" : ColourOf(look, hair);
        if (tint is not (null or "green" or "blue" or "purple")) t.Add("hair_" + tint);

        if (Has(look, "straw hat|sombrero de paja")) t.Add("straw_hat");
        else if (Has(look, "hood|hooded|cowl|capucha|encapuchad[oa]")) t.Add("hood");
        else if (Has(look, "cap|hat|bonnet|gorr[oa]|sombrero|boina")) t.Add("hat");
        if (Has(look, "apron|delantal|mandil")) t.Add("apron");
        if (ColourOf(look, "coat|overcoat|cloak|cape|shawl|robes?|dress|gown|tunic|shirt|jacket|doublet|jerkin|smock|vest|waistcoat|abrigo|capa|manto|chal|t[úu]nica|vestido|camisa|chaqueta|jub[óo]n|chaleco|casaca|sayo") is { } cloth) t.Add("coat_" + cloth);
        return t;
    }
}
