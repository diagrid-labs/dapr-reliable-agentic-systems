namespace SpaceColonyPlanner.SmokeTests;

// Asserts the workflow got to the planet analysis without failing, not COMPLETED. The first activity,
// AnalyzePlanetActivity, is the LLM call and parses the answer as JSON; conversation.echo answers with the
// prompt, so it can't be parsed and the activity fails after its retries. The check reads the custom status the
// workflow sets before that call (stage "AnalyzingPlanet") while the workflow is RUNNING. The POST also saves the
// planet in the state store, so a broken state store fails here too. The unit tests cover the parsing.
public class AppHostSmokeTests(AppHostFixture fixture) : IClassFixture<AppHostFixture>
{
    [Fact]
    public async Task Orchestrator_reaches_the_planet_analysis()
    {
        var ct = TestContext.Current.CancellationToken;
        var instanceId = await StatusPolling.StartAsync(fixture.WorkflowApp, "colony/plan", new
        {
            planet = new
            {
                planetId = $"smoke-{Guid.NewGuid():N}",
                name = "Arrakis Minor",
                conditions = new { gravity = 0.9, atmosphereType = "Thin", temperature = 45, radiationLevel = 0.5, hasWater = false, dayLength = 1.2 },
                resources = new { metals = true, rareEarths = true, water = false, organics = false, uranium = false, soilQuality = "Poor" }
            },
            requirements = new { initialPopulation = 100, targetPopulation = 5500, purpose = "Mining", yearsToComplete = 5 }
        }, ct);

        await StatusPolling.WaitForAsync(fixture.WorkflowApp, $"colony/plan/{instanceId}",
            s => s.GetProperty("status").GetString() == "Running" && StatusPolling.Stage(s) == "AnalyzingPlanet",
            TimeSpan.FromSeconds(60), ct);
    }
}
