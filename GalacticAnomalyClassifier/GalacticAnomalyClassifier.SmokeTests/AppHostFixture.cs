using System.Net.Http.Json;
using System.Text.Json;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

namespace GalacticAnomalyClassifier.SmokeTests;

// Starts the whole AppHost (Valkey, wf-app with its Dapr sidecar, the web front-end and the Dev Dashboard)
// with DEMO_CI=true, so the sidecar loads components-ci/ where the conversation component is conversation.echo.
// It needs Docker, an initialized Dapr (dapr init --runtime-version 1.19.2) and diagrid-dev-dashboard on the PATH.
// It uses the demo's fixed ports (5500 for wf-app, 16379 for Valkey, 9090 for the dashboard), so stop
// `aspire run` first.
public sealed class AppHostFixture : IAsyncLifetime
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(5);

    // Model names of the resources in AppHost.cs. Every one must be healthy, so a Dev Dashboard that
    // can't start fails the run here. A broken Dapr component stops the sidecar, and the workflow calls fail.
    private static readonly string[] Resources = ["wf-state", "wf-app-dapr-cli", "wf-app", "web", "dapr-dev-dashboard"];

    private DistributedApplication? _app;

    public HttpClient WorkflowApp { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;

        // The AppHost runs in this process, so this is the DEMO_CI value DemoCi.cs reads.
        Environment.SetEnvironmentVariable("DEMO_CI", "true");

        // The testing builder randomizes ports by default. The Dapr state component points at localhost:16379,
        // so keep the fixed ports.
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.GalacticAnomalyClassifier_AppHost>(
            ["DcpPublisher:RandomizePorts=false"], ct);
        _app = await appHost.BuildAsync(ct);
        await _app.StartAsync(ct);

        using var startup = CancellationTokenSource.CreateLinkedTokenSource(ct);
        startup.CancelAfter(StartupTimeout);
        foreach (var resource in Resources)
        {
            try
            {
                await _app.ResourceNotifications.WaitForResourceHealthyAsync(resource, startup.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException($"Resource '{resource}' was not healthy within {StartupTimeout}.");
            }
        }

        WorkflowApp = _app.CreateHttpClient("wf-app", "http");
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}

// Calls the endpoints the README and the .http file use.
internal static class StatusPolling
{
    // Starts the workflow and returns the instance id from the 202 Accepted response.
    public static async Task<string> StartAsync(HttpClient wfApp, string path, object body, CancellationToken ct)
    {
        var response = await wfApp.PostAsJsonAsync(path, body, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == System.Net.HttpStatusCode.Accepted, $"POST {path} returned {(int)response.StatusCode}: {text}");
        var instanceId = JsonDocument.Parse(text).RootElement.GetProperty("instanceId").GetString();
        Assert.False(string.IsNullOrWhiteSpace(instanceId));
        return instanceId!;
    }

    // Polls the status endpoint until `done` holds. Fails straight away when the workflow is Failed or
    // Terminated, and on timeout. Keeps the last answer, so a failure shows what the workflow looked like.
    public static async Task<JsonElement> WaitForAsync(
        HttpClient wfApp, string path, Func<JsonElement, bool> done, TimeSpan timeout, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + timeout;
        var last = "no response yet";
        while (true)
        {
            try
            {
                var response = await wfApp.GetAsync(path, ct);
                var body = await response.Content.ReadAsStringAsync(ct);
                last = $"{(int)response.StatusCode} {body}";
                if (response.IsSuccessStatusCode)
                {
                    var status = JsonDocument.Parse(body).RootElement.Clone();
                    var runtimeStatus = status.GetProperty("status").GetString();
                    if (runtimeStatus is "Failed" or "Terminated")
                    {
                        Assert.Fail($"The workflow is {runtimeStatus}. Last status response: {last}");
                    }
                    if (done(status))
                    {
                        return status;
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                last = ex.Message;
            }

            if (DateTime.UtcNow >= deadline)
            {
                Assert.Fail($"Timed out after {timeout}. Last status response: {last}");
            }
            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }
    }

    public static string? Stage(JsonElement status) =>
        status.TryGetProperty("progress", out var progress) && progress.ValueKind == JsonValueKind.Object
            && progress.TryGetProperty("stage", out var stage)
            ? stage.GetString()
            : null;
}
