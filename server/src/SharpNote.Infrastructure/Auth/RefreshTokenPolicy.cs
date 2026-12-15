using Microsoft.Extensions.Options;
using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Infrastructure.Auth;

internal sealed class RefreshTokenPolicy(IOptions<AuthOptions> options) : IRefreshTokenPolicy
{
    public int LifetimeDays => options.Value.RefreshTokenLifetimeDays;
}
