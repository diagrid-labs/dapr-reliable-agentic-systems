using Dapr.Workflow;
using NSubstitute;
using SpaceColonyPlanner.Activities.Analysis;
using SpaceColonyPlanner.Activities.Workers;
using SpaceColonyPlanner.Models;
using SpaceColonyPlanner.Workflows;

namespace SpaceColonyPlanner.Tests;

public class ColonyOrchestratorWorkflowTests
{
    private static readonly Planet Planet = new(
        "KEP-22", "Kepler-22b",
        new PlanetaryConditions(1.2, AtmosphereType.Thin, -10, 0.5, true, 1.1),
        new AvailableResources(true, false, true, false, true, SoilQuality.Fair));

    private static readonly ColonyRequest Request = new(Planet, new ColonyRequirements(100, 1000, Purpose.Mixed, 10));

    private static readonly PlanetAnalysis Analysis = new(["cold"], ["water"], "Bury the habitats");

    private static StructurePlan PlanFor(string type) => new(type, 1, [$"{type} material"], 10, 100, [], $"{type} spec");

    private static WorkflowContext ContextPlanning(params string[] structureTypes)
    {
        var context = Substitute.For<WorkflowContext>();
        context.CallActivityAsync<Metered<PlanetAnalysis>>(nameof(AnalyzePlanetActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<PlanetAnalysis>(Analysis, new TokenUsage(10, 1, 11)));
        context.CallActivityAsync<Metered<List<StructureRequest>>>(nameof(DetermineStructuresActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<List<StructureRequest>>(
                structureTypes.Select(t => new StructureRequest(t, Priority.High, 2, $"need {t}")).ToList(),
                new TokenUsage(20, 2, 22)));
        context.CallActivityAsync<Metered<StructurePlan>>(Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(call => new Metered<StructurePlan>(
                PlanFor(((WorkerInput)call.ArgAt<object?>(1)!).Request.StructureType), new TokenUsage(1, 1, 2)));
        context.CallActivityAsync<Metered<ColonyMasterPlan>>(nameof(SynthesizePlanActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(call => new Metered<ColonyMasterPlan>(
                new ColonyMasterPlan("KEP-22", ((SynthesizePlanInput)call.ArgAt<object?>(1)!).StructurePlans, 42, [], [], "s", "r"),
                new TokenUsage(30, 3, 33)));
        context.CallActivityAsync<ColonyMasterPlan>(nameof(OptimizeTimelineActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(call => (ColonyMasterPlan)call.ArgAt<object?>(1)! with { SuccessFactors = "optimized" });
        return context;
    }

    [Fact]
    public async Task AnalyzesDeterminesFansOutToWorkersThenSynthesizesAndOptimizes()
    {
        string[] types = ["HabitatDome", "PowerPlant", "Agriculture", "MiningFacility", "ResearchLab", "DefenseSystem", "SpaceElevator"];
        var context = ContextPlanning(types);

        var result = await new ColonyOrchestratorWorkflow().RunAsync(context, Request);

        var calls = WorkflowCalls.Activities(context);
        Assert.Equal(
            [
                nameof(AnalyzePlanetActivity), nameof(DetermineStructuresActivity),
                nameof(PlanHabitatDomeActivity), nameof(PlanPowerPlantActivity), nameof(PlanAgricultureActivity),
                nameof(PlanMiningFacilityActivity), nameof(PlanResearchLabActivity), nameof(PlanDefenseSystemActivity),
                nameof(UnknownStructureActivity),
                nameof(SynthesizePlanActivity), nameof(OptimizeTimelineActivity)
            ],
            calls.Select(c => c.Name));

        Assert.Same(Planet, calls[0].Input);
        var determine = (DetermineStructuresInput)calls[1].Input!;
        Assert.Same(Planet, determine.Planet);
        Assert.Same(Request.Requirements, determine.Requirements);
        Assert.Same(Analysis, determine.PlanetAnalysis);

        var worker = (WorkerInput)calls[2].Input!;
        Assert.Equal("HabitatDome", worker.Request.StructureType);
        Assert.Same(Planet, worker.Planet);
        Assert.Same(Analysis, worker.Analysis);

        // The synthesis gets the worker plans in the order the structures were requested.
        var synthesize = (SynthesizePlanInput)calls[9].Input!;
        Assert.Equal("KEP-22", synthesize.PlanetId);
        Assert.Equal(types, synthesize.StructurePlans.Select(p => p.StructureType));

        Assert.Equal("optimized", result.SuccessFactors);
        Assert.Equal(42, result.TotalConstructionDays);

        var statuses = WorkflowCalls.CustomStatuses<ColonyProgress>(context);
        Assert.Equal("AnalyzingPlanet", statuses[0].Stage);
        Assert.Empty(statuses[0].Structures);
        Assert.Equal("Optimizing", statuses[^1].Stage);
        Assert.All(statuses[^1].Structures, s => Assert.True(s.Done));
        Assert.Equal(new StructureProgress("HabitatDome", "High", 2, true), statuses[^1].Structures[0]);
        Assert.Equal(new TokenUsage(67, 13, 80), statuses[^1].Usage);
        Assert.Equal(
            ["AnalyzingPlanet", "DeterminingStructures", "PlanningStructures", "Synthesizing", "Optimizing"],
            statuses.Select(s => s.Stage).Distinct());
    }

    [Fact]
    public async Task NoStructuresNeeded_StillSynthesizesAnEmptyPlan()
    {
        var context = ContextPlanning();

        await new ColonyOrchestratorWorkflow().RunAsync(context, Request);

        Assert.Equal(
            [nameof(AnalyzePlanetActivity), nameof(DetermineStructuresActivity), nameof(SynthesizePlanActivity), nameof(OptimizeTimelineActivity)],
            WorkflowCalls.Activities(context).Select(c => c.Name));
    }
}
