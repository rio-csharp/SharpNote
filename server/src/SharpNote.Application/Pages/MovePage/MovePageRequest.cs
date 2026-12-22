using System.Text.Json.Serialization;

namespace SharpNote.Application.Pages.MovePage;

public sealed record MovePageRequest([property: JsonRequired] Guid? ParentId, [property: JsonRequired] Guid? AfterPageId);
