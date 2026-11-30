using System.Text.Json;
namespace KeePassBridge;
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if(args is ["--version"])
            {
                Console.WriteLine("KeePassBridge "+typeof(Program).Assembly.GetName().Version!.ToString(3));
                return 0;
            }
            if(args.Length==1 && args[0] is "--prompt-test" or "--secure-prompt-test")
            {
                bool local=args[0]=="--prompt-test";
                if(!NativePrompt.Confirm("PROMPT TEST ONLY. No database access.\nPublic test password: Bridge-test-7!",local)) throw new OperationCanceledException();
                using var testSecret=local ? LocalPrompt.Ask("Тест без доступа к базе. Введи: Bridge-test-7!") : NativePrompt.Ask();
                var encoded=testSecret.EncodeLine();
                try
                {
                    bool correct=System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(encoded,"Bridge-test-7!\n"u8);
                    Console.WriteLine(correct ? "{\"status\":\"prompt-test-passed\"}" : "{\"status\":\"prompt-test-wrong-test-value\"}");
                    return correct ? 0 : 1;
                }
                finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(encoded); }
            }
            if(args.Length!=2 || args[0] is not ("--request" or "--validate"))
            {
                Console.WriteLine("KeePassBridge --request <json> | --validate <json> | --prompt-test | --secure-prompt-test\nNo password arguments. --request uses a LOCAL capture-excluded window, NOT Windows Secure Desktop.");
                return args.Length==0 ? 0 : 2;
            }
            var requestFile=Path.GetFullPath(args[1]);
            if(new FileInfo(requestFile).Length>65536) throw new InvalidDataException("Request too large.");
            var request=Policy.Parse(File.ReadAllText(requestFile));
            Policy.Validate(request);
            if(args[0]=="--validate") { Console.WriteLine("{\"status\":\"valid\"}"); return 0; }
            var cliPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"KeePassXC","keepassxc-cli.exe");
            var cli=new Cli(cliPath);
            var summary="Database: "+request.Database+"\nCLI: "+cliPath+"\nSHA256: "+cli.Fingerprint+"\n\n"+string.Join("\n",request.Actions.Select(a=>a.Op+"  "+a.Path+(a.Target==null ? "" : " → "+a.Target)+(a.Title==null ? "" : " → "+a.Title)));
            if(summary.Length>12000) throw new InvalidDataException("Batch too large for review; split it.");
            if(!NativePrompt.Confirm(summary)) throw new OperationCanceledException();
            using var password=LocalPrompt.Ask("База: "+request.Database+"\nОпераций: "+request.Actions.Length);
            var result=Engine.Execute(request,cli,password).GetAwaiter().GetResult();
            Console.WriteLine(JsonSerializer.Serialize(result,new JsonSerializerOptions { PropertyNamingPolicy=JsonNamingPolicy.CamelCase }));
            return 0;
        }
        catch(OperationCanceledException) { Console.WriteLine("{\"status\":\"cancelled-or-timeout\"}"); return 3; }
        catch(PromptException ex)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { status="prompt-failed",stage=ex.Stage,windowsCode=ex.Code }));
            return 1;
        }
        catch(Exception)
        {
            // Do not serialize exceptions, CLI output, providers' data or secret buffers.
            Console.WriteLine("{\"status\":\"failed\",\"message\":\"No successful commit reported. Check database and backups locally. Raw diagnostics suppressed.\"}");
            return 1;
        }
    }
}
