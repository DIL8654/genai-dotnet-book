using Microsoft.Extensions.AI;

namespace MeaningSearch;

/// <summary>The only thing the program needs from a chat model: messages in, text out.</summary>
public interface IChat
{
    Task<string> CompleteAsync(IReadOnlyList<Turn> messages);
}

/// <summary>The adapter to Microsoft.Extensions.AI: our turns in, <see cref="ChatMessage"/>s out.</summary>
public sealed class ChatClientAdapter(IChatClient client) : IChat
{
    public async Task<string> CompleteAsync(IReadOnlyList<Turn> messages)
    {
        List<ChatMessage> converted = messages
            .Select(t => new ChatMessage(t.Role switch { Role.System => ChatRole.System, Role.User => ChatRole.User, _ => ChatRole.Assistant }, t.Text))
            .ToList();
        return (await client.GetResponseAsync(converted)).Text;
    }
}
