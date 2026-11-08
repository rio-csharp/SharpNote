namespace SharpNote.Application.Auth.Abstractions;

public enum UserSaveResult
{
    Success,
    EmailConflict,
    UserNameConflict,
}
