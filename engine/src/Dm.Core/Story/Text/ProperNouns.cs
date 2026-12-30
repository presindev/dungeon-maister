namespace Dm.Core.Story.Text;

/// <summary>A capitalised word run that may be a proper name.</summary>
public sealed class NameCandidate
{
    public string Phrase { get; set; } = "";
    public int Index { get; set; }
    /// <summary>The folded words of the phrase.</summary>
    public List<string> Tokens { get; set; } = new();
    /// <summary>False when the only evidence is a capital letter at the start of a sentence.</summary>
    public bool Strong { get; set; }
    /// <summary>The run opens a sentence, so its first word may be capitalised for that alone ("Try Loreva Saleny").</summary>
    public bool OpensSentence { get; set; }
}

/// <summary>
/// Proper-noun detector good enough for English and Spanish prose: runs of capitalised words, joined through
/// lower-case particles ("de", "of the"). A capital at the start of a sentence is weak evidence unless the word
/// is followed by a speech verb, an apposition or a possessive, or recurs capitalised mid-sentence.
/// </summary>
public static class ProperNouns
{
    private static readonly HashSet<string> Particles = new(StringComparer.Ordinal) { "de", "del", "la", "las", "los", "of", "the", "von", "van", "y", "da", "di", "el" };

    private static readonly HashSet<string> SpeechVerbs = new(StringComparer.Ordinal)
    {
        "says","said","asks","asked","replies","replied","answers","answered","smiles","smiled","nods","nodded","laughs","laughed","shrugs","sighs",
        "whispers","whispered","shouts","shouted","mutters","frowns","looks","turns","steps","leans","grins","growls","snaps","adds","continues",
        "tells","told","points","raises","lowers","shakes","stares","watches","waits","stands","sits","walks","draws","hands","offers","takes",
        "dice","dijo","pregunta","pregunto","responde","respondio","contesta","sonrie","asiente","rie","suspira","susurra","grita","murmura","mira",
        "senala","anade","continua","gruñe","grune","levanta","baja","espera","camina","ofrece","toma","frunce","se",
    };

    /// <summary>Capitalised words that open sentences constantly and are never names on their own.</summary>
    private static readonly HashSet<string> Openers = new(StringComparer.Ordinal)
    {
        "then","there","here","now","when","while","after","before","once","soon","still","perhaps","maybe","behind","beyond","above","below",
        "inside","outside","somewhere","someone","something","nothing","nobody","everyone","everything","nearby","meanwhile","suddenly","finally",
        "slowly","quietly","only","even","both","neither","either","each","every","most","many","few","several","another","other","such","whatever",
        "please","thank","thanks","well","oh","ah","yes","no","not","never","always","already","again","though","although","because","since","until",
        "unless","whether","whoever","wherever","however","instead","together","alone","tonight","today","tomorrow","yesterday","first","second","third","last","next","three","four",
        "five","six","seven","eight","nine","ten","sir","madam","listen","look","come","go","wait","tell","show","give","take","let","stop","hold",
        "entonces","ahora","aqui","alli","luego","despues","antes","quizas","tal","detras","dentro","fuera","alguien","algo","nada","nadie","todos",
        "mientras","finalmente","lentamente","solo","tambien","nunca","siempre","aunque","porque","hasta","sin","hoy","manana","ayer","primero",
        "gracias","bueno","si","escucha","mira","ven","espera","dime","dame","alto","tres","cuatro","cinco","seis","siete","ocho","nueve","diez",
    };

    public static List<NameCandidate> Find(string? text)
    {
        var found = new List<NameCandidate>();
        if (string.IsNullOrEmpty(text)) return found;
        var words = TextNorm.Words(text);

        static bool IsCap(Word w) => w.Raw.Length > 0 && char.IsUpper(w.Raw[0]) && !(w.Raw.Length > 1 && w.Raw.All(c => !char.IsLetter(c) || char.IsUpper(c))) && w.Raw != "I";
        bool Adjacent(int a, int b)
        {
            if (words[b].SentenceStart) return false;
            int end = words[a].Index + words[a].Raw.Length;
            for (int k = end; k < words[b].Index; k++)
                if (!(char.IsWhiteSpace(text[k]) || text[k] == '\'' || text[k] == '’' || text[k] == 's')) return false;
            return true;
        }

        // Words that also occur capitalised mid-sentence are names wherever they appear.
        var midCaps = new HashSet<string>(StringComparer.Ordinal);
        foreach (var w in words) if (IsCap(w) && !w.SentenceStart) midCaps.Add(w.Folded);

        int i = 0;
        while (i < words.Count)
        {
            if (!IsCap(words[i])) { i++; continue; }
            int start = i, end = i;   // inclusive run
            while (true)
            {
                int next = end + 1;
                if (next < words.Count && IsCap(words[next]) && Adjacent(end, next)) { end = next; continue; }
                // particle bridge: "Vado de Sal", "Keeper of the Ford"
                int p = next;
                while (p < words.Count && p - next < 2 && Particles.Contains(words[p].Folded) && !IsCap(words[p]) && Adjacent(p - 1, p)) p++;
                if (p > next && p < words.Count && IsCap(words[p]) && Adjacent(p - 1, p)) { end = p; continue; }
                break;
            }
            i = end + 1;

            bool sentenceInitial = words[start].SentenceStart;
            if (sentenceInitial && end > start && (TextNorm.IsStopword(words[start].Folded) || Openers.Contains(words[start].Folded)))
            {
                start++;   // "The Tollhouse" → "Tollhouse"; "When Ostrava…" → "Ostrava"
                sentenceInitial = false;
            }
            if (end == start)
            {
                var w = words[start];
                if (TextNorm.IsStopword(w.Folded) || Openers.Contains(w.Folded)) continue;
                bool strong = !sentenceInitial || midCaps.Contains(w.Folded);
                if (!strong)
                {
                    int after = w.Index + w.Raw.Length;
                    bool possessive = after + 1 < text.Length && (text[after] == '\'' || text[after] == '’') && char.ToLowerInvariant(text[after + 1]) == 's';
                    bool apposition = after < text.Length && text[after] == ',';
                    bool verb = start + 1 < words.Count && !words[start + 1].SentenceStart && SpeechVerbs.Contains(words[start + 1].Folded);
                    strong = possessive || verb || (apposition && start + 1 < words.Count && TextNorm.IsStopword(words[start + 1].Folded) && !words[start + 1].SentenceStart);
                }
                found.Add(new NameCandidate { Phrase = w.Raw, Index = w.Index, Tokens = { w.Folded }, Strong = strong });
                continue;
            }
            var run = words.Skip(start).Take(end - start + 1).ToList();
            int from = run[0].Index;
            int to = run[^1].Index + run[^1].Raw.Length;
            found.Add(new NameCandidate { Phrase = text[from..to], Index = from, Tokens = run.Select(w => w.Folded).ToList(), Strong = true, OpensSentence = sentenceInitial });
        }
        return found;
    }

    public static bool IsParticle(string folded) => Particles.Contains(folded);
    public static bool IsSpeechVerb(string folded) => SpeechVerbs.Contains(folded);
}
