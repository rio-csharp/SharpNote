namespace SharpNote.Domain.Identity;

public enum PersonalAccessTokenScope
{
    Read,
    Write,
    Manage,
}

public static class PersonalAccessTokenScopeExtensions
{
    extension(PersonalAccessTokenScope scope)
    {
        public bool Grants(PersonalAccessTokenScope requiredScope) => scope >= requiredScope;
    }
}
