using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
namespace KeePassBridge;

// This window lives on the normal desktop. Capture exclusion is not a security boundary.
internal static class LocalPrompt
{
    internal const uint CaptureAffinity=0x11;
    [DllImport("user32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(nint window,uint affinity);
    [DllImport("user32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowDisplayAffinity(nint window,out uint affinity);

    internal static Secret Ask(string context)
    {
        Secret? result=null;
        PromptException? protectionFailure=null;
        var window=new Window {
            Title="KeePass Bridge — локальный ввод пароля",
            Width=540, SizeToContent=SizeToContent.Height, ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,
            ShowInTaskbar=true, AllowDrop=false
        };
        var panel=new StackPanel { Margin=new Thickness(24) };
        window.Content=panel;
        panel.Children.Add(new TextBlock { Text="KeePass",FontSize=22,Margin=new Thickness(0,0,0,12) });
        panel.Children.Add(new TextBlock { Text=context,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12) });
        panel.Children.Add(new TextBlock { Text="Локальное окно — НЕ Windows Secure Desktop.\nНе защищает от кейлоггера или чтения памяти вредоносом.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,16) });
        var password=new PasswordBox { MaxLength=4096,AllowDrop=false,ContextMenu=null,Padding=new Thickness(8),Margin=new Thickness(0,0,0,8) };
        panel.Children.Add(new Label { Content="_Мастер-пароль базы (не пароль Windows):",Target=password,Padding=new Thickness(0,0,0,6) });
        panel.Children.Add(password);
        // Block clipboard commands in this control, including keyboard shortcuts and command routing.
        foreach(var command in new[] { ApplicationCommands.Copy,ApplicationCommands.Cut,ApplicationCommands.Paste })
            password.CommandBindings.Add(new CommandBinding(command,(_,e)=>e.Handled=true,(_,e)=> { e.CanExecute=false; e.Handled=true; }));
        password.PreviewKeyDown+=(_,e)=> {
            if(((Keyboard.Modifiers&ModifierKeys.Control)!=0 && e.Key is Key.C or Key.X or Key.V or Key.Insert)
                || ((Keyboard.Modifiers&ModifierKeys.Shift)!=0 && e.Key is Key.Insert or Key.Delete)) e.Handled=true;
        };
        DataObject.AddPastingHandler(password,(_,e)=>e.CancelCommand());
        var status=new TextBlock { Text="Проверяется исключение окна из захвата экрана…",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,16) };
        panel.Children.Add(status);
        var buttons=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right };
        var cancel=new Button { Content="Отмена",IsCancel=true,MinWidth=90,Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,0) };
        var submit=new Button { Content="Продолжить",IsDefault=true,MinWidth=110,Padding=new Thickness(12,6,12,6),IsEnabled=false };
        buttons.Children.Add(cancel); buttons.Children.Add(submit); panel.Children.Add(buttons);
        bool protectedFromCapture=false;
        password.PasswordChanged+=(_,_)=> {
            using var copy=password.SecurePassword;
            submit.IsEnabled=protectedFromCapture && copy.Length>0;
        };
        var timeout=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMinutes(3) };
        timeout.Tick+=(_,_)=> { timeout.Stop(); window.Close(); };
        window.SourceInitialized+=(_,_)=> {
            nint handle=new WindowInteropHelper(window).Handle;
            if(!SetWindowDisplayAffinity(handle,CaptureAffinity)) protectionFailure=new PromptException("local-capture-affinity",Marshal.GetLastWin32Error());
            else if(!GetWindowDisplayAffinity(handle,out uint actual)) protectionFailure=new PromptException("local-capture-query",Marshal.GetLastWin32Error());
            else if(actual!=CaptureAffinity) protectionFailure=new PromptException("local-capture-policy",0);
            else protectedFromCapture=true;
        };
        window.Loaded+=(_,_)=> {
            if(protectionFailure!=null) { window.Close(); return; }
            status.Text="Окно исключено из поддерживаемых API захвата.\nБуфер обмена отключён. Пароль не сохраняется. Ожидание: до 3 минут.";
            password.Focus(); timeout.Start();
        };
        submit.Click+=(_,_)=> {
            if(!protectedFromCapture) return;
            try
            {
                using var copy=password.SecurePassword;
                result=Secret.FromSecureString(copy);
                password.Clear(); window.DialogResult=true;
            }
            catch(InvalidDataException) { password.Clear(); status.Text="Пароль пустой, слишком длинный или содержит неподдерживаемые символы. Повтори ввод."; }
        };
        window.Closing+=(_,_)=> { timeout.Stop(); password.Clear(); };
        try
        {
            bool? accepted=window.ShowDialog();
            if(protectionFailure!=null) throw protectionFailure;
            if(accepted!=true || result==null) throw new OperationCanceledException();
            var selected=result; result=null; return selected;
        }
        finally { timeout.Stop(); password.Clear(); result?.Dispose(); }
    }
}
