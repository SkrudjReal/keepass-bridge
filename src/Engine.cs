using System.Security.Cryptography;
namespace KeePassBridge;
internal sealed record BatchResult(string Status,int Completed,string? Backup,string[] Listings);
internal static class Engine
{
    internal static async Task<BatchResult> Execute(Request request,Cli cli,Secret password)
    {
        Policy.Validate(request);
        var db=Path.GetFullPath(request.Database);
        if(!File.Exists(db) || (File.GetAttributes(db)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Database missing or is a link.");
        // Work in the original directory to keep replacement on the same volume and inherit its ACL.
        bool writes=request.Actions.Any(a=>a.Op!="ls");
        string? candidate=writes ? Path.Combine(Path.GetDirectoryName(db)!,"."+Guid.NewGuid().ToString("N")+".working.kdbx") : null;
        var original=SHA256.HashData(await File.ReadAllBytesAsync(db));
        string working=candidate ?? db;
        if(candidate!=null) File.Copy(db,candidate,false);
        var listings=new List<string>();
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try
        {
            foreach(var action in request.Actions)
            {
                switch(action.Op)
                {
                    case "ls": listings.Add(await cli.Run("ls",working,["-R",action.Path],password,true,deadline.Token)); break;
                    case "mkdir": await cli.Run("mkdir",working,[action.Path],password,batchToken:deadline.Token); break;
                    case "mv": await cli.Run("mv",working,[action.Path,action.Target!],password,batchToken:deadline.Token); break;
                    case "rename": await cli.Run("edit",working,["-t",action.Title!,action.Path],password,batchToken:deadline.Token); break;
                }
            }
            string? backup=null;
            if(candidate!=null)
            {
                await cli.Run("db-info",candidate,[],password,batchToken:deadline.Token);
                var current=SHA256.HashData(await File.ReadAllBytesAsync(db));
                if(!CryptographicOperations.FixedTimeEquals(original,current)) throw new InvalidOperationException("Original database changed; transaction not committed.");
                backup=db+".before-bridge-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ")+"-"+Guid.NewGuid().ToString("N")+".kdbx";
                File.Replace(candidate,db,backup,false);
            }
            return new("ok",request.Actions.Length,backup,listings.ToArray());
        }
        finally { if(candidate!=null && File.Exists(candidate)) File.Delete(candidate); }
    }
}
