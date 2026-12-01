using System.Text.Json;
using Dapr.Workflow;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SpaceDebrisAgent.Activities.Agent;
using SpaceDebrisAgent.Activities.Tools;
using SpaceDebrisAgent.Models;
using SpaceDebrisAgent.Workflows;

namespace SpaceDebrisAgent.Tests;

public class SpaceDebrisCleanupWorkflowTests
{
    private static readonly MissionParameters Mission = new("M-1", OrbitalZone.LEO, 5, 100.0, 24, true);

    private static SpaceDebrisCleanupWorkflowInput Start(int step = 0) =>
        new(Mission with { StepNumber = step }, null, [], []);

    private static Dictionary<string, object> Args(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;

    private static WorkflowContext ContextDeciding(string action, Dictionary<string, object>? parameters = null, int step = 0)
    {
        var context = Substitute.For<WorkflowContext>();
        context.CurrentUtcDateTime.Returns(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        context.CallActivityAsync<Metered<AgentDecision>>(nameof(AgentReasoningActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<AgentDecision>(
                new AgentDecision(step, $"why {action}", action, parameters ?? [], "outcome", DateTime.UnixEpoch, "call_abc"),
                new TokenUsage(100, 10, 110)));
        return context;
    }

    [Fact]
    public async Task FirstStep_AsksTheAgentWithAFreshStateAndShowsItIsThinking()
    {
        var context = ContextDeciding("CHECK_FUEL");

        await new SpaceDebrisCleanupWorkflow().RunAsync(context, Start());

        var reasoning = (ReasoningInput)WorkflowCalls.Activities(context)[0].Input!;
        Assert.Equal(Mission, reasoning.Mission);
        Assert.Equal(MissionPhase.Planning, reasoning.CurrentState.CurrentPhase);
        Assert.Equal([0.0, 0.0, 0.0], reasoning.CurrentState.Position);
        Assert.Equal(100.0, reasoning.CurrentState.FuelRemaining);
        Assert.Empty(reasoning.PreviousDecisions);

        var first = WorkflowCalls.CustomStatuses<MissionProgress>(context)[0];
        Assert.Equal((1, 15, true), (first.Step, first.MaxSteps, first.Thinking));
    }

    [Fact]
    public async Task CompleteMission_GeneratesTheReportAndReturnsCompleted()
    {
        var context = ContextDeciding("COMPLETE_MISSION");
        context.CallActivityAsync<string>(nameof(GenerateReportActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns("=== MISSION COMPLETE ===");

        var result = await new SpaceDebrisCleanupWorkflow().RunAsync(context, Start());

        Assert.Equal([nameof(AgentReasoningActivity), nameof(GenerateReportActivity)], WorkflowCalls.Activities(context).Select(c => c.Name));
        Assert.True(result.Success);
        Assert.Equal(MissionOutcome.Completed, result.Outcome);
        Assert.Equal("=== MISSION COMPLETE ===", result.Summary);
        Assert.Equal(1, result.TotalSteps);
        Assert.Equal(0, result.FuelUsed);
        Assert.Equal("COMPLETE_MISSION", Assert.Single(result.Decisions).ChosenAction);
        context.DidNotReceive().ContinueAsNew(Arg.Any<object?>(), Arg.Any<bool>());
    }

    [Fact]
    public async Task Scan_RecordsTheToolCallWithTheLlmCallIdAndContinuesWithTheNextStep()
    {
        var parameters = Args("{}");
        var context = ContextDeciding("SCAN_DEBRIS_FIELD", parameters);
        var field = new DebrisField([], 0, "Low");
        context.CallActivityAsync<Metered<DebrisField>>(nameof(ScanDebrisFieldActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<DebrisField>(field, new TokenUsage(50, 5, 55)));

        var result = await new SpaceDebrisCleanupWorkflow().RunAsync(context, Start());

        Assert.Null(result);
        var next = WorkflowCalls.ContinuedAsNewWith<SpaceDebrisCleanupWorkflowInput>(context)!;
        Assert.Equal(1, next.MissionParameters.StepNumber);
        var toolCall = Assert.Single(next.ToolCalls);
        Assert.Equal(nameof(ScanDebrisFieldActivity), toolCall.ToolName);
        Assert.Same(field, toolCall.Result);
        Assert.True(toolCall.Success);
        Assert.Equal("call_abc", toolCall.Id);
        Assert.Equal(["Step 0: SCAN_DEBRIS_FIELD"], next.AgentState!.DecisionHistory);
        Assert.Equal(new TokenUsage(150, 15, 165), next.Usage);
    }

    [Fact]
    public async Task Move_PassesTheTrackedSpacecraftStateAndUpdatesPositionAndFuel()
    {
        var context = ContextDeciding("MOVE_TO_LOCATION", Args("""{"x":3,"y":4,"z":0}"""));
        context.CallActivityAsync<NavigationResult>(nameof(MoveToLocationActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new NavigationResult([3, 4, 0], 0.5, 50, true));

        await new SpaceDebrisCleanupWorkflow().RunAsync(context, Start());

        var moveInput = (Dictionary<string, object>)WorkflowCalls.Activities(context)[1].Input!;
        Assert.Equal([0.0, 0.0, 0.0], (double[])moveInput["position"]);
        Assert.Equal(100.0, moveInput["fuelRemaining"]);
        Assert.Equal(100.0, moveInput["fuelBudget"]);
        Assert.True(moveInput.ContainsKey("x"));

        var next = WorkflowCalls.ContinuedAsNewWith<SpaceDebrisCleanupWorkflowInput>(context)!;
        Assert.Equal([3.0, 4.0, 0.0], next.AgentState!.Position);
        Assert.Equal(99.5, next.AgentState.FuelRemaining);
    }

    [Fact]
    public async Task Capture_AddsTheDebrisAndUsesFuel_AndRunningOutOfFuelAbortsTheMission()
    {
        var context = ContextDeciding("CAPTURE_DEBRIS", Args("""{"debrisId":"D-1"}"""));
        context.CallActivityAsync<CaptureResult>(nameof(CaptureDebrisActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new CaptureResult("D-1", true, 100.0, "captured"));

        var result = await new SpaceDebrisCleanupWorkflow().RunAsync(context, Start());

        Assert.False(result.Success);
        Assert.Equal(MissionOutcome.AbortedFuelExhausted, result.Outcome);
        Assert.Equal(1, result.DebrisCaptured);
        Assert.Equal(100.0, result.FuelUsed);
        Assert.Equal("Mission aborted - fuel exhausted", result.Summary);
    }

    [Fact]
    public async Task FailingTool_IsRecordedAsAFailedToolCallAndTheMissionContinues()
    {
        var context = ContextDeciding("ANALYZE_DEBRIS", Args("""{"debrisId":"D-1"}"""));
        context.CallActivityAsync<DebrisAnalysis>(nameof(AnalyzeDebrisActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .ThrowsAsync(new InvalidOperationException("sensor offline"));

        await new SpaceDebrisCleanupWorkflow().RunAsync(context, Start());

        var toolCall = Assert.Single(WorkflowCalls.ContinuedAsNewWith<SpaceDebrisCleanupWorkflowInput>(context)!.ToolCalls);
        Assert.False(toolCall.Success);
        Assert.Equal("sensor offline", toolCall.ErrorMessage);
    }

    [Fact]
    public async Task UnknownAction_IsRecordedWithoutCallingATool()
    {
        var context = ContextDeciding("SELF_DESTRUCT");

        await new SpaceDebrisCleanupWorkflow().RunAsync(context, Start());

        Assert.Equal([nameof(AgentReasoningActivity)], WorkflowCalls.Activities(context).Select(c => c.Name));
        var toolCall = Assert.Single(WorkflowCalls.ContinuedAsNewWith<SpaceDebrisCleanupWorkflowInput>(context)!.ToolCalls);
        Assert.Equal(("UNKNOWN", false, "Unknown action: SELF_DESTRUCT"), (toolCall.ToolName, toolCall.Success, toolCall.ErrorMessage));
    }

    [Fact]
    public async Task LastAllowedStep_ReturnsMaxStepsReached()
    {
        var context = ContextDeciding("CHECK_FUEL", step: 14);

        var result = await new SpaceDebrisCleanupWorkflow().RunAsync(context, Start(step: 14));

        Assert.Equal(MissionOutcome.MaxStepsReached, result.Outcome);
        Assert.Equal(15, result.TotalSteps);
        Assert.Equal("Mission incomplete - maximum steps reached", result.Summary);
    }

    // The approval event: the workflow waits for the event the POST /mission/{instanceId}/approval
    // endpoint raises ("HumanApproval" with a HumanApproval body).
    [Fact]
    public async Task ApprovalRequest_StoresTheRequestWaitsForTheHumanApprovalEventAndContinuesWhenApproved()
    {
        var parameters = Args("""{"reason":"Large debris"}""");
        var context = ContextDeciding("REQUEST_HUMAN_APPROVAL", parameters);
        context.WaitForExternalEventAsync<HumanApproval>("HumanApproval", TimeSpan.FromMinutes(5))
            .Returns(new HumanApproval(true, "Go ahead"));

        var result = await new SpaceDebrisCleanupWorkflow().RunAsync(context, Start());

        Assert.Null(result);
        var calls = WorkflowCalls.Activities(context);
        Assert.Equal(nameof(RequestHumanApprovalActivity), calls[1].Name);
        Assert.Same(parameters, calls[1].Input);
        await context.Received(1).WaitForExternalEventAsync<HumanApproval>("HumanApproval", TimeSpan.FromMinutes(5));

        // While waiting, the status shows what the agent asked for, and it is cleared afterwards.
        var statuses = WorkflowCalls.CustomStatuses<MissionProgress>(context);
        var waiting = Assert.Single(statuses, s => s.AwaitingApproval is not null);
        Assert.Same(parameters, waiting.AwaitingApproval!.Request);
        Assert.Null(statuses[^1].AwaitingApproval);

        var toolCall = Assert.Single(WorkflowCalls.ContinuedAsNewWith<SpaceDebrisCleanupWorkflowInput>(context)!.ToolCalls);
        Assert.Equal("HUMAN_APPROVAL", toolCall.ToolName);
        var approval = (ApprovalResult)toolCall.Result;
        Assert.True(approval.Approved);
        Assert.Equal("Go ahead", approval.HumanResponse);
    }

    [Fact]
    public async Task ApprovalRequest_Disapproved_AbortsTheMission()
    {
        var context = ContextDeciding("REQUEST_HUMAN_APPROVAL", Args("""{"reason":"Large debris"}"""));
        context.WaitForExternalEventAsync<HumanApproval>("HumanApproval", Arg.Any<TimeSpan>())
            .Returns(new HumanApproval(false, "Too risky"));

        var result = await new SpaceDebrisCleanupWorkflow().RunAsync(context, Start());

        Assert.Equal(MissionOutcome.AbortedDisapproved, result.Outcome);
        Assert.Equal("Mission aborted - human disapproval received", result.Summary);
    }

    [Fact]
    public async Task ApprovalRequest_TimedOut_AbortsTheMission()
    {
        var context = ContextDeciding("REQUEST_HUMAN_APPROVAL", Args("""{"reason":"Large debris"}"""));
        context.WaitForExternalEventAsync<HumanApproval>("HumanApproval", Arg.Any<TimeSpan>())
            .ThrowsAsync(new TaskCanceledException());

        var result = await new SpaceDebrisCleanupWorkflow().RunAsync(context, Start());

        Assert.Equal(MissionOutcome.AbortedApprovalTimeout, result.Outcome);
        Assert.Equal("Mission aborted - approval timed out, no response within 5 minutes", result.Summary);
    }
}
