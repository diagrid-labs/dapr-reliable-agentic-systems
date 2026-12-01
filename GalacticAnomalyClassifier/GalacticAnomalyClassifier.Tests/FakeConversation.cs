using Dapr.AI.Conversation;
using NSubstitute;
using DaprGrpc = Dapr.Client.Autogen.Grpc.v1.Dapr;

namespace GalacticAnomalyClassifier.Tests;

// A DaprConversationClient that returns a canned model answer, so the activities' parsing
// can be tested without a sidecar or an LLM.
internal static class FakeConversation
{
    // What conversation.echo (the component CI uses) answers: the prompt text, not the model's answer.
    public const string EchoedPrompt = "Analyze this input:\nSensor Data: Unusual gravitational readings";

    public static DaprConversationClient Answering(string content, CompletionUsage? usage = null) =>
        Answering(new ResultMessage(content), usage);

    public static DaprConversationClient Answering(ResultMessage message, CompletionUsage? usage = null)
    {
        // DaprConversationClient is abstract but has no parameterless constructor.
        var client = Substitute.For<DaprConversationClient>(
            Substitute.For<DaprGrpc.DaprClient>(), new HttpClient(), null);
        client.ConverseAsync(
                Arg.Any<IReadOnlyList<ConversationInput>>(),
                Arg.Any<ConversationOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(new ConversationResponse(
                [new ConversationResponseResult([new ConversationResultChoice(null, 0, message)]) { Usage = usage }],
                ConversationId: "conv-1"));
        return client;
    }
}
