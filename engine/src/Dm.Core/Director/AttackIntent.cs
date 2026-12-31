using System.Text.RegularExpressions;

namespace Dm.Core.Director;

/// <summary>
/// What the player's words say about turning on someone who is not an enemy: whether they declare an attack at all, and
/// whether they already said, in the same breath, that they know what it means. English and Spanish.
/// </summary>
public static class AttackIntent
{
    private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex Blow = new(
        @"\b(?:i|we)\s+(?:\w+\s+){0,3}?(?:attack|strike|stab|kill|charge|rush|swing\s+(?:\w+\s+){0,4}at|shoot|slash|punch|ambush|cut\s+(?:him|her|them)\s+down)\b" +
        // "I draw my blade and strike him": one deed after another, all of them the speaker's own.
        @"|\b(?:i|we)\s+(?:draw|pull|raise|lift|grab|snatch|take|step|leap|jump|lunge|move|run|kick|unsheathe|heft|swing)\b[^.;:?!""]{0,60}?(?:,|\band|\bthen)\s+(?:then\s+)?(?:i\s+)?(?:attack|strike|stab|kill|charge|shoot|slash|punch)\b" +
        @"|\b(?:ataco|atacamos|golpeo|apuñalo|mato|matamos|embisto|cargo\s+contra|cargamos\s+contra|le\s+disparo|les\s+disparo|disparo\s+a|me\s+lanzo\s+contra)\b", Opt);

    private static readonly Regex EyesOpen = new(
        @"\b(?:go(?:ing)?\s+through\s+with\s+it|(?:no|is\s+no|there'?s\s+no)\s+(?:going|turning|way)\s+back|i\s+(?:know|accept|understand)\s+(?:\w+\s+)?(?:what\s+(?:this|it)\s+(?:means|costs|will\s+cost)|the\s+(?:consequences|price|cost))|whatever\s+(?:it|this)\s+costs)\b" +
        @"|\b(?:no\s+hay\s+(?:vuelta|marcha)\s+atr[aá]s|s[eé]\s+lo\s+que\s+(?:hago|(?:esto\s+)?significa|(?:me\s+)?(?:va\s+a\s+costar|cuesta))|(?:asumo|acepto)\s+(?:las\s+consecuencias|el\s+precio)|cueste\s+lo\s+que\s+cueste)\b", Opt);

    private static readonly Regex Doubt = new(@"\?|\b(?:if|unless|don'?t|won'?t|not\s+(?:going|ready)|si|salvo)\b", Opt);

    /// <summary>The words announce a blow against someone (not a question or a condition).</summary>
    public static bool Declared(string? text) => text is not null && Blow.IsMatch(text) && !Doubt.IsMatch(text);

    /// <summary>The player already said they go through with it, so asking again would only waste their time.</summary>
    public static bool Confirmed(string? text) => text is not null && EyesOpen.IsMatch(text) && !Doubt.IsMatch(text);
}
