namespace GalacticAnomalyClassifier.SmokeTests;

// Asserts the workflow got to the classification step without failing, not COMPLETED. The first activity,
// ClassifyAnomalyActivity, is the LLM call and parses the answer as JSON; conversation.echo answers with the
// prompt, so it can't be parsed and the activity fails after its retries. The check reads the custom status the
// workflow sets before that call (stage "Classifying") while the workflow is RUNNING. The POST also saves the
// anomaly in the state store, so a broken state store fails here too. The unit tests cover the parsing.
public class AppHostSmokeTests(AppHostFixture fixture) : IClassFixture<AppHostFixture>
{
    [Fact]
    public async Task Routing_workflow_reaches_the_classification_step()
    {
        var ct = TestContext.Current.CancellationToken;
        var instanceId = await StatusPolling.StartAsync(fixture.WorkflowApp, "anomaly/analyze", new
        {
            anomalyId = $"smoke-{Guid.NewGuid():N}",
            sensorData = "Chronal flux readings off the scale. Time dilation factor: 847.2.",
            coordinates = "Sector 7-G, Quadrant Epsilon",
            detectedAt = "2425-03-15T10:22:00Z",
            measurements = new { chronalFlux = 847.2, timeDialation = 3.4 }
        }, ct);

        await StatusPolling.WaitForAsync(fixture.WorkflowApp, $"anomaly/status/{instanceId}",
            s => s.GetProperty("status").GetString() == "Running" && StatusPolling.Stage(s) == "Classifying",
            TimeSpan.FromSeconds(60), ct);
    }
}
