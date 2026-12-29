using System.ComponentModel;
using SharpNote.Application.Auth.Profile;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pronunciations.GetWordPronunciation;
using SharpNote.Application.Pronunciations.GetWordPronunciations;
using SharpNote.Application.Search;

namespace SharpNote.Application.Tools;

[SharpNoteToolType]
public sealed class ProfileAndSearchTools(ISender sender)
{
    [SharpNoteTool(Name = "get_current_user", ReadOnly = true, Idempotent = true)]
    [Description("Get the authenticated SharpNote user's profile (id, userName, displayName, email).")]
    public async Task<string> GetCurrentUser(CancellationToken cancellationToken) =>
        ToolExecution.UnwrapToJson(await sender.Send(new GetCurrentUserQuery(), cancellationToken));

    [SharpNoteTool(Name = "search_notes", ReadOnly = true, Idempotent = true)]
    [Description("Full-text search across accessible SharpNote page titles and block content.")]
    public async Task<string> SearchNotes(
        [Description("Search query text.")] string query,
        [Description("Optional notebook ID to scope the search.")] Guid? notebookId = null,
        [Description("Maximum number of results to return (default 20).")] int limit = SearchNotesQuery.DefaultLimit,
        [Description("Optional access code for a private notebook.")] string? accessCode = null,
        CancellationToken cancellationToken = default
    ) => ToolExecution.UnwrapToJson(await sender.Send(new SearchNotesQuery(query, notebookId, accessCode, limit), cancellationToken));

    [SharpNoteTool(Name = "lookup_word_pronunciation", ReadOnly = true, Idempotent = true)]
    [Description("Look up an English word's phonetic transcription and persistent pronunciation audio URL.")]
    public async Task<string> LookupWordPronunciation(
        [Description("English word to look up.")] string word,
        CancellationToken cancellationToken = default
    ) => ToolExecution.UnwrapToJson(await sender.Send(new GetWordPronunciationQuery(word), cancellationToken));

    [SharpNoteTool(Name = "lookup_word_pronunciations", ReadOnly = true, Idempotent = true)]
    [Description(
        "Look up phonetic transcriptions, definitions, and persistent pronunciation audio URLs for multiple English words in a single call (up to 50 unique words; deduplicated, partial failures do not abort the batch; each uncached word consumes 1 daily dictionary quota unit). Set includeDefinitions to false when you only need phonetics and audio URLs."
    )]
    public async Task<string> LookupWordPronunciations(
        [Description("English words to look up (1 to 50 unique words).")] string[] words,
        [Description(
            "Whether to include dictionary definitions in each result (default true; set false to omit definitions and reduce output size)."
        )]
            bool includeDefinitions = true,
        CancellationToken cancellationToken = default
    ) => ToolExecution.UnwrapToJson(await sender.Send(new GetWordPronunciationsQuery(words, includeDefinitions), cancellationToken));
}
