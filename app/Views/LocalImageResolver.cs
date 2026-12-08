using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Markdown.Avalonia.Utils;

namespace app.Views;

// Rendering a document may read its local illustrations, but must never initiate a web request.
public sealed class LocalImageResolver : IPathResolver
{
    public string? AssetPathRoot { private get; set; }
    public IEnumerable<string>? CallerAssemblyNames { set { } }

    public Task<Stream?> ResolveImageResource(string path)
    {
        Stream? stream = null;
        try
        {
            if (Uri.TryCreate(path, UriKind.Absolute, out var uri))
            {
                if (!uri.IsFile || uri.IsUnc) return Task.FromResult(stream);
                path = uri.LocalPath;
            }
            if (AssetPathRoot != null && !path.Replace('\\', '/').StartsWith("//", StringComparison.Ordinal))
            {
                var localPath = Path.GetFullPath(Path.Combine(AssetPathRoot, path));
                if (File.Exists(localPath)) stream = File.OpenRead(localPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // The Markdown renderer supplies a missing-image placeholder.
        }
        return Task.FromResult(stream);
    }
}
