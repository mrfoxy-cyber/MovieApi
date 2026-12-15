namespace MovieAPI.Core.Models;

// SQL Server nvarchar and string.Length both count UTF-16 code units.
public static class TextLimits
{
    public const int Synopsis = 5_000;
    public const int ReviewComment = 2_000;
    public const int PersonName = 100;
    public const int StageName = 200;
    public const int GenreName = 100;
    public const int LanguageName = 100;
    public const int CurrencyCode = 3;
}
