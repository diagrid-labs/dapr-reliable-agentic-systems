using Dapr.AI.Conversation;
using NSubstitute;
using DaprGrpc = Dapr.Client.Autogen.Grpc.v1.Dapr;

namespace AlienTranslator.Tests;

// A DaprConversationClient that returns a canned model answer, so the activities' parsing
// can be tested without a sidecar or an LLM.
internal static class FakeConversation
{
    public static DaprConversationClient Answering(string content, CompletionUsage? usage = null)
    {
        // DaprConversationClient is abstract but has no parameterless constructor.
        var client = Substitute.For<DaprConversationClient>(
            Substitute.For<DaprGrpc.DaprClient>(), new HttpClient(), null);
        client.ConverseAsync(
                Arg.Any<IReadOnlyList<ConversationInput>>(),
                Arg.Any<ConversationOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(new ConversationResponse(
                [
                    new ConversationResponseResult([new ConversationResultChoice(null, 0, new ResultMessage(content))])
                    {
                        Usage = usage
                    }
                ],
                ConversationId: "conv-1"));
        return client;
    }

    // What conversation.echo (the component CI uses) answers: the prompt text, not JSON.
    public const string EchoedPrompt = "Translate this Vulcan text to English:\n\nOriginal Text: Dif-tor heh smusma";
}
