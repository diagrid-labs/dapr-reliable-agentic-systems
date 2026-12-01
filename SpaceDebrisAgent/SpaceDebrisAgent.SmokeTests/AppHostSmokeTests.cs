using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SpaceDebrisAgent.SmokeTests;

// Asserts the agent's first step started without failing, not COMPLETED. The first activity,
// AgentReasoningActivity, is the LLM call and needs a tool call in the answer; conversation.echo answers with
// the prompt and never calls a tool, so the activity fails after its retries. The check reads the custom status
// the workflow sets before that call (step 1, thinking) while the workflow is RUNNING. It also sends the human
// approval through POST /mission/{instanceId}/approval, the endpoint the README uses to answer the agent.
// The unit tests cover the tool-call parsing and the workflow's handling of the approval event.
public class AppHostSmokeTests(AppHostFixture fixture) : IClassFixture<AppHostFixture>
{
    [Fact]
    public async Task Mission_starts_thinking_and_accepts_an_approval()
    {
        var ct = TestContext.Current.CancellationToken;
        var wfApp = fixture.WorkflowApp;
        var instanceId = await StatusPolling.StartAsync(wfApp, "mission/start", new
        {
            missionId = $"smoke-{Guid.NewGuid():N}",
            orbitalZone = "LEO",
            maxDebrisPieces = 5,
            fuelBudget = 100.0,
            maxMissionHours = 8,
            requireHumanApproval = true
        }, ct);

        await StatusPolling.WaitForAsync(wfApp, $"mission/status/{instanceId}",
            s => s.GetProperty("status").GetString() == "Running"
                && s.GetProperty("progress").GetProperty("step").GetInt32() == 1
                && s.GetProperty("progress").GetProperty("thinking").GetBoolean(),
            TimeSpan.FromSeconds(60), ct);

        var approval = await wfApp.PostAsJsonAsync($"mission/{instanceId}/approval",
            new { approved = true, reason = "Smoke test" }, ct);
        var body = await approval.Content.ReadAsStringAsync(ct);
        Assert.True(approval.StatusCode == HttpStatusCode.OK, $"Approval returned {(int)approval.StatusCode}: {body}");
        Assert.Equal("Approval sent to workflow", JsonDocument.Parse(body).RootElement.GetProperty("message").GetString());

        var unknown = await wfApp.PostAsJsonAsync($"mission/CLEAN-no-such-mission-{Guid.NewGuid():N}/approval",
            new { approved = true, reason = "Smoke test" }, ct);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }
}
