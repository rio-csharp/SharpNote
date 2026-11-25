using SharpNote.Domain.Notebooks;

namespace SharpNote.Domain.Tests.Notebooks;

public class NotebookSlugTests
{
    [Theory]
    [InlineData("  My-Notes  ", "my-notes")]
    [InlineData("NOTES", "notes")]
    [InlineData(null, "")]
    [InlineData("", "")]
    public void Normalize_trims_and_lowercases(string? value, string expected)
        => Assert.Equal(expected, NotebookSlug.Normalize(value));

    [Theory]
    [InlineData("notes")]
    [InlineData("notes-2")]
    [InlineData("a")]
    [InlineData("2026-notes")]
    public void Valid_slugs_are_accepted(string slug)
        => Assert.True(NotebookSlug.IsValid(slug));

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Notes")]
    [InlineData("my notes")]
    [InlineData("-notes")]
    [InlineData("notes-")]
    [InlineData("notes--two")]
    [InlineData("notes_2")]
    [InlineData("notes\n")]
    [InlineData("notes\r\n")]
    [InlineData("notes\n-2")]
    public void Invalid_slugs_are_rejected(string slug)
        => Assert.False(NotebookSlug.IsValid(slug));

    [Fact]
    public void A_slug_longer_than_the_maximum_length_is_invalid()
        => Assert.False(NotebookSlug.IsValid(new string('a', NotebookSlug.MaxLength + 1)));

    [Fact]
    public void A_slug_of_exactly_the_maximum_length_is_valid()
        => Assert.True(NotebookSlug.IsValid(new string('a', NotebookSlug.MaxLength)));
}
