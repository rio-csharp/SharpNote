namespace SharpNote.Domain.Identity;

public enum PersonalAccessTokenScope
{
    ReadOnly,
    ReadWrite,
}

public static class PersonalAccessTokenScopeExtensions
{
    extension(PersonalAccessTokenScope scope)
    {
        public bool Grants(PersonalAccessTokenScope requiredScope) => scope >= requiredScope;
    }
}
