namespace StarshipDiagnostics.SmokeTests;

// Asserts the workflow got to the parallel scans without failing, not COMPLETED. The five scanners are the first
// activities and each is an LLM call that parses the answer as JSON; conversation.echo answers with the prompt,
// so they can't be parsed and fail after their retries. The check reads the custom status the workflow sets
// before the scans (stage "Scanning") while the workflow is RUNNING. The POST also saves the ship in the state
// store, so a broken state store fails here too. The unit tests cover the parsing.
public class AppHostSmokeTests(AppHostFixture fixture) : IClassFixture<AppHostFixture>
{
    [Fact]
    public async Task Diagnostics_reach_the_parallel_scans()
    {
        var ct = TestContext.Current.CancellationToken;
        var instanceId = await StatusPolling.StartAsync(fixture.WorkflowApp, "ship/diagnose", new
        {
            shipId = $"smoke-{Guid.NewGuid():N}",
            name = "USS Enterprise",
            @class = "Galaxy",
            yearsInService = 15,
            lastMaintenance = "2424-12-01T00:00:00Z",
            telemetry = new { hullStressLevel = 0.67, reactorTemperature = 1250, shieldIntegrity = 0.85 }
        }, ct);

        await StatusPolling.WaitForAsync(fixture.WorkflowApp, $"ship/report/{instanceId}",
            s => s.GetProperty("status").GetString() == "Running" && StatusPolling.Stage(s) == "Scanning",
            TimeSpan.FromSeconds(60), ct);
    }
}
