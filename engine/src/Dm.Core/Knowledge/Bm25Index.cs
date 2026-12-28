namespace Dm.Core.Knowledge;

public readonly record struct Bm25Hit(string Id, double Score);

/// <summary>
/// Okapi BM25 over a small in-memory corpus. Documents are added as pre-tokenised term lists; ties are broken by
/// document id so results are deterministic.
/// </summary>
public sealed class Bm25Index
{
    private readonly double _k1;
    private readonly double _b;
    private readonly List<string> _ids = [];
    private readonly List<int> _lengths = [];
    private readonly Dictionary<string, List<(int Doc, int Tf)>> _postings = new(StringComparer.Ordinal);
    private long _totalLength;

    public Bm25Index(double k1 = 1.2, double b = 0.75)
    {
        _k1 = k1;
        _b = b;
    }

    public int Count => _ids.Count;

    public bool ContainsTerm(string term) => _postings.ContainsKey(term);

    public void Add(string id, IReadOnlyList<string> tokens)
    {
        var doc = _ids.Count;
        _ids.Add(id);
        _lengths.Add(tokens.Count);
        _totalLength += tokens.Count;
        var tf = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var t in tokens) tf[t] = tf.GetValueOrDefault(t) + 1;
        foreach (var (term, n) in tf)
        {
            if (!_postings.TryGetValue(term, out var list)) _postings[term] = list = [];
            list.Add((doc, n));
        }
    }

    /// <summary>Inverse document frequency of a term (0 when the term is unknown).</summary>
    public double Idf(string term)
    {
        if (!_postings.TryGetValue(term, out var list)) return 0;
        return Math.Log(1 + (_ids.Count - list.Count + 0.5) / (list.Count + 0.5));
    }

    /// <summary>The best <paramref name="k"/> documents for the query terms (duplicates in the query are ignored).</summary>
    public IReadOnlyList<Bm25Hit> Search(IEnumerable<string> queryTokens, int k)
    {
        if (_ids.Count == 0 || k <= 0) return [];
        var avg = Math.Max(1.0, (double)_totalLength / _ids.Count);
        var scores = new Dictionary<int, double>();
        foreach (var term in queryTokens.Distinct(StringComparer.Ordinal))
        {
            if (!_postings.TryGetValue(term, out var list)) continue;
            var idf = Idf(term);
            foreach (var (doc, tf) in list)
            {
                var norm = tf * (_k1 + 1) / (tf + _k1 * (1 - _b + _b * _lengths[doc] / avg));
                scores[doc] = scores.GetValueOrDefault(doc) + idf * norm;
            }
        }
        return scores
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => _ids[kv.Key], StringComparer.Ordinal)
            .Take(k)
            .Select(kv => new Bm25Hit(_ids[kv.Key], kv.Value))
            .ToList();
    }
}
