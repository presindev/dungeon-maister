using System.Text.Json;
using Dm.Core.Llm;

namespace Dm.Core.Tests.Llm;

public class JsonExtractorTests
{
    [Theory]
    [InlineData("{\"a\":1}")]
    [InlineData("Sure! Here is the plan:\n```json\n{\"a\":1}\n```\nHope it helps.")]
    [InlineData("```\n{\"a\":1}\n```")]
    [InlineData("<think>{not json}</think> {\"a\":1} trailing {\"b\":2}")]
    public void Finds_first_json_object(string text)
    {
        Assert.True(JsonExtractor.TryExtractObject(text, out var e));
        Assert.Equal(1, e.GetProperty("a").GetInt32());
    }

    [Fact]
    public void Braces_and_quotes_inside_strings_do_not_confuse_it()
    {
        var text = "note {\"say\":\"he said \\\"}{\\\" and left\",\"n\":{\"deep\":[1,2,{\"x\":\"]\"}]}} end";
        Assert.True(JsonExtractor.TryExtractObject(text, out var e));
        Assert.Equal("he said \"}{\" and left", e.GetProperty("say").GetString());
        Assert.Equal("]", e.GetProperty("n").GetProperty("deep")[2].GetProperty("x").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("no json here")]
    [InlineData("{\"a\": 1")]            // truncated
    [InlineData("{\"a\": \"unterminated}")]
    public void Returns_false_when_there_is_no_complete_object(string? text) =>
        Assert.False(JsonExtractor.TryExtractObject(text, out _));

    [Fact]
    public void Extracts_arrays_separately()
    {
        Assert.True(JsonExtractor.TryExtractArray("list: [1, {\"a\": 2}] done", out var e));
        Assert.Equal(2, e.GetArrayLength());
    }

    [Fact]
    public void Partial_json_exposes_a_growing_string_field()
    {
        const string full = "{\"mood\":\"tense\",\"narration\":\"Rain drums \\\"hard\\\" on the roof.\\nYou wait.\",\"checks\":[]}";
        Assert.Null(PartialJson.ReadStringField("{\"mood\":\"ten", "narration"));
        Assert.Null(PartialJson.ReadStringField("{\"mood\":\"tense\",\"narr", "narration"));
        Assert.Equal("", PartialJson.ReadStringField("{\"mood\":\"tense\",\"narration\":", "narration"));
        Assert.Equal("Rain dr", PartialJson.ReadStringField("{\"mood\":\"tense\",\"narration\":\"Rain dr", "narration"));
        Assert.Equal("Rain drums \"hard", PartialJson.ReadStringField("{\"mood\":\"tense\",\"narration\":\"Rain drums \\\"hard\\", "narration"));
        Assert.Equal("Rain drums \"hard\" on the roof.\nYou wait.", PartialJson.ReadStringField(full, "narration"));
    }

    [Fact]
    public void Partial_json_ignores_nested_properties_with_the_same_name()
    {
        Assert.Null(PartialJson.ReadStringField("{\"inner\":{\"narration\":\"no\"},\"other\":\"x", "narration"));
        Assert.Equal("yes", PartialJson.ReadStringField("{\"inner\":{\"narration\":\"no\"},\"narration\":\"yes", "narration"));
    }
}

public class JsonSchemaValidatorTests
{
    private const string Schema = """
    {
      "type": "object", "additionalProperties": false, "required": ["narration", "checks", "mood"],
      "properties": {
        "narration": { "type": "string", "minLength": 3, "maxLength": 40 },
        "mood": { "type": "string", "enum": ["tense", "calm"] },
        "checks": { "type": "array", "minItems": 0, "maxItems": 2, "items": {
          "type": "object", "additionalProperties": false, "required": ["skill", "dc"],
          "properties": {
            "skill": { "type": "string" },
            "dc": { "type": "integer", "minimum": 5, "maximum": 30 },
            "weight": { "type": "number" },
            "note": { "type": ["string", "null"] },
            "secret": { "type": "boolean" }
          } } }
      }
    }
    """;

    private static IReadOnlyList<string> Check(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return JsonSchemaValidator.Validate(doc.RootElement, Schema);
    }

    [Fact]
    public void Valid_instance_has_no_problems() =>
        Assert.Empty(Check("""{"narration":"Rain.","mood":"calm","checks":[{"skill":"Stealth","dc":15,"weight":0.5,"note":null,"secret":true}]}"""));

    [Fact]
    public void Integer_accepts_whole_numbers_written_as_floats() =>
        Assert.Empty(Check("""{"narration":"Rain.","mood":"calm","checks":[{"skill":"Stealth","dc":15.0}]}"""));

    [Theory]
    [InlineData("""{"mood":"calm","checks":[]}""", "$: missing required property \"narration\"")]
    [InlineData("""{"narration":"Rain.","mood":"angry","checks":[]}""", "$.mood: \"angry\" is not one of")]
    [InlineData("""{"narration":"Rain.","mood":"calm","checks":[],"extra":1}""", "$.extra: unexpected property")]
    [InlineData("""{"narration":7,"mood":"calm","checks":[]}""", "$.narration: expected string, got integer")]
    [InlineData("""{"narration":"Rain.","mood":"calm","checks":{}}""", "$.checks: expected array, got object")]
    [InlineData("""{"narration":"Rain.","mood":"calm","checks":[{"skill":"a","dc":4}]}""", "$.checks[0].dc: 4 is less than minimum 5")]
    [InlineData("""{"narration":"Rain.","mood":"calm","checks":[{"skill":"a","dc":31}]}""", "$.checks[0].dc: 31 is greater than maximum 30")]
    [InlineData("""{"narration":"Rain.","mood":"calm","checks":[{"skill":"a","dc":15.5}]}""", "$.checks[0].dc: expected integer, got number")]
    [InlineData("""{"narration":"Rain.","mood":"calm","checks":[{"skill":"a","dc":"15"}]}""", "$.checks[0].dc: expected integer, got string")]
    [InlineData("""{"narration":"Rain.","mood":"calm","checks":[{"skill":"a","dc":10,"secret":"yes"}]}""", "$.checks[0].secret: expected boolean, got string")]
    [InlineData("""{"narration":"Rain.","mood":"calm","checks":[{"skill":"a","dc":10,"note":3}]}""", "$.checks[0].note: expected string or null, got integer")]
    [InlineData("""{"narration":"Rain.","mood":"calm","checks":[{"dc":10}]}""", "$.checks[0]: missing required property \"skill\"")]
    [InlineData("""{"narration":"Rain.","mood":"calm","checks":[{"skill":"a","dc":10},{"skill":"a","dc":10},{"skill":"a","dc":10}]}""", "$.checks: allows at most 2 items, has 3")]
    [InlineData("""{"narration":"Hi","mood":"calm","checks":[]}""", "$.narration: string shorter than 3")]
    [InlineData("""{"narration":"0123456789012345678901234567890123456789x","mood":"calm","checks":[]}""", "$.narration: string longer than 40")]
    public void Reports_each_kind_of_problem_with_its_path(string json, string expected)
    {
        var problems = Check(json);
        Assert.Single(problems);
        Assert.StartsWith(expected, problems[0]);
    }

    [Fact]
    public void Reports_all_problems_not_just_the_first() =>
        Assert.Equal(3, Check("""{"narration":"Rain.","mood":"angry","checks":[{"skill":1,"dc":99}]}""").Count);

    [Fact]
    public void Additional_properties_schema_and_const_are_enforced()
    {
        const string schema = """{"type":"object","properties":{"kind":{"const":"plan"}},"additionalProperties":{"type":"integer"}}""";
        using var ok = JsonDocument.Parse("""{"kind":"plan","a":1}""");
        using var bad = JsonDocument.Parse("""{"kind":"other","a":"x"}""");
        Assert.Empty(JsonSchemaValidator.Validate(ok.RootElement, schema));
        Assert.Equal(2, JsonSchemaValidator.Validate(bad.RootElement, schema).Count);
    }

    [Fact]
    public void Unsupported_keywords_are_listed_rather_than_silently_ignored()
    {
        var found = JsonSchemaValidator.UnsupportedKeywords("""{"type":"object","properties":{"a":{"type":"string","pattern":"^x"},"b":{"oneOf":[]}},"description":"fine"}""");
        Assert.Equal(["$.a: pattern", "$.b: oneOf"], found);
    }
}
