namespace Korvi;

// Only the public watch ID crosses the browser boundary. Time offsets, lists,
// expiring media links and credentials are never part of the saved source.
static class YouTubeSource
{
    const string Prefix="https://www.youtube.com/watch?v=";

    internal static string Id(string url){
        if(url.Length!=Prefix.Length+11 || !url.StartsWith(Prefix,StringComparison.Ordinal) ||
           url.AsSpan(Prefix.Length).ContainsAnyExcept("0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ-_"))
            throw new InvalidDataException("Only public HTTPS links are accepted");
        return url[Prefix.Length..];
    }

    internal static void Validate(string url,string? name,string format){
        Id(url);
        if(string.IsNullOrWhiteSpace(name) || name.Length<=4 ||
           !name.EndsWith("."+format,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Unsafe filename");
        Guard.Payload(name);
    }
}
