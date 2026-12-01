using Dapr.Workflow;
using GalacticAnomalyClassifier.Activities;
using GalacticAnomalyClassifier.Models;
using GalacticAnomalyClassifier.Workflows;
using NSubstitute;

namespace GalacticAnomalyClassifier.Tests;

public class AnomalyRoutingWorkflowTests
{
    private static readonly SpaceAnomaly Anomaly = new(
        "GAL-7", "Gravitational lensing", "RA 10h", DateTime.UnixEpoch, new Dictionary<string, double> { ["mass"] = 3.2 });

    private static readonly Dictionary<string, object> Metrics = new() { ["k"] = "v" };

    private static WorkflowContext ContextClassifyingAs(string type)
    {
        var context = Substitute.For<WorkflowContext>();
        context.CallActivityAsync<Metered<AnomalyClassification>>(
                nameof(ClassifyAnomalyActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<AnomalyClassification>(new AnomalyClassification(type, 0.9, "why"), new TokenUsage(10, 2, 12)));

        var usage = new TokenUsage(30, 3, 33);
        context.CallActivityAsync<Metered<TemporalAnalysis>>(nameof(AnalyzeTemporalRiftActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<TemporalAnalysis>(new TemporalAnalysis("temporal", Metrics, ["p1"], "LOW"), usage));
        context.CallActivityAsync<Metered<DarkMatterAnalysis>>(nameof(AnalyzeDarkMatterActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<DarkMatterAnalysis>(new DarkMatterAnalysis("dark", Metrics, ["p2"], "MEDIUM"), usage));
        context.CallActivityAsync<Metered<ArtifactAnalysis>>(nameof(AnalyzeAlienArtifactActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<ArtifactAnalysis>(new ArtifactAnalysis("artifact", Metrics, ["p3"], "SAFE"), usage));
        context.CallActivityAsync<Metered<StellarAnalysis>>(nameof(AnalyzeStellarPhenomenonActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<StellarAnalysis>(new StellarAnalysis("stellar", Metrics, ["p4"], "HIGH"), usage));
        context.CallActivityAsync<Metered<DimensionalAnalysis>>(nameof(AnalyzeDimensionalTearActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<DimensionalAnalysis>(new DimensionalAnalysis("dimensional", Metrics, ["p5"], "CRITICAL"), usage));
        return context;
    }

    [Theory]
    [InlineData("TEMPORAL RIFT", AnomalyType.TemporalRift, nameof(AnalyzeTemporalRiftActivity), "temporal", "p1", "LOW")]
    [InlineData("time distortion", AnomalyType.TemporalRift, nameof(AnalyzeTemporalRiftActivity), "temporal", "p1", "LOW")]
    [InlineData("DARK MATTER CLUSTER", AnomalyType.DarkMatterCluster, nameof(AnalyzeDarkMatterActivity), "dark", "p2", "MEDIUM")]
    [InlineData("ALIEN ARTIFACT", AnomalyType.AlienArtifact, nameof(AnalyzeAlienArtifactActivity), "artifact", "p3", "SAFE")]
    [InlineData("STELLAR PHENOMENON", AnomalyType.StellarPhenomenon, nameof(AnalyzeStellarPhenomenonActivity), "stellar", "p4", "HIGH")]
    [InlineData("DIMENSIONAL TEAR", AnomalyType.DimensionalTear, nameof(AnalyzeDimensionalTearActivity), "dimensional", "p5", "CRITICAL")]
    public async Task RoutesTheClassificationToTheSpecialist(
        string classified, AnomalyType expectedType, string expectedActivity, string analysis, string recommendation, string threat)
    {
        var context = ContextClassifyingAs(classified);

        var result = await new AnomalyRoutingWorkflow().RunAsync(context, Anomaly);

        var calls = WorkflowCalls.Activities(context);
        Assert.Equal([nameof(ClassifyAnomalyActivity), expectedActivity], calls.Select(c => c.Name));
        Assert.All(calls, c => Assert.Same(Anomaly, c.Input));

        Assert.Equal("GAL-7", result.AnomalyId);
        Assert.Equal(expectedType, result.Type);
        Assert.Equal(classified, result.Classification);
        Assert.Equal(analysis, result.SpecializedAnalysis);
        Assert.Same(Metrics, result.Metrics);
        Assert.Equal([recommendation], result.Recommendations);
        Assert.Equal(threat, result.ThreatLevel);

        var statuses = WorkflowCalls.CustomStatuses<RoutingProgress>(context);
        Assert.Equal(new RoutingProgress("Classifying", null, null, TokenUsage.Zero), statuses[0]);
        Assert.Equal(new RoutingProgress("Analyzing", expectedType.ToString(), 0.9, new TokenUsage(40, 5, 45)), statuses[^1]);
    }

    [Fact]
    public async Task UnknownClassification_ReturnsTheDefaultAdviceWithoutASpecialist()
    {
        var context = ContextClassifyingAs("NEBULA");

        var result = await new AnomalyRoutingWorkflow().RunAsync(context, Anomaly);

        Assert.Equal([nameof(ClassifyAnomalyActivity)], WorkflowCalls.Activities(context).Select(c => c.Name));
        Assert.Equal(AnomalyType.Unknown, result.Type);
        Assert.Equal("Unknown anomaly type - general observation recommended", result.SpecializedAnalysis);
        Assert.Empty(result.Metrics);
        Assert.Equal(["Maintain safe distance", "Continue monitoring"], result.Recommendations);
        Assert.Equal("UNKNOWN", result.ThreatLevel);
    }
}
