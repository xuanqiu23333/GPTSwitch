using System;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Linq;
using System.Threading.Tasks;
namespace Switcher {
partial class MainView {
    internal async Task InspectStartup(){
        new WindowInteropHelper(this).EnsureHandle();
        InitSystem();
        try{
            if(tray.ContextMenuStrip==null||tray.Visible)throw new Exception("Hidden tray");
            Console.WriteLine("PASS hidden WPF handle and tray menu");
            const string key="Ctrl+Alt+Shift+F23";
            if(!RegisterHotKey(hwnd,501,7,134))throw new Exception("Test hotkey unavailable");
            try{
                if(Bind(key,true)||conflict=="")throw new Exception("Conflict undetected");
            }finally{UnregisterHotKey(hwnd,501);}
            if(!Bind(key,true))throw new Exception("Hotkey registration");
            Unbind();
            if(Bind(key+","+key,true))throw new Exception("Duplicate hotkey");
            if(Bind("A",true))throw new Exception("Invalid hotkey");
            Bind("",false);
            Console.WriteLine("PASS Win32 hotkey registration, conflict, duplicate and invalid key");
            Discover();
            for(int i=0;i<450&&busy;i++)await Task.Delay(100);
            if(busy||m.Accounts.Count!=2||m.Accounts.Any(x=>x.State!="待授权")||IsVisible)throw new Exception("Unattended startup failed");
            if(File.Exists(Store.FileName))throw new Exception("Unexpected persistence");
            Console.WriteLine("PASS two empty environments, no automatic login or window");
            Edit(null);if(page!=3||editing!=null)throw new Exception("Add page");
            Go(0);if(m.Accounts.Count!=2)throw new Exception("Cancel add");
            Console.WriteLine("PASS inline add and cancel");
        }finally{ShutdownSystem();}
    }
}
class Integration {
    [STAThread]static int Main(){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        int result=1;
        string root=Path.Combine(Environment.CurrentDirectory,"tests","scratch",Guid.NewGuid().ToString("N"));
        Store.Root=root;
        var model=new Model{Discover=false,Keys=false};
        foreach(string shortName in new[]{"x","y"}){
            var dir=Directory.CreateDirectory(Path.Combine(root,shortName));
            File.WriteAllText(Path.Combine(dir.FullName,"config.toml"),"cli_auth_credentials_store = \"file\"\n[analytics]\nenabled = false\n");
            model.Accounts.Add(new Profile{Name=shortName,Home=dir.FullName});
        }
        app.Startup+=async delegate{
            try{var view=new MainView(model,true);await view.InspectStartup();result=0;}
            catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.Message+" "+e.StackTrace);}
            finally{app.Shutdown();}
        };
        app.Run();
        Directory.Delete(root,true);
        return result;
    }
}
}
