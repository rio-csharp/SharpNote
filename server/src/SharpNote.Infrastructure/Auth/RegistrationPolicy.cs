using Microsoft.Extensions.Options;
using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Infrastructure.Auth;

internal sealed class RegistrationPolicy(IOptions<AuthOptions> options) : IRegistrationPolicy
{
    public bool AllowsNewUsers => options.Value.RegistrationEnabled;
}
