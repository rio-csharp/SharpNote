namespace SharpNote.Application.Auth.Abstractions;

public interface ICurrentUserAccessor
{
    Guid? UserId { get; }
}
