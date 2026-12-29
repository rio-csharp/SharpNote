using System.ComponentModel;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Server;

namespace SharpNote.Host.Mcp.Prompts;

[McpServerPromptType]
public sealed class SharpNoteMcpPrompts
{
    [McpServerPrompt(Name = "summarize_page")]
    [Description("Read a SharpNote page and produce a concise structured summary with key takeaways.")]
    public static ChatMessage SummarizePage([Description("ID of the page to summarize.")] Guid pageId) =>
        new(
            ChatRole.User,
            $"Use `get_page` and `export_page_markdown` for page `{pageId}`, then summarize its main points, decisions, and open action items clearly."
        );

    [McpServerPrompt(Name = "summarize_notebook")]
    [Description("Inspect a notebook's page tree and summarize its structure and key content.")]
    public static ChatMessage SummarizeNotebook([Description("ID of the notebook to summarize.")] Guid notebookId) =>
        new(
            ChatRole.User,
            $"Use `get_notebook` and `get_notebook_page_tree` for notebook `{notebookId}`. Read the most relevant pages with `export_page_markdown` and produce a clear overview of the notebook."
        );

    [McpServerPrompt(Name = "draft_structured_note")]
    [Description("Draft a well-structured Markdown note on a topic and save it into a SharpNote notebook.")]
    public static ChatMessage DraftStructuredNote(
        [Description("Target notebook ID.")] Guid notebookId,
        [Description("Topic or title for the new note.")] string topic,
        [Description("Optional rough notes or requirements to include.")] string? notes = null
    )
    {
        var extra = string.IsNullOrWhiteSpace(notes) ? string.Empty : $"\n\nSource notes:\n{notes}";
        return new(
            ChatRole.User,
            $"Create a new page titled \"{topic}\" in notebook `{notebookId}` using `create_page`, then write a clean, well-structured Markdown document into it using `import_page_markdown` (mode='replace'). Use ```mermaid fenced code blocks for flowcharts or diagrams and ```tree fenced code blocks for directory structures when helpful.{extra}"
        );
    }

    [McpServerPrompt(Name = "search_and_answer")]
    [Description("Search across SharpNote notes and answer a question grounded in the matching pages.")]
    public static ChatMessage SearchAndAnswer([Description("Question to answer from the user's notes.")] string question) =>
        new(
            ChatRole.User,
            $"Use `search_notes` to find relevant pages for: \"{question}\". Read the top matching pages with `export_page_markdown`, then answer the question citing the page titles and IDs you used."
        );
}
