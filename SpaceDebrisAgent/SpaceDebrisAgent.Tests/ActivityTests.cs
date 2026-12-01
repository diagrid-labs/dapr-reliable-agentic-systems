using System.Text.Json;
using Dapr.AI.Conversation;
using Dapr.AI.Conversation.ConversationRoles;
using Dapr.Client;
using Dapr.Workflow;
using NSubstitute;
using SpaceDebrisAgent.Activities.Agent;
using SpaceDebrisAgent.Activities.Tools;
using SpaceDebrisAgent.Models;

namespace SpaceDebrisAgent.Tests;

// The LLM-calling activities get a valid canned answer and a malformed one. The other tools are
// plain code and are checked directly.
public class ActivityTests
{
    private static readonly MissionParameters Mission = new("M-1", OrbitalZone.LEO, 5, 100.0, 24, true);

    private static readonly AgentState State = new(
        MissionPhase.Planning, [0, 0, 0], 80.0, ["D-0"], ["Step 0: SCAN_DEBRIS_FIELD"], 1, []);

    private static WorkflowActivityContext ActivityContext() => Substitute.For<WorkflowActivityContext>();

    private static Dictionary<string, object> Args(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;

    [Fact]
    public async Task AgentReasoning_TurnsTheToolCallIntoADecision()
    {
        var message = new ResultMessage("")
        {
            ToolCalls =
            [
                new CalledToolFunction("CAPTURE_DEBRIS",
                    """{"debrisId":"D-7","reasoning":"Closest object","expectedOutcome":"One less piece"}""") { Id = "call_7" }
            ]
        };
        var client = FakeConversation.Answering(message, new CompletionUsage(9, 90, 99));

        var result = await new AgentReasoningActivity(client).RunAsync(
            ActivityContext(), new ReasoningInput(Mission, State, [], []));

        var decision = result.Value;
        Assert.Equal(1, decision.StepNumber);
        Assert.Equal("CAPTURE_DEBRIS", decision.ChosenAction);
        Assert.Equal("Closest object", decision.Reasoning);
        Assert.Equal("One less piece", decision.ExpectedOutcome);
        Assert.Equal("call_7", decision.ToolCallId);
        // reasoning and expectedOutcome are taken out, the rest are the tool's parameters.
        Assert.Equal(["debrisId"], decision.ActionParameters.Keys);
        Assert.Equal("D-7", decision.ActionParameters["debrisId"].ToString());
        Assert.Equal(new TokenUsage(90, 9, 99), result.Usage);

        await client.Received(1).ConverseAsync(
            Arg.Any<IReadOnlyList<ConversationInput>>(),
            Arg.Is<ConversationOptions>(o => o.ConversationComponentId == "conversation" && o.Tools.Count == 7),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AgentReasoning_SendsThePreviousToolCallsBackWithTheirResults()
    {
        IReadOnlyList<ConversationInput>? sent = null;
        var message = new ResultMessage("") { ToolCalls = [new CalledToolFunction("CHECK_FUEL", "{}") { Id = "call_2" }] };
        var client = FakeConversation.Answering(message);
        client.ConverseAsync(Arg.Do<IReadOnlyList<ConversationInput>>(i => sent = i), Arg.Any<ConversationOptions>(), Arg.Any<CancellationToken>());
        var previous = new AgentDecision(0, "look around", "SCAN_DEBRIS_FIELD", [], "a field", DateTime.UnixEpoch, "call_1");
        var toolCall = new ToolCall("ScanDebrisFieldActivity", [], new { found = 3 }, true, null, "call_1");

        await new AgentReasoningActivity(client).RunAsync(ActivityContext(), new ReasoningInput(Mission, State, [previous], [toolCall]));

        var messages = Assert.Single(sent!).Messages;
        Assert.Equal(4, messages.Count); // system, assistant tool call, tool result, user
        var tool = Assert.IsType<ToolMessage>(messages[2]);
        Assert.Equal("call_1", tool.Id);
        Assert.Equal("""{"found":3}""", tool.Content.Single().Text);
    }

    [Fact]
    public async Task AgentReasoning_WithATextAnswerInsteadOfAToolCall_ThrowsSoTheRetryPolicyAsksAgain()
    {
        // conversation.echo in CI answers with the prompt text and never calls a tool.
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AgentReasoningActivity(client).RunAsync(ActivityContext(), new ReasoningInput(Mission, State, [], [])));
        Assert.Equal("The LLM did not call a tool.", ex.Message);
    }

    [Fact]
    public async Task ScanDebrisField_ParsesTheCamelCaseDebrisField()
    {
        var client = FakeConversation.Answering(
            """
            {"debris":[{"id":"D-1","mass":120.5,"type":"RocketStage","position":[1,2,3],"velocity":[0.1,0,0],
                        "threatLevel":"High","isFragmented":false}],
             "totalMass":120.5,"riskLevel":"Medium"}
            """);

        var field = (await new ScanDebrisFieldActivity(client).RunAsync(ActivityContext(), [])).Value;

        var debris = Assert.Single(field.Debris);
        Assert.Equal("D-1", debris.Id);
        Assert.Equal(DebrisType.RocketStage, debris.Type);
        Assert.Equal(ThreatLevel.High, debris.ThreatLevel);
        Assert.Equal([1.0, 2.0, 3.0], debris.Position);
        Assert.Equal(120.5, field.TotalMass);
        Assert.Equal("Medium", field.RiskLevel);
    }

    [Fact]
    public async Task ScanDebrisField_WithAnUnknownDebrisType_ThrowsJsonException()
    {
        var client = FakeConversation.Answering(
            """{"debris":[{"id":"D-1","mass":1,"type":"Asteroid","position":[0,0,0],"velocity":[0,0,0],"threatLevel":"Low","isFragmented":false}],"totalMass":1,"riskLevel":"Low"}""");

        await Assert.ThrowsAnyAsync<JsonException>(() => new ScanDebrisFieldActivity(client).RunAsync(ActivityContext(), []));
    }

    [Fact]
    public async Task ScanDebrisField_WithAnEchoedPrompt_ThrowsJsonException()
    {
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        await Assert.ThrowsAnyAsync<JsonException>(() => new ScanDebrisFieldActivity(client).RunAsync(ActivityContext(), []));
    }

    [Fact]
    public async Task MoveToLocation_UsesFuelForTheStraightLineDistance()
    {
        var result = await new MoveToLocationActivity().RunAsync(
            ActivityContext(), Args("""{"x":3,"y":4,"z":0,"position":[0,0,0],"fuelRemaining":10}"""));

        Assert.True(result.Success);
        Assert.Equal([3.0, 4.0, 0.0], result.NewPosition);
        Assert.Equal(0.5, result.FuelUsed, 6);
        Assert.Equal(50, result.TimeSeconds);
        Assert.Equal("Moved 5.0 km", result.Message);
    }

    [Fact]
    public async Task MoveToLocation_RefusesAMoveThatNeedsMoreFuelThanIsLeft()
    {
        var result = await new MoveToLocationActivity().RunAsync(
            ActivityContext(), Args("""{"x":300,"y":400,"z":0,"position":[0,0,0],"fuelRemaining":10}"""));

        Assert.False(result.Success);
        Assert.Equal([0.0, 0.0, 0.0], result.NewPosition);
        Assert.Equal(0, result.FuelUsed);
        Assert.Equal("Move refused - needs 50.0 kg fuel for 500.0 km, only 10.0 kg remaining", result.Message);
    }

    [Theory]
    [InlineData(90, "Fuel levels normal")]
    [InlineData(30, "WARNING - Plan return trajectory soon")]
    [InlineData(10, "CRITICAL - Return to base immediately")]
    public async Task CheckFuel_WarnsBasedOnThePercentageLeft(double fuel, string warning)
    {
        var result = await new CheckFuelActivity().RunAsync(
            ActivityContext(), Args($$"""{"fuelRemaining":{{fuel}},"fuelBudget":100}"""));

        Assert.Equal(fuel, result.CurrentFuel);
        Assert.Equal(fuel, result.PercentRemaining);
        Assert.Equal(fuel * 10, result.EstimatedRange);
        Assert.Equal(warning, result.Warning);
    }

    [Fact]
    public async Task RequestHumanApproval_StoresTheRequestForTheOperator()
    {
        var daprClient = Substitute.For<DaprClient>();
        var context = ActivityContext();
        context.InstanceId.Returns("CLEAN-M-1");

        await new RequestHumanApprovalActivity(daprClient).RunAsync(context, Args("""{"reason":"Large debris"}"""));

        await daprClient.Received(1).SaveStateAsync(
            "statestore", "approval-request-CLEAN-M-1", Arg.Any<object>(),
            Arg.Any<StateOptions?>(), Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateReport_SummarizesTheMission()
    {
        var decisions = new List<AgentDecision>
        {
            new(0, "look around", "SCAN_DEBRIS_FIELD", [], "a field", DateTime.UnixEpoch)
        };

        var report = await new GenerateReportActivity().RunAsync(ActivityContext(), new GenerateReportInput(State, decisions, []));

        Assert.Contains("=== MISSION COMPLETE ===", report);
        Assert.Contains("Debris Captured: 1", report);
        Assert.Contains("Fuel Remaining: 80.00 kg", report);
        Assert.Contains("  - D-0", report);
        Assert.Contains("  Step 0: SCAN_DEBRIS_FIELD", report);
    }
}
