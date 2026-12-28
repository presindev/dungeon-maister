using System.Text;
using System.Text.Json;
using Dm.Core.Common;

namespace Dm.Core.Llm;

/// <summary>One try inside <see cref="StructuredRepair.CompleteStructuredAsync{T}"/>.</summary>
public sealed record StructuredAttempt(ModelResponse Response, IReadOnlyList<string> Problems);

public sealed record StructuredResult<T>
{
    public T? Value { get; init; }
    public bool Ok { get; init; }
    /// <summary>Every model call made, in order, with the problems found in each answer.</summary>
    public IReadOnlyList<StructuredAttempt> History { get; init; } = [];
    public ModelResponse? Final => History.Count > 0 ? History[^1].Response : null;
    public bool FromFallback => Final?.FromFallback ?? false;
    public int Repairs => Math.Max(0, History.Count - 1);
    /// <summary>The last attempt's problems when not Ok.</summary>
    public string? Error => Ok || History.Count == 0 ? null : string.Join("; ", History[^1].Problems);
}

public static class StructuredRepair
{
    /// <summary>
    /// Asks for JSON, deserialises it to <typeparamref name="T"/> (snake_case, see <see cref="Json"/>), runs
    /// the caller's semantic check, and on problems re-asks with the rejected answer and the problem list
    /// appended to the user packet — at most <paramref name="maxRepairs"/> times. The stable prefix is not
    /// touched, so repairs still hit the prompt cache. Availability failures (rate limit, timeout, ...) are
    /// not repairable and end the loop at once; a <see cref="ModelRouter"/> has already tried its fallbacks.
    /// </summary>
    public static async Task<StructuredResult<T>> CompleteStructuredAsync<T>(
        this IChatModel model,
        ModelRequest request,
        Func<T, IReadOnlyList<string>>? validate = null,
        int maxRepairs = 2,
        CancellationToken ct = default)
    {
        var history = new List<StructuredAttempt>();
        var current = request;

        for (var attempt = 0; ; attempt++)
        {
            var response = await model.CompleteAsync(current, ct).ConfigureAwait(false);

            if (!response.Ok && response.ErrorKind != ModelErrorKind.SchemaFailure)
            {
                history.Add(new StructuredAttempt(response, [$"{response.ErrorKind}: {response.Error}"]));
                return new StructuredResult<T> { History = history };
            }

            var problems = new List<string>();
            var value = default(T);
            if (!response.Ok) problems.Add(response.Error ?? "The answer did not match the schema.");
            else if (!TryGetJson(response, out var element)) problems.Add("No JSON object found in the answer.");
            else
            {
                try
                {
                    value = element.Deserialize<T>(Json.Options);
                    if (value is null) problems.Add("The JSON value was null.");
                    else if (validate is not null) problems.AddRange(validate(value));
                }
                catch (JsonException e)
                {
                    problems.Add($"Could not read the JSON as {typeof(T).Name}: {e.Message}");
                }
            }

            history.Add(new StructuredAttempt(response, problems));
            if (problems.Count == 0) return new StructuredResult<T> { Value = value, Ok = true, History = history };
            if (attempt >= maxRepairs) return new StructuredResult<T> { History = history };

            current = request with { User = request.User + RepairSuffix(response.Text, problems) };
        }
    }

    private static bool TryGetJson(ModelResponse response, out JsonElement element)
    {
        if (response.Structured is { } s) { element = s; return true; }
        return JsonExtractor.TryExtractObject(response.Text, out element);
    }

    /// <summary>The text appended to the original user packet for a repair call.</summary>
    public static string RepairSuffix(string previousAnswer, IReadOnlyList<string> problems)
    {
        const int maxAnswer = 6000;
        var sb = new StringBuilder();
        sb.Append("\n\n---\nYour previous answer was rejected by the game engine.\n");
        if (previousAnswer.Length > 0)
        {
            sb.Append("Previous answer:\n");
            sb.Append(previousAnswer.Length <= maxAnswer ? previousAnswer : previousAnswer[..maxAnswer] + "…");
            sb.Append('\n');
        }
        sb.Append("Problems:\n");
        foreach (var p in problems.Take(20)) sb.Append("- ").Append(p).Append('\n');
        sb.Append("Return the complete corrected JSON object. Change only what is needed to fix these problems.");
        return sb.ToString();
    }
}
