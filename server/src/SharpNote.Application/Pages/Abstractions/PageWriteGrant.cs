using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.Abstractions;

public sealed record PageWriteGrant(NotebookGrant NotebookGrant, Page Page);
