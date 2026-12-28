using System.Text;

namespace Dm.Core.Knowledge;

/// <summary>Where a card's statement comes from in the pinned SRD: a section id, a PDF page and a verbatim quote.</summary>
public sealed record RuleAnchor(string SectionId, int PdfPage, string Quote);

/// <summary>A note added to a card by the override layer (see <see cref="RulingMerger"/>).</summary>
public sealed record RuleNote(string RulingId, PrecedenceTier Tier, string Text);

/// <summary>
/// One adjudication card: what a rule says, what it leaves to the DM, what the engine computes and
/// what is commonly got wrong. Cards are data for the DM model, rendered as declarative text.
/// </summary>
public sealed record RuleCard
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string Kind { get; init; } = "";
    public IReadOnlyList<string> Intents { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];
    public IReadOnlyList<string> Requires { get; init; } = [];
    public IReadOnlyList<string> Aliases { get; init; } = [];
    public IReadOnlyList<RuleAnchor> Anchors { get; init; } = [];

    /// <summary>"srd-text" for cards built from the SRD; the tier name for cards created by a ruling.</summary>
    public string Provenance { get; init; } = "srd-text";
    public string Status { get; init; } = "draft";

    public string Rule { get; init; } = "";
    public string DmDecides { get; init; } = "";
    public string EngineResolves { get; init; } = "";
    public string CommonMistakes { get; init; } = "";

    /// <summary>Additive rulings, highest precedence first.</summary>
    public IReadOnlyList<RuleNote> Notes { get; init; } = [];

    /// <summary>One line per section a ruling replaced, naming what it replaced and why.</summary>
    public IReadOnlyList<string> OverrideLines { get; init; } = [];

    /// <summary>Estimated prompt tokens (characters / 4) of <see cref="ToPromptText"/>.</summary>
    public int Tokens => (ToPromptText().Length + 3) / 4;

    /// <summary>Compact rendering for a prompt. Always ends with the card id.</summary>
    public string ToPromptText()
    {
        var sb = new StringBuilder();
        sb.Append("### ").Append(Title);
        if (Provenance != "srd-text") sb.Append(" [").Append(Provenance).Append(']');
        sb.Append('\n');
        Line(sb, "Rule", Rule);
        Line(sb, "DM decides", DmDecides);
        Line(sb, "Engine resolves", EngineResolves);
        Line(sb, "Common mistakes", CommonMistakes);
        foreach (var n in Notes)
            sb.Append("Ruling (").Append(RulingMerger.TierName(n.Tier)).Append(", ").Append(n.RulingId).Append("): ")
              .Append(n.Text).Append('\n');
        foreach (var o in OverrideLines) sb.Append(o).Append('\n');
        sb.Append("— ").Append(Id);
        return sb.ToString();
    }

    private static void Line(StringBuilder sb, string label, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        sb.Append(label).Append(": ").Append(text.Replace('\n', ' ').Trim()).Append('\n');
    }

    /// <summary>Title, aliases and intents: the words that name the card.</summary>
    internal string HeadText() => Title + " " + string.Join(' ', Aliases) + " " + string.Join(' ', Intents).Replace('_', ' ');

    /// <summary>Text indexed for search: the head, then the rule, the DM's part and ruling notes.</summary>
    internal string SearchText()
    {
        var head = HeadText();
        return string.Join(' ', head, Rule, DmDecides, string.Join(' ', Notes.Select(n => n.Text)));
    }
}
