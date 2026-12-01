using Dapr.Workflow;
using NSubstitute;

namespace AlienTranslator.Tests;

public class AlienTranslationWorkflowTests
{
    private static readonly AlienText Text = new(
        "VUL-001", "Vulcan", "Dif-tor heh smusma", ContextType.Diplomatic,
        new Dictionary<string, string> { ["dif-tor"] = "live" }, "Formal greeting");

    private static Translation TranslationFor(int iteration) =>
        new(iteration, $"translation {iteration}", $"reasoning {iteration}", DateTime.UnixEpoch);

    private static Evaluation EvaluationFor(int iteration, double quality, bool meetsStandards) =>
        new(iteration, quality, quality, quality, quality, ["clear"], ["stiff"], $"feedback {iteration}", meetsStandards);

    private static WorkflowContext ContextReturning(Translation translation, Evaluation evaluation)
    {
        var context = Substitute.For<WorkflowContext>();
        context.CallActivityAsync<Metered<Translation>>(
                Arg.Is<string>(n => n == nameof(TranslateActivity) || n == nameof(RefineTranslationActivity)),
                Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<Translation>(translation, new TokenUsage(10, 5, 15)));
        context.CallActivityAsync<Metered<Evaluation>>(
                nameof(EvaluateTranslationActivity), Arg.Any<object?>(), Arg.Any<WorkflowTaskOptions?>())
            .Returns(new Metered<Evaluation>(evaluation, new TokenUsage(20, 8, 28)));
        return context;
    }

    private static List<(string Name, object? Input)> ActivityCalls(WorkflowContext context) =>
        context.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(WorkflowContext.CallActivityAsync))
            .Select(c => ((string)c.GetArguments()[0]!, c.GetArguments()[1]))
            .ToList();

    [Fact]
    public async Task FirstIteration_TranslatesThenEvaluates_AndReturnsWhenQualityMeetsTheThreshold()
    {
        var translation = TranslationFor(1);
        var evaluation = EvaluationFor(1, 9.2, meetsStandards: true);
        var context = ContextReturning(translation, evaluation);

        var output = await new AlienTranslationWorkflow().RunAsync(
            context, new AlienTranslationWorkflowInput(Text, [], []));

        var calls = ActivityCalls(context);
        Assert.Equal([nameof(TranslateActivity), nameof(EvaluateTranslationActivity)], calls.Select(c => c.Name));
        Assert.Equal(new TranslateInput(Text, null, 1), calls[0].Input);
        Assert.Equal(new EvaluateInput(Text, translation), calls[1].Input);

        Assert.Equal("VUL-001", output.TextId);
        Assert.Same(translation, output.FinalTranslation);
        Assert.Same(evaluation, output.FinalEvaluation);
        Assert.Equal(1, output.TotalIterations);
        Assert.Equal("Initial translation completed", output.ImprovementSummary);
        context.DidNotReceive().ContinueAsNew(Arg.Any<object?>(), Arg.Any<bool>());

        // The last custom status has the finished iteration and the summed token usage.
        var progress = (TranslationProgress)context.ReceivedCalls()
            .Last(c => c.GetMethodInfo().Name == nameof(WorkflowContext.SetCustomStatus))
            .GetArguments()[0]!;
        Assert.Equal(new IterationProgress(1, "translation 1", 9.2, true), Assert.Single(progress.Iterations));
        Assert.Equal(9.0, progress.Threshold);
        Assert.Equal(5, progress.MaxIterations);
        Assert.Equal(new TokenUsage(30, 13, 43), progress.Usage);
    }

    [Fact]
    public async Task QualityBelowTheThreshold_ContinuesAsNewWithTheHistoryAndUsage()
    {
        var translation = TranslationFor(1);
        var evaluation = EvaluationFor(1, 7.5, meetsStandards: false);
        var context = ContextReturning(translation, evaluation);

        var output = await new AlienTranslationWorkflow().RunAsync(
            context, new AlienTranslationWorkflowInput(Text, [], []));

        Assert.Null(output);
        var next = (AlienTranslationWorkflowInput)context.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == nameof(WorkflowContext.ContinueAsNew))
            .GetArguments()[0]!;
        Assert.Same(Text, next.AlienText);
        Assert.Equal([translation], next.Translations);
        Assert.Equal([evaluation], next.Evaluations);
        Assert.Equal(new TokenUsage(30, 13, 43), next.Usage);
    }

    [Fact]
    public async Task MeetsStandardsButBelowNinePointZero_StillContinues()
    {
        // The threshold in the code is 9.0 (QUALITY_THRESHOLD), both conditions must hold.
        var context = ContextReturning(TranslationFor(1), EvaluationFor(1, 8.9, meetsStandards: true));

        var output = await new AlienTranslationWorkflow().RunAsync(
            context, new AlienTranslationWorkflowInput(Text, [], []));

        Assert.Null(output);
        context.Received(1).ContinueAsNew(Arg.Any<object?>(), Arg.Any<bool>());
    }

    [Fact]
    public async Task LaterIteration_RefinesTheLastTranslationWithTheLastFeedback()
    {
        var previousTranslation = TranslationFor(1);
        var previousEvaluation = EvaluationFor(1, 7.0, meetsStandards: false);
        var context = ContextReturning(TranslationFor(2), EvaluationFor(2, 9.5, meetsStandards: true));

        var output = await new AlienTranslationWorkflow().RunAsync(
            context,
            new AlienTranslationWorkflowInput(Text, [previousTranslation], [previousEvaluation], new TokenUsage(1, 1, 2)));

        var calls = ActivityCalls(context);
        Assert.Equal([nameof(RefineTranslationActivity), nameof(EvaluateTranslationActivity)], calls.Select(c => c.Name));
        Assert.Equal(new RefineInput(Text, previousTranslation, previousEvaluation, 2), calls[0].Input);

        Assert.Equal(2, output.TotalIterations);
        Assert.Equal("Quality improved from 7.0 to 9.5 (+2.5 points over 2 evaluations)", output.ImprovementSummary);
    }

    [Fact]
    public async Task FifthIterationBelowTheThreshold_ReturnsTheBestEffortResult()
    {
        var translations = Enumerable.Range(1, 4).Select(TranslationFor).ToList();
        var evaluations = Enumerable.Range(1, 4).Select(i => EvaluationFor(i, 6.0 + i * 0.1, false)).ToList();
        var context = ContextReturning(TranslationFor(5), EvaluationFor(5, 7.0, meetsStandards: false));

        var output = await new AlienTranslationWorkflow().RunAsync(
            context, new AlienTranslationWorkflowInput(Text, translations, evaluations));

        Assert.Equal(5, output.TotalIterations);
        Assert.Equal(5, output.Evaluations.Count);
        Assert.EndsWith(" (Max iterations reached - manual review recommended)", output.ImprovementSummary);
        context.DidNotReceive().ContinueAsNew(Arg.Any<object?>(), Arg.Any<bool>());
    }
}
