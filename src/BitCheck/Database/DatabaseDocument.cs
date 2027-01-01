namespace BitCheck.Database;

public sealed class DatabaseDocument
{
    public int FormatVersion { get; set; }
    public string HashAlgorithm { get; set; } = string.Empty;
    public List<FileEntry> Entries { get; set; } = new();
}

public static class HashAlgorithms
{
    public const string XxHash64 = "XXHASH64";
    public const string XxHash3 = "XXH3-64";
}
