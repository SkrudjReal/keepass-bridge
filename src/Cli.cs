using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
namespace KeePassBridge;

internal sealed class Cli
{
    private readonly string path;
    private readonly byte[] hash;
    internal Cli(string path) { this.path=path; hash=SHA256.HashData(File.ReadAllBytes(path)); }
    internal string Fingerprint => Convert.ToHexString(hash);
    internal async Task<string> Run(string command,string database,IEnumerable<string> arguments,Secret password,bool returnOutput=false,CancellationToken batchToken=default)
    {
        if(!CryptographicOperations.FixedTimeEquals(hash,SHA256.HashData(File.ReadAllBytes(path)))) throw new InvalidOperationException("CLI changed since review.");
        var start=new ProcessStartInfo(path) { UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8 };
        start.ArgumentList.Add(command); start.ArgumentList.Add("-q");
        start.ArgumentList.Add(database);
        foreach(var arg in arguments) start.ArgumentList.Add(arg);
        // Do not give the child unrelated environment secrets. Keep only Windows runtime essentials.
        var essentials=new[] { "SystemRoot","WINDIR","TEMP","TMP","USERPROFILE","LOCALAPPDATA","APPDATA" }.ToDictionary(n=>n,n=>Environment.GetEnvironmentVariable(n));
        start.Environment.Clear();
        foreach(var (key,value) in essentials) if(value!=null) start.Environment[key]=value;
        start.Environment["PATH"]=Path.GetDirectoryName(path)+";"+Environment.SystemDirectory;
        using var process=new Process { StartInfo=start };
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(batchToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(60));
        if(!process.Start()) throw new InvalidOperationException("CLI start failed.");
        // Both pipes must be drained concurrently; raw errors are never forwarded to the agent.
        var stdout=Drain(process.StandardOutput,returnOutput,deadline.Token);
        var stderr=Drain(process.StandardError,false,deadline.Token);
        byte[]? bytes=null;
        try
        {
            bytes=password.EncodeLine();
            await process.StandardInput.BaseStream.WriteAsync(bytes,deadline.Token);
            await process.StandardInput.BaseStream.FlushAsync(deadline.Token);
            process.StandardInput.Close();
            CryptographicOperations.ZeroMemory(bytes); bytes=null;
            await process.WaitForExitAsync(deadline.Token);
            var output=await stdout; await stderr;
            if(process.ExitCode!=0) throw new InvalidOperationException("CLI command failed; raw diagnostic output suppressed.");
            return output;
        }
        finally
        {
            if(bytes!=null) CryptographicOperations.ZeroMemory(bytes);
            if(!process.HasExited) { process.Kill(entireProcessTree:true); await process.WaitForExitAsync(); }
            try { await Task.WhenAll(stdout,stderr); } catch { /* pipe contents remain private */ }
        }
    }
    private static async Task<string> Drain(StreamReader reader,bool keep,CancellationToken token)
    {
        var buffer=new char[4096]; var output=keep ? new StringBuilder() : null;
        long size=0;
        try
        {
            int count;
            while((count=await reader.ReadAsync(buffer,token))!=0)
            {
                size+=count;
                if(size>1024*1024) throw new InvalidOperationException("CLI output limit exceeded.");
                output?.Append(buffer,0,count); Array.Clear(buffer);
            }
            return output?.ToString() ?? "";
        }
        finally { Array.Clear(buffer); }
    }
}
