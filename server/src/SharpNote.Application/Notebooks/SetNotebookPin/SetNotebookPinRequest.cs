using System.Text.Json.Serialization;

namespace SharpNote.Application.Notebooks.SetNotebookPin;

public sealed record SetNotebookPinRequest([property: JsonRequired] bool IsPinned);
