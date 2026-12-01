using Dapr.Workflow;
using NSubstitute;

namespace GalacticAnomalyClassifier.Tests;

// Reads what a workflow did with its substituted WorkflowContext.
internal static class WorkflowCalls
{
    public static List<(string Name, object? Input)> Activities(WorkflowContext context) =>
        context.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(WorkflowContext.CallActivityAsync))
            .Select(c => ((string)c.GetArguments()[0]!, c.GetArguments()[1]))
            .ToList();

    public static List<T> CustomStatuses<T>(WorkflowContext context) =>
        context.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(WorkflowContext.SetCustomStatus))
            .Select(c => (T)c.GetArguments()[0]!)
            .ToList();

    public static T? ContinuedAsNewWith<T>(WorkflowContext context) where T : class =>
        context.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(WorkflowContext.ContinueAsNew))
            .Select(c => (T)c.GetArguments()[0]!)
            .SingleOrDefault();
}
