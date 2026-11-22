namespace SharpNote.Domain.Identity;

public enum RefreshTokenRevocationReason
{
    Rotated,
    LoggedOut,
    Compromised,
}
