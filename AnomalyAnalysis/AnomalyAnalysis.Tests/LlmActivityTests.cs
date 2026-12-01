using AnomalyAnalysis.Activities;
using AnomalyAnalysis.Models;
using Dapr.AI.Conversation;
using Dapr.Workflow;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AnomalyAnalysis.Tests;

// The prompt-chaining activities pass the model's text on as it is: there is no JSON to parse.
// Each activity gets a valid answer and a malformed one (prose around the value, or the echoed
// prompt that conversation.echo returns in CI). Today both are passed on unchanged, apart from
// the Trim() in the classification and risk activities.
public class LlmActivityTests
{
    private static WorkflowActivityContext ActivityContext() => Substitute.For<WorkflowActivityContext>();

    [Fact]
    public async Task ProcessSensorData_ReturnsTheAnswerAndTheUsage()
    {
        var client = FakeConversation.Answering("wavelength: 21cm", new CompletionUsage(5, 50, 55));

        var result = await new ProcessSensorDataActivity(client).RunAsync(ActivityContext(), "raw");

        Assert.Equal("wavelength: 21cm", result.Value);
        Assert.Equal(new TokenUsage(50, 5, 55), result.Usage);
        await client.Received(1).ConverseAsync(
            Arg.Any<IReadOnlyList<ConversationInput>>(),
            Arg.Is<ConversationOptions>(o => o.ConversationComponentId == "conversation" && o.Temperature == 0.7),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessSensorData_WithAnEchoedPrompt_ReturnsItUnchanged()
    {
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        var result = await new ProcessSensorDataActivity(client).RunAsync(ActivityContext(), "raw");

        Assert.Equal(FakeConversation.EchoedPrompt, result.Value);
    }

    [Fact]
    public async Task Classify_ReturnsTheTrimmedClassification()
    {
        var client = FakeConversation.Answering("  WORMHOLE\n");

        var result = await new ClassifyAnomalyActivity(client).RunAsync(ActivityContext(), "data");

        Assert.Equal("WORMHOLE", result.Value);
    }

    [Fact]
    public async Task Classify_WithProseInsteadOfACategory_ReturnsTheProse()
    {
        var client = FakeConversation.Answering(" This looks like a wormhole. ");

        var result = await new ClassifyAnomalyActivity(client).RunAsync(ActivityContext(), "data");

        Assert.Equal("This looks like a wormhole.", result.Value);
    }

    [Fact]
    public async Task ScientificAnalysis_ReturnsTheAnswerUntrimmed()
    {
        var client = FakeConversation.Answering("**Formation:** collapsed star\n");

        var result = await new ScientificAnalysisActivity(client).RunAsync(
            ActivityContext(), new ScientificAnalysisInput("data", "WORMHOLE"));

        Assert.Equal("**Formation:** collapsed star\n", result.Value);
    }

    [Fact]
    public async Task ScientificAnalysis_WithAnEmptyAnswer_ReturnsAnEmptyString()
    {
        var client = FakeConversation.Answering("");

        var result = await new ScientificAnalysisActivity(client).RunAsync(
            ActivityContext(), new ScientificAnalysisInput("data", "WORMHOLE"));

        Assert.Equal("", result.Value);
    }

    [Fact]
    public async Task RiskAssessment_ReturnsTheTrimmedRiskLevel()
    {
        var client = FakeConversation.Answering("CRITICAL ");

        var result = await new RiskAssessmentActivity(client).RunAsync(
            ActivityContext(), new RiskAssessmentInput("WORMHOLE", "analysis"));

        Assert.Equal("CRITICAL", result.Value);
    }

    [Fact]
    public async Task RiskAssessment_WithProseAroundTheLevel_ReturnsTheProse()
    {
        // The workflow checks Contains("CRITICAL"), so prose that mentions it still alerts the bridge.
        var client = FakeConversation.Answering("The risk is CRITICAL because of radiation.");

        var result = await new RiskAssessmentActivity(client).RunAsync(
            ActivityContext(), new RiskAssessmentInput("WORMHOLE", "analysis"));

        Assert.Equal("The risk is CRITICAL because of radiation.", result.Value);
    }

    [Fact]
    public async Task GenerateRecommendation_ReturnsTheAnswer()
    {
        var client = FakeConversation.Answering("STUDY_FROM_DISTANCE: use long-range sensors");

        var result = await new GenerateRecommendationActivity(client).RunAsync(
            ActivityContext(), new GenerateRecommendationInput("WORMHOLE", "analysis", "LOW"));

        Assert.Equal("STUDY_FROM_DISTANCE: use long-range sensors", result.Value);
    }

    [Fact]
    public async Task GenerateRecommendation_WithAnEchoedPrompt_ReturnsItUnchanged()
    {
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        var result = await new GenerateRecommendationActivity(client).RunAsync(
            ActivityContext(), new GenerateRecommendationInput("WORMHOLE", "analysis", "LOW"));

        Assert.Equal(FakeConversation.EchoedPrompt, result.Value);
    }

    [Fact]
    public async Task AlertBridge_ReturnsTheAlertMessage()
    {
        var result = await new AlertBridgeActivity(NullLogger<AlertBridgeActivity>.Instance)
            .RunAsync(ActivityContext(), "A-42");

        Assert.Equal("Bridge alert sent for anomaly A-42", result);
    }

    [Fact]
    public void FormatToMarkDown_AppendsTheOutputRules()
    {
        Assert.Equal(
            "Classify it. The output type should be markdown. Do not include em-dashes or backticks. Limit the output to 25 words.",
            "  Classify it ".FormatToMarkDown(25));
    }
}
