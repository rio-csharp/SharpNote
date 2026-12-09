namespace SharpNote.Application.Pages.MovePage;

public sealed record MovePageRequest(Guid? ParentId = null, Guid? AfterPageId = null);
