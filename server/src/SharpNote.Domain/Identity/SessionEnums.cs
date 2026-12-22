namespace SharpNote.Domain.Identity;

public enum SessionType
{
    FirstParty,
    OAuth,
}

public enum SessionRevocationReason
{
    Logout,
    Compromised,
    Replaced,
    GrantRevoked,
}
