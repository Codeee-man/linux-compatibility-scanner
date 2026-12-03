using System.Text.Json.Nodes;
using Json.Schema;

namespace LinuxCompatChecker.Tests;

public sealed class AppsDbSchemaTests
{
    private static readonly EvaluationOptions Options = new()
    {
        OutputFormat = OutputFormat.List,
        RequireFormatValidation = true,
    };

    private static JsonSchema LoadSchema() => JsonSchema.FromText(TestData.ReadSchema());

    private static EvaluationResults Evaluate(string json) => LoadSchema().Evaluate(JsonNode.Parse(json), Options);

    [Fact]
    public void Schema_declares_draft_2020_12()
    {
        var schema = JsonNode.Parse(TestData.ReadSchema())!;
        Assert.Equal("https://json-schema.org/draft/2020-12/schema", schema["$schema"]!.GetValue<string>());
    }

    [Fact]
    public void Repository_database_is_valid_against_schema()
    {
        var result = Evaluate(TestData.ReadAppsDb());

        var errors = (result.Details ?? [])
            .Where(d => d.Errors is not null)
            .SelectMany(d => d.Errors!.Select(err => $"{d.InstanceLocation}: {err.Value}"));
        Assert.True(result.IsValid, string.Join(Environment.NewLine, errors));
    }

    [Theory]
    [InlineData("""[{"id":"ok-id","name":"App","aliases":["App"],"status":"Full"}]""")]
    [InlineData("""[{"id":"ok-id","name":"App","aliases":["App"],"status":"None","publisher":"P","notes":"n","sourceUrl":"https://example.org/x"}]""")]
    public void Accepts_valid_entries(string json)
    {
        Assert.True(Evaluate(json).IsValid);
    }

    [Theory]
    [InlineData("unknown status", """[{"id":"ok-id","name":"App","aliases":["App"],"status":"Unknown"}]""")]
    [InlineData("lowercase status", """[{"id":"ok-id","name":"App","aliases":["App"],"status":"full"}]""")]
    [InlineData("non kebab id", """[{"id":"Not_Kebab","name":"App","aliases":["App"],"status":"Full"}]""")]
    [InlineData("trailing dash id", """[{"id":"app-","name":"App","aliases":["App"],"status":"Full"}]""")]
    [InlineData("empty aliases", """[{"id":"ok-id","name":"App","aliases":[],"status":"Full"}]""")]
    [InlineData("blank alias", """[{"id":"ok-id","name":"App","aliases":["  "],"status":"Full"}]""")]
    [InlineData("missing status", """[{"id":"ok-id","name":"App","aliases":["App"]}]""")]
    [InlineData("missing id", """[{"name":"App","aliases":["App"],"status":"Full"}]""")]
    [InlineData("invalid url", """[{"id":"ok-id","name":"App","aliases":["App"],"status":"Full","sourceUrl":"not a url"}]""")]
    [InlineData("non http url", """[{"id":"ok-id","name":"App","aliases":["App"],"status":"Full","sourceUrl":"file:///C:/Users/me/app"}]""")]
    [InlineData("unknown property", """[{"id":"ok-id","name":"App","aliases":["App"],"status":"Full","installPath":"C:\\Apps"}]""")]
    [InlineData("not an array", """{"id":"ok-id","name":"App","aliases":["App"],"status":"Full"}""")]
    public void Rejects_invalid_entries(string reason, string json)
    {
        Assert.False(Evaluate(json).IsValid, reason);
    }
}
