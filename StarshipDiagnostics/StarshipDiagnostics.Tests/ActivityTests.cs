using System.Text.Json;
using Dapr.AI.Conversation;
using Dapr.Workflow;
using NSubstitute;
using StarshipDiagnostics.Activities;
using StarshipDiagnostics.Activities.Scanners;
using StarshipDiagnostics.Activities.Voters;
using StarshipDiagnostics.Models;

namespace StarshipDiagnostics.Tests;

// The scanners parse a JSON answer and the voters pass the trimmed text on. Each gets a valid
// canned answer and a malformed one. AggregateResultsActivity is plain code.
public class ActivityTests
{
    private static readonly Starship Ship = new("NCC-1701-D", "Enterprise", "Galaxy", 7, DateTime.UnixEpoch, new() { ["warp"] = 9 });

    private static readonly ScanResult Critical = new("Reactor Core", "CRITICAL", 12, ["breach"], ["eject core"], "bad");

    private static WorkflowActivityContext ActivityContext() => Substitute.For<WorkflowActivityContext>();

    private const string ScanAnswer =
        """{"status":"WARNING","healthPercentage":72.5,"issues":["scorching"],"recommendations":["repair plating"],"detailedAnalysis":"Minor damage"}""";

    public static TheoryData<string, string> ScannerSubsystems => new()
    {
        { nameof(HullIntegrityScanActivity), "Hull Integrity" },
        { nameof(ReactorCoreScanActivity), "Reactor Core" },
        { nameof(NavigationScanActivity), "Navigation Systems" },
        { nameof(LifeSupportScanActivity), "Life Support" },
        { nameof(WeaponsScanActivity), "Tactical Systems" }
    };

    private static Task<Metered<ScanResult>> Scan(string scanner, DaprConversationClient client) => scanner switch
    {
        nameof(HullIntegrityScanActivity) => new HullIntegrityScanActivity(client).RunAsync(ActivityContext(), Ship),
        nameof(ReactorCoreScanActivity) => new ReactorCoreScanActivity(client).RunAsync(ActivityContext(), Ship),
        nameof(NavigationScanActivity) => new NavigationScanActivity(client).RunAsync(ActivityContext(), Ship),
        nameof(LifeSupportScanActivity) => new LifeSupportScanActivity(client).RunAsync(ActivityContext(), Ship),
        _ => new WeaponsScanActivity(client).RunAsync(ActivityContext(), Ship)
    };

    [Theory]
    [MemberData(nameof(ScannerSubsystems))]
    public async Task Scanner_ParsesTheScanResultForItsSubsystem(string scanner, string subsystem)
    {
        var client = FakeConversation.Answering(ScanAnswer, new CompletionUsage(3, 30, 33));

        var result = await Scan(scanner, client);

        Assert.Equal(subsystem, result.Value.SubsystemName);
        Assert.Equal("WARNING", result.Value.Status);
        Assert.Equal(72.5, result.Value.HealthPercentage);
        Assert.Equal(["scorching"], result.Value.Issues);
        Assert.Equal(["repair plating"], result.Value.Recommendations);
        Assert.Equal("Minor damage", result.Value.DetailedAnalysis);
        Assert.Equal(new TokenUsage(30, 3, 33), result.Usage);
    }

    [Theory]
    [MemberData(nameof(ScannerSubsystems))]
    public async Task Scanner_WithAnEchoedPrompt_ThrowsJsonException(string scanner, string _)
    {
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        await Assert.ThrowsAnyAsync<JsonException>(() => Scan(scanner, client));
    }

    [Fact]
    public async Task Scanner_WithAHealthPercentageAsText_ThrowsInvalidOperationException()
    {
        var client = FakeConversation.Answering(ScanAnswer.Replace("72.5", "\"72%\""));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Scan(nameof(HullIntegrityScanActivity), client));
    }

    public static TheoryData<string, string> VoterKeys => new()
    {
        { nameof(SafetyVoterActivity), "SafetyVoter" },
        { nameof(SeverityVoterActivity), "SeverityVoter" },
        { nameof(RecommendationVoterActivity), "RecommendationVoter" }
    };

    private static Task<Metered<KeyValuePair<string, string>>> Vote(string voter, DaprConversationClient client) => voter switch
    {
        nameof(SafetyVoterActivity) => new SafetyVoterActivity(client).RunAsync(ActivityContext(), Critical),
        nameof(SeverityVoterActivity) => new SeverityVoterActivity(client).RunAsync(ActivityContext(), Critical),
        _ => new RecommendationVoterActivity(client).RunAsync(ActivityContext(), Critical)
    };

    [Theory]
    [MemberData(nameof(VoterKeys))]
    public async Task Voter_ReturnsItsTrimmedVote(string voter, string key)
    {
        var client = FakeConversation.Answering("IMMEDIATE_GROUNDING\n");

        var result = await Vote(voter, client);

        Assert.Equal(new KeyValuePair<string, string>(key, "IMMEDIATE_GROUNDING"), result.Value);
    }

    [Theory]
    [MemberData(nameof(VoterKeys))]
    public async Task Voter_WithProseInsteadOfAVote_ReturnsTheProseAsTheVote(string voter, string key)
    {
        // The vote isn't checked against the allowed values, so the consensus can be any text.
        var client = FakeConversation.Answering(" I would ground the ship. ");

        var result = await Vote(voter, client);

        Assert.Equal(new KeyValuePair<string, string>(key, "I would ground the ship."), result.Value);
    }

    [Fact]
    public async Task Aggregate_CriticalScan_IsNotClearForDepartureAndCountsRepairHours()
    {
        List<ScanResult> scans =
        [
            Critical,
            new("Hull Integrity", "WARNING", 70, [], ["patch hull", "eject core"], "meh"),
            new("Navigation Systems", "OK", 99, [], ["ignored"], "fine")
        ];

        var report = await new AggregateResultsActivity().RunAsync(
            ActivityContext(), new AggregateResultsInput("NCC-1701-D", scans, []));

        Assert.Equal("CRITICAL", report.OverallStatus);
        Assert.False(report.ClearForDeparture);
        Assert.Equal(["eject core", "patch hull"], report.RequiredRepairs);
        Assert.Equal(28, report.EstimatedRepairHours);
    }

    [Fact]
    public async Task Aggregate_GroundingConsensus_IsNotClearForDepartureEvenWithoutCriticalScans()
    {
        List<ScanResult> scans = [new("Hull Integrity", "OK", 99, [], [], "fine")];
        List<VoteResult> votes = [new("Hull Integrity", [], "IMMEDIATE_GROUNDING", 1)];

        var report = await new AggregateResultsActivity().RunAsync(
            ActivityContext(), new AggregateResultsInput("NCC-1701-D", scans, votes));

        Assert.Equal("OK", report.OverallStatus);
        Assert.False(report.ClearForDeparture);
        Assert.Equal(0, report.EstimatedRepairHours);
    }

    [Fact]
    public async Task Aggregate_AllOk_IsClearForDeparture()
    {
        var report = await new AggregateResultsActivity().RunAsync(
            ActivityContext(), new AggregateResultsInput("NCC-1701-D", [new("Hull Integrity", "OK", 99, null, null, null)], []));

        Assert.Equal("OK", report.OverallStatus);
        Assert.True(report.ClearForDeparture);
        Assert.Empty(report.RequiredRepairs);
    }
}
