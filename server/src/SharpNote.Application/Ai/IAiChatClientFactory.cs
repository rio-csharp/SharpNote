using Microsoft.Extensions.AI;

namespace SharpNote.Application.Ai;

public interface IAiChatClientFactory
{
    IChatClient Create(string model);
}
