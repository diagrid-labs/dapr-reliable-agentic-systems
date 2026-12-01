using System.Text.Json;
using Dapr.AI.Conversation;
using Dapr.Workflow;
using NSubstitute;

namespace AlienTranslator.Tests;

// Feeds each LLM-calling activity a canned model answer: a valid one, and a malformed one
// (the prompt echoed back, which is what conversation.echo returns in CI).
public class LlmActivityTests
{
    private static readonly AlienText Text = new(
        "VUL-001", "Vulcan", "Dif-tor heh smusma", ContextType.Diplomatic,
        new Dictionary<string, string> { ["dif-tor"] = "live" }, "Formal greeting");

    private static readonly Translation Current = new(1, "Live long and prosper", "Standard greeting", DateTime.UnixEpoch);

    private static readonly Evaluation Feedback = new(1, 7, 6, 8, 7, ["clear"], ["stiff"], "More warmth", false);

    private static WorkflowActivityContext ActivityContext() => Substitute.For<WorkflowActivityContext>();

    private const string TranslationAnswer =
        """{"translation":"Live long and prosper","reasoning":"Kept the formal register"}""";

    private const string EvaluationAnswer =
        """
        {"accuracyScore":9.1,"culturalNuanceScore":8.5,"idiomaticScore":9.0,"overallQuality":9.2,
         "strengths":["faithful"],"weaknesses":["slightly stiff"],"detailedFeedback":"Good work","meetsStandards":true}
        """;

    [Fact]
    public async Task Translate_ParsesTheTranslationAndReportsTheUsage()
    {
        var client = FakeConversation.Answering(TranslationAnswer, new CompletionUsage(CompletionTokens: 20, PromptTokens: 100, TotalTokens: 120));

        var result = await new TranslateActivity(client).RunAsync(ActivityContext(), new TranslateInput(Text, null, 1));

        Assert.Equal(1, result.Value.IterationNumber);
        Assert.Equal("Live long and prosper", result.Value.TranslatedText);
        Assert.Equal("Kept the formal register", result.Value.TranslatorReasoning);
        Assert.Equal(new TokenUsage(100, 20, 120), result.Usage);
        await client.Received(1).ConverseAsync(
            Arg.Any<IReadOnlyList<ConversationInput>>(),
            Arg.Is<ConversationOptions>(o => o.ConversationComponentId == "conversation" && o.ResponseFormat != null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Translate_WithAnEchoedPrompt_ThrowsJsonException()
    {
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        await Assert.ThrowsAnyAsync<JsonException>(() =>
            new TranslateActivity(client).RunAsync(ActivityContext(), new TranslateInput(Text, null, 1)));
    }

    [Fact]
    public async Task Refine_ParsesTheTranslationForTheNextIteration()
    {
        var client = FakeConversation.Answering(TranslationAnswer);

        var result = await new RefineTranslationActivity(client).RunAsync(
            ActivityContext(), new RefineInput(Text, Current, Feedback, 2));

        Assert.Equal(2, result.Value.IterationNumber);
        Assert.Equal("Live long and prosper", result.Value.TranslatedText);
        Assert.Equal(TokenUsage.Zero, result.Usage);
    }

    [Fact]
    public async Task Refine_WithJsonMissingTheReasoning_ThrowsKeyNotFoundException()
    {
        var client = FakeConversation.Answering("""{"translation":"Live long"}""");

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            new RefineTranslationActivity(client).RunAsync(ActivityContext(), new RefineInput(Text, Current, Feedback, 2)));
    }

    [Fact]
    public async Task Evaluate_ParsesTheScoresForTheCurrentIteration()
    {
        var client = FakeConversation.Answering(EvaluationAnswer);

        var result = await new EvaluateTranslationActivity(client).RunAsync(
            ActivityContext(), new EvaluateInput(Text, Current));

        var evaluation = result.Value;
        Assert.Equal(1, evaluation.IterationNumber);
        Assert.Equal(9.1, evaluation.AccuracyScore);
        Assert.Equal(8.5, evaluation.CulturalNuanceScore);
        Assert.Equal(9.0, evaluation.IdiomaticScore);
        Assert.Equal(9.2, evaluation.OverallQuality);
        Assert.Equal(["faithful"], evaluation.Strengths);
        Assert.Equal(["slightly stiff"], evaluation.Weaknesses);
        Assert.Equal("Good work", evaluation.DetailedFeedback);
        Assert.True(evaluation.MeetsStandards);
    }

    [Fact]
    public async Task Evaluate_WithAScoreAsText_ThrowsInvalidOperationException()
    {
        var client = FakeConversation.Answering(EvaluationAnswer.Replace("9.2", "\"high\""));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EvaluateTranslationActivity(client).RunAsync(ActivityContext(), new EvaluateInput(Text, Current)));
    }

    [Fact]
    public async Task Evaluate_WithAnEchoedPrompt_ThrowsJsonException()
    {
        var client = FakeConversation.Answering(FakeConversation.EchoedPrompt);

        await Assert.ThrowsAnyAsync<JsonException>(() =>
            new EvaluateTranslationActivity(client).RunAsync(ActivityContext(), new EvaluateInput(Text, Current)));
    }
}
