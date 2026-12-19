using System.Text.RegularExpressions;

internal static class Scope
{
    internal static bool IsValid(string? user) =>
        user is not null && Regex.IsMatch(user, @"\A[A-Za-z0-9_-]{1,64}\z", RegexOptions.CultureInvariant);

    internal static string BlobName(string user) =>
        IsValid(user) ? $"archive/{user}/note.txt" : throw new ArgumentException("Invalid username.");

    internal static string AuthorFilter(string user) =>
        IsValid(user) ? $"\"Author\" = '{user}'" : throw new ArgumentException("Invalid username.");

    internal static bool EndpointAllowed(Uri uri, bool local) => local
        ? uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback && uri.UserInfo.Length == 0
        : uri.Scheme == Uri.UriSchemeHttps && !uri.IsLoopback && uri.IsDefaultPort
          && uri.UserInfo.Length == 0 && uri.AbsolutePath == "/"
          && uri.Host.EndsWith(".blob.core.windows.net", StringComparison.OrdinalIgnoreCase);
}
