using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

public sealed record NotebookGrant(User Actor, Notebook Notebook, string OwnerUserName, string OwnerDisplayName, bool IsOwner);
