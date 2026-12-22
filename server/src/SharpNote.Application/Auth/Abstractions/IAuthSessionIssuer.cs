using SharpNote.Application.Auth.Shared;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Abstractions;

public interface IAuthSessionIssuer
{
    AuthSessionResponse Issue(User user);
}
