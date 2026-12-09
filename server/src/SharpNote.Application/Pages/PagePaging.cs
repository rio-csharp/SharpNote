namespace SharpNote.Application.Pages;

public static class PagePaging
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
    public const int MaxPage = 10_000;

    public static int Skip(int page, int pageSize) => (page - 1) * pageSize;
}
