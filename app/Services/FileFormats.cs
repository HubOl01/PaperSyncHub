using System.IO;

namespace app.Services;

public static class FileFormats
{
    public static bool IsText(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".md" or ".markdown" or ".tex" or ".txt" or ".py" or ".csv" or ".tsv" or ".svg" or
        ".json" or ".jsonl" or ".xml" or ".yaml" or ".yml" or ".toml" or ".ini" or ".log" or
        ".bib" or ".rst" or ".html" or ".htm" or ".css" or ".js" or ".sql" or ".r";

    public static bool IsImage(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp" or ".gif" or ".ico";
}
