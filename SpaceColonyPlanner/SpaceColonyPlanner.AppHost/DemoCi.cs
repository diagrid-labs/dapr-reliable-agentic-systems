using System.Collections.Immutable;
using CommunityToolkit.Aspire.Hosting.Dapr;

// CI-only switch. The shared smoke workflow (and the smoke tests) set DEMO_CI=true; presenters never set it,
// so `aspire run` keeps loading the Dapr components from Resources/.
internal static class DemoCi
{
    public static bool IsEnabled =>
        string.Equals(Environment.GetEnvironmentVariable("DEMO_CI"), "true", StringComparison.OrdinalIgnoreCase);

    // Points every Dapr sidecar at components-ci/ instead of Resources/. components-ci has the same component
    // names, with conversation.echo instead of conversation.openai.
    public static void UseCiComponentsWhenDemoCi(this IDistributedApplicationBuilder builder)
    {
        if (!IsEnabled)
        {
            return;
        }

        foreach (var sidecar in builder.Resources.OfType<IDaprSidecarResource>().ToList())
        {
            // The toolkit uses the last options annotation, so adding one replaces the options from AppHost.cs.
            if (sidecar.Annotations.OfType<DaprSidecarOptionsAnnotation>().LastOrDefault()?.Options is not { } options)
            {
                continue;
            }

            var paths = options.ResourcesPaths
                .Select(path => Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) == "Resources"
                    ? Path.Join(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)), "components-ci")
                    : path)
                .ToImmutableHashSet();
            builder.CreateResourceBuilder(sidecar).WithOptions(options with { ResourcesPaths = paths });
        }
    }
}
