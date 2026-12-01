namespace AlienTranslator.SmokeTests;

// Asserts the workflow was scheduled and is RUNNING, not COMPLETED. The first activity, TranslateActivity, is
// already the LLM call, and it parses the answer as JSON. conversation.echo answers with the prompt, which
// isn't JSON, so the activity fails after its retries. There is no activity before the first LLM call, so the
// check stops at: the app and sidecar are up, the workflow is scheduled and runs without failing.
// The unit tests cover the parsing with canned model answers.
public class AppHostSmokeTests(AppHostFixture fixture) : IClassFixture<AppHostFixture>
{
    [Fact]
    public async Task Translation_is_scheduled_and_running()
    {
        var ct = TestContext.Current.CancellationToken;
        var instanceId = await StatusPolling.StartAsync(fixture.WorkflowApp, "translate", new
        {
            textId = $"smoke-{Guid.NewGuid():N}",
            alienSpecies = "Vulcan",
            originalText = "Dif-tor heh smusma. Kal-tor pan shar.",
            context = "Diplomatic",
            knownVocabulary = new Dictionary<string, string> { ["Dif-tor heh smusma"] = "Live long and prosper" },
            culturalNotes = "Vulcans value logic and precision."
        }, ct);
        Assert.StartsWith("TRANS-smoke-", instanceId);

        await StatusPolling.WaitForAsync(fixture.WorkflowApp, $"translate/{instanceId}",
            s => s.GetProperty("status").GetString() == "Running", TimeSpan.FromSeconds(60), ct);
    }
}
