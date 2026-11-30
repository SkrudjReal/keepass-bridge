using System.Text.Json;
using System.Text.Json.Serialization;
namespace KeePassBridge;
internal sealed record Operation { public string Op { get; init; }=""; public string Path { get; init; }="/"; public string? Target { get; init; } public string? Title { get; init; } }
internal sealed record Request { public string Database { get; init; }=""; public Operation[] Actions { get; init; }=[]; }
internal static class Policy
{
    internal static Request Parse(string json)
    {
        try { return JsonSerializer.Deserialize<Request>(json, new JsonSerializerOptions { PropertyNamingPolicy=JsonNamingPolicy.CamelCase, UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow }) ?? throw new InvalidDataException(); }
        catch (JsonException) { throw new InvalidDataException("Invalid request schema."); }
    }
    internal static void Text(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length>1024 || text.StartsWith('-') || text.Any(c=>char.IsControl(c) || char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))
            throw new InvalidDataException("Invalid metadata or option-like value.");
    }
    internal static void Validate(Operation op)
    {
        Text(op.Path);
        switch(op.Op)
        {
            case "ls": case "mkdir":
                if(op.Target!=null || op.Title!=null) throw new InvalidDataException();
                break;
            case "mv":
                Text(op.Target);
                if(op.Title!=null) throw new InvalidDataException();
                break;
            case "rename":
                Text(op.Title);
                if(op.Target!=null) throw new InvalidDataException();
                break;
            default: throw new InvalidDataException("Operation not allowed.");
        }
    }
    internal static void Validate(Request request)
    {
        Text(request.Database);
        if(!System.IO.Path.IsPathFullyQualified(request.Database) || request.Database.StartsWith(@"\\") || !request.Database.EndsWith(".kdbx",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Use an absolute local .kdbx path.");
        if(request.Actions is null || request.Actions.Length is <1 or >50) throw new InvalidDataException("Expected 1–50 actions.");
        foreach(var action in request.Actions) { if(action is null) throw new InvalidDataException(); Validate(action); }
    }
}
