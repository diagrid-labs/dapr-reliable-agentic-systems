using Dapr.Workflow;
using NSubstitute;
using StarshipDiagnostics.Activities;
using StarshipDiagnostics.Activities.Scanners;
using StarshipDiagnostics.Activities.Voters;
using StarshipDiagnostics.Models;
using StarshipDiagnostics.Workflows;

namespace StarshipDiagnostics.Tests;

public class ParallelDiagnosticsWorkflowTests
{
    private static readonly Starship Ship = new("NCC-1701-D", "Enterprise", "Galaxy", 7, DateTime.UnixEpoch, new() { ["warp"] = 9 });

    private static readonly string[] Scanners =
    [
        nameof(HullIntegrityScanActivity), nameof(ReactorCoreScanActivity), nameof(NavigationScanActivity),
        nameof(LifeSupportScanActivity), nameof(WeaponsScanActivity)
    ];

    private static readonly string[] Voters =
        [nameof(SafetyVoterActivity), nameof(SeverityVoterActivity), nameof(RecommendationVoterActivity)];

    private static readonly DiagnosticReport Report = new("NCC-1701-D", DateTime.UnixEpoch, [], [], "OK", true, [], 0);

    private static WorkflowContext ContextScanning(Func<string, string> statusOf, Func<string, string>? voteOf = null)
    {
        var context = Substitute.For<WorkflowContext>();
        context.CallActivityAsync<Metered<ScanResult>>(Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(call =>
            {
                var activity = call.ArgAt<string>(0);
                return new Metered<ScanResult>(
                    new ScanResult(activity.Replace("ScanActivity", ""), statusOf(activity), 50, ["issue"], ["fix"], "analysis"),
                    new TokenUsage(10, 1, 11));
            });
        context.CallActivityAsync<Metered<KeyValuePair<string, string>>>(Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(call =>
            {
                var voter = call.ArgAt<string>(0).Replace("Activity", "");
                return new Metered<KeyValuePair<string, string>>(new(voter, voteOf!(voter)), new TokenUsage(5, 1, 6));
            });
        context.CallActivityAsync<DiagnosticReport>(nameof(AggregateResultsActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(Report);
        return context;
    }

    [Fact]
    public async Task NoCriticalFindings_RunsTheFiveScansInParallelAndAggregatesWithoutVoting()
    {
        var context = ContextScanning(_ => "OK");

        var result = await new ParallelDiagnosticsWorkflow().RunAsync(context, Ship);

        Assert.Same(Report, result);
        var calls = WorkflowCalls.Activities(context);
        Assert.Equal([.. Scanners, nameof(AggregateResultsActivity)], calls.Select(c => c.Name));
        Assert.All(calls.Take(5), c => Assert.Same(Ship, c.Input));

        var aggregate = (AggregateResultsInput)calls[5].Input!;
        Assert.Equal("NCC-1701-D", aggregate.ShipId);
        Assert.Equal(["HullIntegrity", "ReactorCore", "Navigation", "LifeSupport", "Weapons"], aggregate.ScanResults.Select(r => r.SubsystemName));
        Assert.Empty(aggregate.VoteResults);

        var statuses = WorkflowCalls.CustomStatuses<DiagnosticsProgress>(context);
        Assert.Equal(["Scanning", "Aggregating"], statuses.Select(s => s.Stage).Distinct());
        Assert.Equal(5, statuses[^1].Scans.Count);
        Assert.Equal(new TokenUsage(50, 5, 55), statuses[^1].Usage);
    }

    [Fact]
    public async Task CriticalFinding_AsksTheThreeVotersAndUsesTheMajority()
    {
        var context = ContextScanning(
            a => a == nameof(ReactorCoreScanActivity) ? "CRITICAL" : "WARNING",
            v => v == "SeverityVoter" ? "URGENT_REPAIR" : "IMMEDIATE_GROUNDING");

        await new ParallelDiagnosticsWorkflow().RunAsync(context, Ship);

        var calls = WorkflowCalls.Activities(context);
        Assert.Equal([.. Scanners, .. Voters, nameof(AggregateResultsActivity)], calls.Select(c => c.Name));
        Assert.All(calls.Skip(5).Take(3), c => Assert.Equal("ReactorCore", ((ScanResult)c.Input!).SubsystemName));

        var vote = Assert.Single(((AggregateResultsInput)calls[^1].Input!).VoteResults);
        Assert.Equal("ReactorCore", vote.Category);
        Assert.Equal("IMMEDIATE_GROUNDING", vote.Consensus);
        Assert.Equal(2.0 / 3, vote.AgreementLevel, 6);
        Assert.Equal(3, vote.Votes.Count);

        var statuses = WorkflowCalls.CustomStatuses<DiagnosticsProgress>(context);
        Assert.Equal(["Scanning", "Voting", "Aggregating"], statuses.Select(s => s.Stage).Distinct());
        Assert.Equal(new VoteProgress("ReactorCore", "IMMEDIATE_GROUNDING", 2.0 / 3), Assert.Single(statuses[^1].Votes));
        Assert.Equal(new TokenUsage(65, 8, 73), statuses[^1].Usage);
    }

    [Fact]
    public async Task TwoCriticalFindings_VoteOnEachOne()
    {
        var context = ContextScanning(
            a => a is nameof(HullIntegrityScanActivity) or nameof(WeaponsScanActivity) ? "CRITICAL" : "OK",
            _ => "SCHEDULED_MAINTENANCE");

        await new ParallelDiagnosticsWorkflow().RunAsync(context, Ship);

        var votes = ((AggregateResultsInput)WorkflowCalls.Activities(context)[^1].Input!).VoteResults;
        Assert.Equal(["HullIntegrity", "Weapons"], votes.Select(v => v.Category));
        Assert.All(votes, v => Assert.Equal(1.0, v.AgreementLevel));
    }
}
