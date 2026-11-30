using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Security;
namespace KeePassBridge;

internal sealed class PromptException(string stage,int code) : Exception
{
    internal string Stage { get; }=stage;
    internal int Code { get; }=code;
}

// Our unmanaged buffers are wiped. CLI, OS pipes and credential providers have their own copies.
internal sealed unsafe class Secret : IDisposable
{
    internal nint Pointer { get; private set; }
    internal int Capacity { get; }
    private readonly bool locked;
    internal Secret(int capacity)
    {
        if(capacity is <2 or >131072) throw new InvalidDataException();
        Capacity=capacity; Pointer=Marshal.AllocHGlobal(capacity);
        new Span<byte>((void*)Pointer,capacity).Clear();
        locked=VirtualLock(Pointer,(nuint)capacity);
    }
    internal byte[] EncodeLine()
    {
        var chars=new ReadOnlySpan<char>((void*)Pointer,Capacity/2);
        int length=chars.IndexOf('\0');
        if(length<1 || chars[..length].IndexOfAny('\r','\n')>=0) throw new InvalidDataException("Password must be nonempty and single-line.");
        var bytes=GC.AllocateUninitializedArray<byte>(Encoding.UTF8.GetByteCount(chars[..length])+1,pinned:true);
        Encoding.UTF8.GetBytes(chars[..length],bytes); bytes[^1]=(byte)'\n';
        return bytes;
    }
    internal static Secret FromSecureString(SecureString value)
    {
        if(value.Length is <1 or >4096) throw new InvalidDataException("Invalid password length.");
        nint temporary=Marshal.SecureStringToGlobalAllocUnicode(value);
        try
        {
            var result=new Secret(checked((value.Length+1)*2));
            try
            {
                new ReadOnlySpan<byte>((void*)temporary,result.Capacity).CopyTo(new Span<byte>((void*)result.Pointer,result.Capacity));
                // Validate line-oriented CLI input while still in unmanaged memory.
                var chars=new ReadOnlySpan<char>((void*)result.Pointer,value.Length);
                if(chars.IndexOfAny('\r','\n')>=0 || chars.IndexOf('\0')>=0) throw new InvalidDataException("Unsupported password characters.");
                return result;
            }
            catch { result.Dispose(); throw; }
        }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(temporary); }
    }
    public void Dispose()
    {
        if(Pointer==0) return;
        CryptographicOperations.ZeroMemory(new Span<byte>((void*)Pointer,Capacity));
        if(locked) VirtualUnlock(Pointer,(nuint)Capacity);
        Marshal.FreeHGlobal(Pointer); Pointer=0;
    }
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool VirtualLock(nint address,nuint size);
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool VirtualUnlock(nint address,nuint size);
}

internal static class NativePrompt
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct Info { internal int Size; internal nint Parent; [MarshalAs(UnmanagedType.LPWStr)] internal string Message; [MarshalAs(UnmanagedType.LPWStr)] internal string Caption; internal nint Banner; }
    [DllImport("credui.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern uint CredUIPromptForWindowsCredentialsW(ref Info info,uint error,ref uint package,nint input,uint inputSize,out nint output,out uint outputSize,nint save,uint flags);
    [DllImport("credui.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)] [return:MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CredUnPackAuthenticationBufferW(uint flags,nint input,uint inputSize,nint user,ref uint userSize,nint domain,ref uint domainSize,nint password,ref uint passwordSize);
    [DllImport("credui.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredPackAuthenticationBufferW(uint flags,string username,string password,nint buffer,ref uint bufferSize);
    internal static Secret DefaultCredentials()
    {
        uint size=0;
        _=CredPackAuthenticationBufferW(0,"KeePass","",0,ref size);
        int error=Marshal.GetLastWin32Error();
        if(error!=122 || size is <2 or >131072) throw new PromptException("pack-size",error);
        var buffer=new Secret(checked((int)size));
        try
        {
            if(!CredPackAuthenticationBufferW(0,"KeePass","",buffer.Pointer,ref size)) throw new PromptException("pack",Marshal.GetLastWin32Error());
            return buffer;
        }
        catch { buffer.Dispose(); throw; }
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int MessageBoxW(nint window,string text,string caption,uint type);
    internal static bool Confirm(string summary,bool local=true) => MessageBoxW(0,summary+(local
        ? "\n\nNext: LOCAL password window (NOT Windows Secure Desktop). Enter the DATABASE master password, not your Windows password. Nothing is saved.\nCancel if you did not request this operation."
        : "\n\nNext: Windows secure-desktop credential provider. Username KeePass is prefilled. This mode is known to fail with Windows error 775 on this machine. No fallback. Nothing is saved."),"KeePass Bridge — review operation",0x00000001|0x00000030|0x00000100)==1;
    internal static Secret Ask()
    {
        var info=new Info { Size=Marshal.SizeOf<Info>(),Caption="KeePass Bridge — database password",Message="Enter the KeePass DATABASE master password. Not your Windows login. Username: KeePass. One batch only; no saving." };
        uint package=0;
        nint blob=0; uint size=0;
        try
        {
            using var input=DefaultCredentials();
            // SECURE_PROMPT only: GENERIC cannot legally be combined with it. No ordinary-desktop fallback.
            uint result=CredUIPromptForWindowsCredentialsW(ref info,0,ref package,input.Pointer,(uint)input.Capacity,out blob,out size,0,0x1000);
            if(result==1223) throw new OperationCanceledException();
            if(result!=0) throw new PromptException("secure-prompt",checked((int)result));
            uint us=0,ds=0,ps=0;
            _=CredUnPackAuthenticationBufferW(1,blob,size,0,ref us,0,ref ds,0,ref ps);
            int error=Marshal.GetLastWin32Error();
            if(error!=122) throw new PromptException("unpack-size",error);
            if(ps is <2 or >4096 || us>32768 || ds>32768) throw new PromptException("credential-size-policy",0);
            using var user=new Secret(checked((int)Math.Max(us,1)*2));
            using var domain=new Secret(checked((int)Math.Max(ds,1)*2));
            var password=new Secret(checked((int)ps*2));
            try
            {
                if(!CredUnPackAuthenticationBufferW(1,blob,size,user.Pointer,ref us,domain.Pointer,ref ds,password.Pointer,ref ps)) throw new PromptException("unpack",Marshal.GetLastWin32Error());
                return password;
            }
            catch { password.Dispose(); throw; }
        }
        finally
        {
            if(blob!=0) { Zero(blob,size); Marshal.FreeCoTaskMem(blob); }
        }
    }
    private static unsafe void Zero(nint pointer,uint size) => CryptographicOperations.ZeroMemory(new Span<byte>((void*)pointer,checked((int)size)));
}
