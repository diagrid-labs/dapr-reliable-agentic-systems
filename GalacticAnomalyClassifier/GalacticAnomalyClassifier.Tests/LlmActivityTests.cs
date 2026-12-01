using System.Text.Json;
using Dapr.AI.Conversation;
using Dapr.Workflow;
using GalacticAnomalyClassifier.Activities;
using GalacticAnomalyClassifier.Models;
using NSubstitute;

namespace GalacticAnomalyClassifier.Tests;

// Feeds each LLM-calling activity a canned model answer: a valid one, and a malformed one.
public class LlmActivityTests
{
    private static readonly SpaceAnomaly Anomaly = new(
        "GAL-7", "Gravitational lensing", "RA 10h", DateTime.UnixEpoch, new Dictionary<string, double> { ["mass"] = 3.2 });

    private static WorkflowActivityContext ActivityContext() => Substitute.For<WorkflowActivityContext>();

    // The specialists ask for the metrics as a JSON-encoded string inside the JSON answer.
    private static string SpecialistAnswer(string metricsField, string listField, string levelField) =>
        JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["analysis"] = "Detailed analysis",
            [metricsField] = """{"mass":"1.5e-35","radius":"12"}""",
            [listField] = new[] { "first", "second" },
            [levelField] = "HIGH"
        });

    [Fact]
    public async Task Classify_ParsesTypeConfidenceAndReasoning()
    {
        var client = FakeConversation.Answering(
            """{"type":"DARK MATTER CLUSTER","confidence":0.87,"reasoning":"Lensing without visible mass"}""",
            new CompletionUsage(4, 40, 44));

        var result = await new ClassifyAnomalyActivity(client).RunAsync(ActivityContext(), Anomaly);

        Assert.Equal(new AnomalyClassification("DARK MATTER CLUSTER", 0.87, "Lensing without visible mass"), result.Value);
        Assert.Equal(new TokenUsage(40, 4, 44), result.Usage);
        await client.Received(1).ConverseAsync(
            Arg.Any<IReadOnlyList<ConversationInput>>(),
            Arg.Is<ConversationOptions>(o => o.ConversationComponentId == "conversation" && o.ResponseFormat != null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Classify_WithAnEchoedPrompt_ThrowsJsonException()
    {
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        await Assert.ThrowsAnyAsync<JsonException>(() =>
            new ClassifyAnomalyActivity(client).RunAsync(ActivityContext(), Anomaly));
    }

    [Fact]
    public async Task TemporalRift_ParsesTheAnalysis()
    {
        var client = FakeConversation.Answering(SpecialistAnswer("quantumMetrics", "safetyProtocols", "timelineStability"));

        var result = (await new AnalyzeTemporalRiftActivity(client).RunAsync(ActivityContext(), Anomaly)).Value;

        Assert.Equal("Detailed analysis", result.Analysis);
        Assert.Equal("1.5e-35", result.QuantumMetrics["mass"].ToString());
        Assert.Equal(["first", "second"], result.SafetyProtocols);
        Assert.Equal("HIGH", result.TimelineStability);
    }

    [Fact]
    public async Task DarkMatter_ParsesTheAnalysis()
    {
        var client = FakeConversation.Answering(SpecialistAnswer("gravitationalData", "harvestingOpportunities", "collapseProbability"));

        var result = (await new AnalyzeDarkMatterActivity(client).RunAsync(ActivityContext(), Anomaly)).Value;

        Assert.Equal("Detailed analysis", result.Analysis);
        Assert.Equal(["mass", "radius"], result.GravitationalData.Keys);
        Assert.Equal(["first", "second"], result.HarvestingOpportunities);
        Assert.Equal("HIGH", result.CollapseProbability);
    }

    [Fact]
    public async Task AlienArtifact_ParsesTheAnalysis()
    {
        var client = FakeConversation.Answering(SpecialistAnswer("xenoarchaeologyData", "extractionProcedures", "hostilityIndicator"));

        var result = (await new AnalyzeAlienArtifactActivity(client).RunAsync(ActivityContext(), Anomaly)).Value;

        Assert.Equal("Detailed analysis", result.Analysis);
        Assert.Equal("12", result.XenoarchaeologyData["radius"].ToString());
        Assert.Equal(["first", "second"], result.ExtractionProcedures);
        Assert.Equal("HIGH", result.HostilityIndicators);
    }

    [Fact]
    public async Task StellarPhenomenon_ParsesTheAnalysis()
    {
        var client = FakeConversation.Answering(SpecialistAnswer("astrophysicsData", "observationProtocols", "radiationLevel"));

        var result = (await new AnalyzeStellarPhenomenonActivity(client).RunAsync(ActivityContext(), Anomaly)).Value;

        Assert.Equal("Detailed analysis", result.Analysis);
        Assert.Equal(2, result.AstrophysicsData.Count);
        Assert.Equal(["first", "second"], result.ObservationProtocols);
        Assert.Equal("HIGH", result.RadiationLevel);
    }

    [Fact]
    public async Task DimensionalTear_ParsesTheAnalysis()
    {
        var client = FakeConversation.Answering(SpecialistAnswer("multiverseMetrics", "containmentProcedures", "spacetimeTearSeverity"));

        var result = (await new AnalyzeDimensionalTearActivity(client).RunAsync(ActivityContext(), Anomaly)).Value;

        Assert.Equal("Detailed analysis", result.Analysis);
        Assert.Equal(2, result.MultiverseMetrics.Count);
        Assert.Equal(["first", "second"], result.ContainmentProcedures);
        Assert.Equal("HIGH", result.RealityStability);
    }

    [Fact]
    public async Task Specialist_WithTheMetricsAsAnObjectInsteadOfAString_ThrowsInvalidOperationException()
    {
        // The schema asks for a JSON-encoded string. A model that returns a nested object breaks GetString().
        var client = FakeConversation.Answering(
            """{"analysis":"a","gravitationalData":{"mass":1},"harvestingOpportunities":[],"collapseProbability":"LOW"}""");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AnalyzeDarkMatterActivity(client).RunAsync(ActivityContext(), Anomaly));
    }

    [Fact]
    public async Task Specialist_WithAMissingField_ThrowsKeyNotFoundException()
    {
        var client = FakeConversation.Answering("""{"analysis":"a"}""");

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            new AnalyzeTemporalRiftActivity(client).RunAsync(ActivityContext(), Anomaly));
    }

    [Fact]
    public async Task Specialist_WithAnEchoedPrompt_ThrowsJsonException()
    {
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        await Assert.ThrowsAnyAsync<JsonException>(() =>
            new AnalyzeStellarPhenomenonActivity(client).RunAsync(ActivityContext(), Anomaly));
    }

    [Fact]
    public async Task AlienArtifact_WithAnEchoedPrompt_ThrowsJsonException()
    {
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        await Assert.ThrowsAnyAsync<JsonException>(() =>
            new AnalyzeAlienArtifactActivity(client).RunAsync(ActivityContext(), Anomaly));
    }

    [Fact]
    public async Task DimensionalTear_WithAMissingField_ThrowsKeyNotFoundException()
    {
        var client = FakeConversation.Answering("""{"analysis":"a"}""");

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            new AnalyzeDimensionalTearActivity(client).RunAsync(ActivityContext(), Anomaly));
    }
}
