using AnomalyAnalysis.Activities;
using AnomalyAnalysis.Models;
using AnomalyAnalysis.Workflows;
using Dapr.Workflow;
using NSubstitute;

namespace AnomalyAnalysis.Tests;

public class AnomalyAnalysisWorkflowTests
{
    private static readonly SpatialAnomaly Anomaly = new(
        "A-42", "raw readings", "Sector 001", DateTime.UnixEpoch, new Dictionary<string, double> { ["em"] = 1.5 });

    private static WorkflowContext ContextReturning(
        string processed = "processed data",
        string type = "WORMHOLE",
        string analysis = "analysis text",
        string risk = "MODERATE",
        string recommendation = "STUDY_FROM_DISTANCE")
    {
        var context = Substitute.For<WorkflowContext>();
        void Answer(string activity, string value, int tokens) =>
            context.CallActivityAsync<Metered<string>>(activity, Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
                .Returns(new Metered<string>(value, new TokenUsage(tokens, 1, tokens + 1)));
        Answer(nameof(ProcessSensorDataActivity), processed, 10);
        Answer(nameof(ClassifyAnomalyActivity), type, 20);
        Answer(nameof(ScientificAnalysisActivity), analysis, 30);
        Answer(nameof(RiskAssessmentActivity), risk, 40);
        Answer(nameof(GenerateRecommendationActivity), recommendation, 50);
        return context;
    }

    [Fact]
    public async Task ChainsTheFiveStagesAndPassesEachOutputToTheNextStage()
    {
        var context = ContextReturning();

        var result = await new AnomalyAnalysisWorkflow().RunAsync(context, Anomaly);

        var calls = WorkflowCalls.Activities(context);
        Assert.Equal(
            [
                nameof(ProcessSensorDataActivity), nameof(ClassifyAnomalyActivity), nameof(ScientificAnalysisActivity),
                nameof(RiskAssessmentActivity), nameof(GenerateRecommendationActivity)
            ],
            calls.Select(c => c.Name));
        Assert.Equal("raw readings", calls[0].Input);
        Assert.Equal("processed data", calls[1].Input);
        Assert.Equal(new ScientificAnalysisInput("processed data", "WORMHOLE"), calls[2].Input);
        Assert.Equal(new RiskAssessmentInput("WORMHOLE", "analysis text"), calls[3].Input);
        Assert.Equal(new GenerateRecommendationInput("WORMHOLE", "analysis text", "MODERATE"), calls[4].Input);

        Assert.Equal("A-42", result.AnomalyId);
        Assert.Equal("WORMHOLE", result.AnomalyType);
        Assert.Equal("analysis text", result.ScientificAnalysis);
        Assert.Equal("MODERATE", result.RiskLevel);
        Assert.Equal("STUDY_FROM_DISTANCE", result.TacticalRecommendation);
        Assert.Equal(5, result.Stages.Count);
        Assert.All(result.Stages, s => Assert.True(s.Success));

        var last = WorkflowCalls.CustomStatuses<AnalysisProgress>(context).Last();
        Assert.Equal(5, last.Stages.Count);
        Assert.Equal(new TokenUsage(150, 5, 155), last.Usage);
    }

    [Theory]
    [InlineData("CRITICAL")]
    [InlineData("Risk level: critical")]
    public async Task CriticalRisk_AlertsTheBridgeBeforeTheRecommendation(string risk)
    {
        var context = ContextReturning(risk: risk);

        await new AnomalyAnalysisWorkflow().RunAsync(context, Anomaly);

        var calls = WorkflowCalls.Activities(context);
        Assert.Equal(nameof(AlertBridgeActivity), calls[4].Name);
        Assert.Equal("A-42", calls[4].Input);
        Assert.Equal(nameof(GenerateRecommendationActivity), calls[5].Name);
    }

    [Fact]
    public async Task NonCriticalRisk_DoesNotAlertTheBridge()
    {
        var context = ContextReturning(risk: "HIGH");

        await new AnomalyAnalysisWorkflow().RunAsync(context, Anomaly);

        Assert.DoesNotContain(WorkflowCalls.Activities(context), c => c.Name == nameof(AlertBridgeActivity));
    }

    [Fact]
    public async Task EmptySensorProcessing_ReturnsAFailedResultWithoutCallingTheOtherStages()
    {
        var context = ContextReturning(processed: "");

        var result = await new AnomalyAnalysisWorkflow().RunAsync(context, Anomaly);

        Assert.Equal([nameof(ProcessSensorDataActivity)], WorkflowCalls.Activities(context).Select(c => c.Name));
        Assert.Equal("UNKNOWN", result.AnomalyType);
        Assert.Equal("Sensor data processing failed", result.ScientificAnalysis);
        Assert.Equal("UNKNOWN", result.RiskLevel);
        Assert.Equal("Analysis failed - manual review required", result.TacticalRecommendation);
        Assert.Single(result.Stages);
    }
}
