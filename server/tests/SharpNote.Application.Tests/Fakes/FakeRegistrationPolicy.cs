using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeRegistrationPolicy : IRegistrationPolicy
{
    public bool AllowsNewUsers { get; set; } = true;
}
