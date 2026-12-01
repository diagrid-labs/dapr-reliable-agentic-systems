namespace AnomalyAnalysis.SmokeTests;

// Asserts COMPLETED. The prompt-chaining activities pass the model's text on without parsing it, so the
// conversation.echo answers (the prompts) are enough for the workflow to run all five stages to the end.
// The echoed risk prompt lists CRITICAL, so the bridge alert runs too.
public class AppHostSmokeTests(AppHostFixture fixture) : IClassFixture<AppHostFixture>
{
    [Fact]
    public async Task Analysis_runs_all_five_stages_and_completes()
    {
        var ct = TestContext.Current.CancellationToken;
        var instanceId = await StatusPolling.StartAsync(fixture.WorkflowApp, "anomaly/analyze", new
        {
            anomalyId = $"smoke-{Guid.NewGuid():N}",
            rawSensorData = "SUBSPACE_SIGNATURE: 47.3 THz | GRAVIMETRIC_DISTORTION: 8.2 tesla | TEMPORAL_VARIANCE: 0.003%",
            spatialCoordinates = "Sector 001, Alpha Quadrant",
            detectedAt = "2370-06-15T14:32:00Z",
            sensorReadings = new { subspaceFrequency = 47.3, gravimetricDistortion = 8.2 }
        }, ct);

        var status = await StatusPolling.WaitForAsync(fixture.WorkflowApp, $"anomaly/status/{instanceId}",
            s => s.GetProperty("status").GetString() == "Completed", TimeSpan.FromSeconds(120), ct);

        var stages = status.GetProperty("result").GetProperty("stages");
        Assert.Equal(
            ["ProcessSensorDataActivity", "ClassifyAnomalyActivity", "ScientificAnalysisActivity", "RiskAssessmentActivity", "GenerateRecommendationActivity"],
            stages.EnumerateArray().Select(s => s.GetProperty("stageName").GetString()));
        Assert.All(stages.EnumerateArray(), s => Assert.False(string.IsNullOrEmpty(s.GetProperty("output").GetString())));
    }
}
