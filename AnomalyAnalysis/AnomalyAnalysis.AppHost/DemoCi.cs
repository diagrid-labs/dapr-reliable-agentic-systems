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

        var swapped = false;
        foreach (var sidecar in builder.Resources.OfType<IDaprSidecarResource>().ToList())
        {
            // The toolkit uses the last options annotation, so adding one replaces the options from AppHost.cs.
            if (sidecar.Annotations.OfType<DaprSidecarOptionsAnnotation>().LastOrDefault()?.Options is not { } options)
            {
                continue;
            }

            var paths = options.ResourcesPaths
                .Select(path =>
                {
                    if (Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) != "Resources")
                    {
                        return path;
                    }

                    swapped = true;
                    return Path.Join(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)), "components-ci");
                })
                .ToImmutableHashSet();
            builder.CreateResourceBuilder(sidecar).WithOptions(options with { ResourcesPaths = paths });
        }

        if (!swapped)
        {
            throw new InvalidOperationException(
                "DEMO_CI=true, but no Dapr sidecar has a resources path ending in 'Resources', so there is nothing to swap for components-ci/.");
        }
    }
}
