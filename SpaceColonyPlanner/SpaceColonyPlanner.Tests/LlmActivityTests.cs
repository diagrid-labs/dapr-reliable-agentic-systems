using System.Text.Json;
using Dapr.AI.Conversation;
using Dapr.Workflow;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SpaceColonyPlanner.Activities.Analysis;
using SpaceColonyPlanner.Activities.Workers;
using SpaceColonyPlanner.Models;

namespace SpaceColonyPlanner.Tests;

// Feeds each LLM-calling activity a canned model answer: a valid one, and a malformed one.
// The non-LLM workers are checked for their fixed plans.
public class LlmActivityTests
{
    private static readonly Planet Planet = new(
        "KEP-22", "Kepler-22b",
        new PlanetaryConditions(1.2, AtmosphereType.Thin, -10, 0.5, true, 1.1),
        new AvailableResources(true, false, true, false, true, SoilQuality.Fair));

    private static readonly PlanetAnalysis Analysis = new(["cold"], ["water"], "Bury the habitats");

    private static readonly WorkerInput Worker = new(new StructureRequest("HabitatDome", Priority.Critical, 3, "people"), Planet, Analysis);

    private static WorkflowActivityContext ActivityContext() => Substitute.For<WorkflowActivityContext>();

    private const string StructurePlanAnswer =
        """
        {"structureType":"HabitatDome","quantity":3,"materials":["steel","glass"],"constructionDays":120,
         "workerHours":5000,"prerequisites":["power"],"detailedSpecification":"Pressurized domes"}
        """;

    [Fact]
    public async Task AnalyzePlanet_ParsesTheAnalysis()
    {
        var client = FakeConversation.Answering(
            """{"challenges":["cold","thin air"],"opportunities":["water"],"recommendedApproach":"Go underground"}""",
            new CompletionUsage(7, 70, 77));

        var result = await new AnalyzePlanetActivity(client).RunAsync(ActivityContext(), Planet);

        Assert.Equal(["cold", "thin air"], result.Value.Challenges);
        Assert.Equal(["water"], result.Value.Opportunities);
        Assert.Equal("Go underground", result.Value.RecommendedApproach);
        Assert.Equal(new TokenUsage(70, 7, 77), result.Usage);
    }

    [Fact]
    public async Task AnalyzePlanet_WithAnEchoedPrompt_ThrowsJsonException()
    {
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        await Assert.ThrowsAnyAsync<JsonException>(() => new AnalyzePlanetActivity(client).RunAsync(ActivityContext(), Planet));
    }

    [Fact]
    public async Task DetermineStructures_ParsesTheStructureRequests()
    {
        var client = FakeConversation.Answering(
            """
            {"structures":[
              {"structureType":"HabitatDome","priority":"Critical","quantity":3,"reasoning":"people"},
              {"structureType":"PowerPlant","priority":"Low","quantity":1,"reasoning":"energy"}]}
            """);

        var result = await new DetermineStructuresActivity(client).RunAsync(
            ActivityContext(), new DetermineStructuresInput(Planet, new ColonyRequirements(1, 2, Purpose.Mining, 3), Analysis));

        Assert.Equal(
            [
                new StructureRequest("HabitatDome", Priority.Critical, 3, "people"),
                new StructureRequest("PowerPlant", Priority.Low, 1, "energy")
            ],
            result.Value);
    }

    [Fact]
    public async Task DetermineStructures_WithAnUnknownPriority_ThrowsArgumentException()
    {
        // Enum.Parse is case-sensitive and only knows Critical, High, Medium and Low.
        var client = FakeConversation.Answering(
            """{"structures":[{"structureType":"HabitatDome","priority":"Urgent","quantity":3,"reasoning":"people"}]}""");

        await Assert.ThrowsAsync<ArgumentException>(() => new DetermineStructuresActivity(client).RunAsync(
            ActivityContext(), new DetermineStructuresInput(Planet, new ColonyRequirements(1, 2, Purpose.Mining, 3), Analysis)));
    }

    [Fact]
    public async Task SynthesizePlan_ParsesTheTimelineAndAddsUpTheMaterials()
    {
        var client = FakeConversation.Answering(
            """
            {"timeline":[
              {"phaseNumber":1,"name":"Foundations","structures":["PowerPlant"],"durationDays":30},
              {"phaseNumber":2,"name":"Living","structures":["HabitatDome"],"durationDays":45}],
             "successFactors":"Power first","riskAssessment":"Dust storms"}
            """);
        List<StructurePlan> plans =
        [
            new("HabitatDome", 3, ["steel", "glass"], 10, 100, [], "spec"),
            new("PowerPlant", 2, ["steel"], 10, 100, [], "spec")
        ];

        var plan = (await new SynthesizePlanActivity(client).RunAsync(ActivityContext(), new SynthesizePlanInput("KEP-22", plans))).Value;

        Assert.Equal("KEP-22", plan.PlanetId);
        Assert.Same(plans, plan.Structures);
        Assert.Equal(75, plan.TotalConstructionDays);
        // Each material counts the quantity of every structure that uses it.
        Assert.Equal(new Dictionary<string, int> { ["steel"] = 5, ["glass"] = 3 }, plan.MaterialsRequired);
        Assert.Equal(["Foundations", "Living"], plan.Timeline.Select(p => p.Name));
        Assert.Equal("Power first", plan.SuccessFactors);
        Assert.Equal("Dust storms", plan.RiskAssessment);
    }

    [Fact]
    public async Task SynthesizePlan_WithADurationAsText_ThrowsInvalidOperationException()
    {
        var client = FakeConversation.Answering(
            """{"timeline":[{"phaseNumber":1,"name":"A","structures":[],"durationDays":"a month"}],"successFactors":"s","riskAssessment":"r"}""");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SynthesizePlanActivity(client).RunAsync(ActivityContext(), new SynthesizePlanInput("KEP-22", [])));
    }

    public static TheoryData<string> LlmWorkers => [nameof(PlanHabitatDomeActivity), nameof(PlanPowerPlantActivity), nameof(PlanAgricultureActivity)];

    private static Task<Metered<StructurePlan>> RunWorker(string name, DaprConversationClient client) => name switch
    {
        nameof(PlanHabitatDomeActivity) => new PlanHabitatDomeActivity(client).RunAsync(ActivityContext(), Worker),
        nameof(PlanPowerPlantActivity) => new PlanPowerPlantActivity(client).RunAsync(ActivityContext(), Worker),
        _ => new PlanAgricultureActivity(client).RunAsync(ActivityContext(), Worker)
    };

    [Theory]
    [MemberData(nameof(LlmWorkers))]
    public async Task LlmWorker_ParsesTheStructurePlan(string worker)
    {
        var client = FakeConversation.Answering(StructurePlanAnswer);

        var plan = (await RunWorker(worker, client)).Value;

        Assert.Equal("HabitatDome", plan.StructureType);
        Assert.Equal(3, plan.Quantity);
        Assert.Equal(["steel", "glass"], plan.Materials);
        Assert.Equal(120, plan.ConstructionDays);
        Assert.Equal(5000, plan.WorkerHours);
        Assert.Equal(["power"], plan.Prerequisites);
        Assert.Equal("Pressurized domes", plan.DetailedSpecification);
    }

    [Theory]
    [MemberData(nameof(LlmWorkers))]
    public async Task LlmWorker_WithAnEchoedPrompt_ThrowsJsonException(string worker)
    {
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        await Assert.ThrowsAnyAsync<JsonException>(() => RunWorker(worker, client));
    }

    [Fact]
    public async Task FixedWorkers_ReturnTheirPlanForTheRequestedQuantityWithoutUsage()
    {
        var mining = await new PlanMiningFacilityActivity().RunAsync(ActivityContext(), Worker);
        var research = await new PlanResearchLabActivity().RunAsync(ActivityContext(), Worker);
        var defense = await new PlanDefenseSystemActivity().RunAsync(ActivityContext(), Worker);

        Assert.Equal(("MiningFacility", 3, 200), (mining.Value.StructureType, mining.Value.Quantity, mining.Value.ConstructionDays));
        Assert.Equal(("ResearchLab", 3, 150), (research.Value.StructureType, research.Value.Quantity, research.Value.ConstructionDays));
        Assert.Equal(("DefenseSystem", 3, 180), (defense.Value.StructureType, defense.Value.Quantity, defense.Value.ConstructionDays));
        Assert.All([mining, research, defense], m => Assert.Equal(TokenUsage.Zero, m.Usage));
    }

    [Fact]
    public async Task UnknownStructure_ReturnsAPlanThatAsksForManualReview()
    {
        var input = Worker with { Request = new StructureRequest("SpaceElevator", Priority.Low, 1, "trade") };

        var result = await new UnknownStructureActivity(NullLogger<UnknownStructureActivity>.Instance)
            .RunAsync(ActivityContext(), input);

        Assert.Equal("SpaceElevator", result.Value.StructureType);
        Assert.Empty(result.Value.Materials);
        Assert.StartsWith("UNKNOWN STRUCTURE TYPE: 'SpaceElevator' requires manual review.", result.Value.DetailedSpecification);
        Assert.Equal(TokenUsage.Zero, result.Usage);
    }

    [Fact]
    public async Task OptimizeTimeline_PassesThePlanThrough()
    {
        var plan = new ColonyMasterPlan("KEP-22", [], 1, [], [], "s", "r");

        Assert.Same(plan, await new OptimizeTimelineActivity().RunAsync(ActivityContext(), plan));
    }
}
