using KeePassBridge;
using System.Text.Json;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Security;
using System.IO;

var failures = 0;
void Test(string name, Action test) { try { test(); Console.WriteLine("PASS " + name); } catch { failures++; Console.WriteLine("FAIL " + name); } }
void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new Exception(); }
Test("SecureString transfer preserves Unicode without a managed password copy in production",()=> {
    using var secure=new SecureString();
    foreach(char ch in "Synthetic-Юникод-7!") secure.AppendChar(ch);
    secure.MakeReadOnly();
    using var secret=Secret.FromSecureString(secure);
    var bytes=secret.EncodeLine();
    try { if(Encoding.UTF8.GetString(bytes)!="Synthetic-Юникод-7!\n") throw new Exception(); }
    finally { CryptographicOperations.ZeroMemory(bytes); }
});
Test("SecureString rejects multiline password before CLI transport",()=> {
    using var secure=new SecureString(); secure.AppendChar('a'); secure.AppendChar('\n');
    Reject(()=> { using var secret=Secret.FromSecureString(secure); });
});
Test("SecureString rejects empty password",()=> {
    using var secure=new SecureString(); Reject(()=> { using var secret=Secret.FromSecureString(secure); });
});
Test("native prompt prefill is KeePass with an empty password", () => {
    using var packed=NativePrompt.DefaultCredentials();
    using var user=new Secret(512); using var domain=new Secret(512); using var password=new Secret(512);
    uint us=256,ds=256,ps=256;
    if(!NativePrompt.CredUnPackAuthenticationBufferW(0,packed.Pointer,(uint)packed.Capacity,user.Pointer,ref us,domain.Pointer,ref ds,password.Pointer,ref ps)) throw new Exception();
    if(Marshal.PtrToStringUni(user.Pointer)!="KeePass" || Marshal.ReadInt16(password.Pointer)!=0) throw new Exception();
});
Test("reject credential export", () => Reject(() => Policy.Validate(new Operation { Op="export", Path="/" })));
Test("reject raw CLI arguments", () => Reject(() => Policy.Parse("{\"database\":\"C:\\\\test.kdbx\",\"actions\":[],\"password\":\"canary\"}")));
Test("reject option injection", () => Reject(() => Policy.Validate(new Operation { Op="mv", Path="-p", Target="/Social" })));
Test("reject misleading multiline metadata", () => Reject(() => Policy.Validate(new Operation { Op="mkdir", Path="/A\nB" })));
Test("require rename title", () => Reject(() => Policy.Validate(new Operation { Op="rename", Path="/a" })));
Test("allow group creation", () => Policy.Validate(new Operation { Op="mkdir", Path="/Social/Discord" }));
Test("reject irrelevant parameters", () => Reject(() => Policy.Validate(new Operation { Op="ls", Path="/", Title="unused" })));
Test("freeze request against later file edits", () => { var r=Policy.Parse("{\"database\":\"C:\\\\test.kdbx\",\"actions\":[{\"op\":\"ls\",\"path\":\"/\"}]}"); if(r.Actions.Length!=1) throw new Exception(); });
Test("reject unknown operation case", () => Reject(() => Policy.Validate(new Operation { Op="SHOW", Path="/a" })));
Test("reject UNC database", () => Reject(() => Policy.Validate(new Request { Database=@"\\server\share\a.kdbx", Actions=[new(){Op="ls"}] })));
Test("reject empty batch", () => Reject(() => Policy.Validate(new Request { Database=@"C:\a.kdbx" })));
Test("reject oversized batch", () => Reject(() => Policy.Validate(new Request { Database=@"C:\a.kdbx", Actions=Enumerable.Repeat(new Operation { Op="ls" },51).ToArray() })));
Test("reject bidirectional display spoof", () => Reject(() => Policy.Validate(new Operation { Op="mkdir", Path="/a\u202Eb" })));

// Public synthetic fixture password. Never use a real database in these tests.
const string canary="Synthetic-ONLY-пароль-7!";
Secret MakeSecret(string value)
{
    var secret=new Secret((value.Length+1)*2);
    Marshal.Copy(value.ToCharArray(),0,secret.Pointer,value.Length);
    return secret;
}
var cliPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"KeePassXC","keepassxc-cli.exe");
if(!File.Exists(cliPath)) { Console.WriteLine("FAIL integration prerequisite: KeePassXC CLI missing"); failures++; }
else
{
    var directory=Path.Combine(Path.GetTempPath(),"keepass-bridge-test-"+Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(directory);
    var database=Path.Combine(directory,"fixture.kdbx");
    try
    {
        var start=new ProcessStartInfo(cliPath) { UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false) };
        foreach(var arg in new[]{"db-create","-p",database}) start.ArgumentList.Add(arg);
        using(var process=Process.Start(start)!)
        {
            var output=process.StandardOutput.ReadToEndAsync(); var error=process.StandardError.ReadToEndAsync();
            process.StandardInput.WriteLine(canary); process.StandardInput.WriteLine(canary); process.StandardInput.Close();
            if(!process.WaitForExit(30000)) { process.Kill(true); throw new Exception("Fixture creation timeout"); }
            Task.WhenAll(output,error).GetAwaiter().GetResult();
            if(process.ExitCode!=0) throw new Exception("Fixture creation failed");
        }
        var cli=new Cli(cliPath);
        using var secret=MakeSecret(canary);
        Test("UTF8 secret transport",()=> { var bytes=secret.EncodeLine(); try { if(Encoding.UTF8.GetString(bytes)!=canary+"\n") throw new Exception(); } finally { CryptographicOperations.ZeroMemory(bytes); } });
        Test("reject newline password",()=> { using var s=MakeSecret("a\nb"); Reject(()=>s.EncodeLine()); });
        Test("read-only batch does not write database",()=> {
            var old=File.ReadAllBytes(database);
            var result=Engine.Execute(new(){Database=database,Actions=[new(){Op="ls"}]},cli,secret).GetAwaiter().GetResult();
            if(result.Backup!=null || !old.SequenceEqual(File.ReadAllBytes(database))) throw new Exception();
        });
        Test("real CLI group creation, verification and backup",()=> {
            var old=File.ReadAllBytes(database);
            var result=Engine.Execute(new(){Database=database,Actions=[new(){Op="mkdir",Path="/Social"},new(){Op="mkdir",Path="/Social/Discord"},new(){Op="ls"}]},cli,secret).GetAwaiter().GetResult();
            if(result.Backup==null || !old.SequenceEqual(File.ReadAllBytes(result.Backup)) || !result.Listings.Single().Contains("Discord")) throw new Exception();
        });
        Test("failed batch rolls back all earlier mutations",()=> {
            var old=File.ReadAllBytes(database); bool failed=false;
            try { Engine.Execute(new(){Database=database,Actions=[new(){Op="mkdir",Path="/Temporary"},new(){Op="mv",Path="/DoesNotExist",Target="/Social"}]},cli,secret).GetAwaiter().GetResult(); }
            catch(InvalidOperationException ex) { failed=true; if(ex.Message.Contains(canary)) throw new Exception(); }
            if(!failed || !old.SequenceEqual(File.ReadAllBytes(database)) || Directory.GetFiles(directory,"*.working.kdbx").Length!=0) throw new Exception();
        });
        Test("wrong password fails without database mutation or disclosure",()=> {
            var old=File.ReadAllBytes(database); using var wrong=MakeSecret("wrong-secret-canary"); bool failed=false;
            try { Engine.Execute(new(){Database=database,Actions=[new(){Op="mkdir",Path="/Never"}]},cli,wrong).GetAwaiter().GetResult(); }
            catch(InvalidOperationException ex) { failed=true; if(ex.Message.Contains("wrong-secret-canary")) throw new Exception(); }
            if(!failed || !old.SequenceEqual(File.ReadAllBytes(database))) throw new Exception();
        });
        Test("entry rename and move preserve stored password",()=> {
            cli.Run("add",database,["-g","/Social/Test Entry"],secret).GetAwaiter().GetResult();
            string old=cli.Run("show",database,["-s","-a","Password","/Social/Test Entry"],secret,true).GetAwaiter().GetResult();
            Engine.Execute(new(){Database=database,Actions=[new(){Op="rename",Path="/Social/Test Entry",Title="Renamed Entry"},new(){Op="mv",Path="/Social/Renamed Entry",Target="/Social/Discord"}]},cli,secret).GetAwaiter().GetResult();
            string after=cli.Run("show",database,["-s","-a","Password","/Social/Discord/Renamed Entry"],secret,true).GetAwaiter().GetResult();
            if(old!=after || string.IsNullOrWhiteSpace(after)) throw new Exception();
        });
    }
    catch { failures++; Console.WriteLine("FAIL integration fixture setup"); }
    finally { Directory.Delete(directory,true); }
}
Environment.ExitCode=failures==0 ? 0 : 1;
