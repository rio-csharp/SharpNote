using System.Text.Json.Serialization;

namespace SharpNote.Application.Pages.ChangePageIcon;

public sealed record ChangePageIconRequest([property: JsonRequired] string? Icon);
