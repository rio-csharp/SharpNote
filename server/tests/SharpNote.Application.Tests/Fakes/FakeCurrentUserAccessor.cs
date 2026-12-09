using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeCurrentUserAccessor : ICurrentUserAccessor
{
    public Guid? UserId { get; set; }
}
