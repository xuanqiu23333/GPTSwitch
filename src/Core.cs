using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Management;
using System.Text.RegularExpressions;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace Switcher {
public class Profile {
    public string Id = Guid.NewGuid().ToString("N"), Name="", Email="", Plan="", Note="", Tags="", Home="";
    public string BaseUrl="",ProtectedKey="",ApiModel="";
    public string[] Catalog=new string[0];
    [ScriptIgnore] public bool IsApi {get{return !String.IsNullOrEmpty(BaseUrl);}}
    [ScriptIgnore] public string Subtitle {get{return IsApi?ApiModel:Email;}}
    public long Last;
    [ScriptIgnore] public string State="待检查";
    [ScriptIgnore] public Limits Usage=new Limits();
    [ScriptIgnore] public int ConfirmedPid;
    [ScriptIgnore] public string Title {get{return !String.IsNullOrWhiteSpace(Name)?Name:(!String.IsNullOrEmpty(Email)?Email.Split('@')[0]:"未命名账号");}}
    [ScriptIgnore] public string Data {get{return Path.Combine(Home,"ui");}}
    public bool Matches(string email){return !String.IsNullOrEmpty(email) && String.Equals(Email,email.Trim(),StringComparison.OrdinalIgnoreCase);}
    public bool Search(string q){return (Title+" "+Subtitle+" "+BaseUrl+" "+Note+" "+Tags+" "+Plan).IndexOf(q.Trim(),StringComparison.OrdinalIgnoreCase)>=0;}
}
public class Entry {public string Id,Title,Result; public long When;}
public class Model {
    public List<Profile> Accounts=new List<Profile>();
    public List<Entry> History=new List<Entry>();
    public string Selected="", Favorite="", Hotkeys="Ctrl+Alt+G,Ctrl+Alt+S,Ctrl+Alt+1,Ctrl+Alt+2,Ctrl+Alt+3,Ctrl+Alt+4,Ctrl+Alt+5,Ctrl+Alt+6,Ctrl+Alt+7,Ctrl+Alt+8,Ctrl+Alt+9";
    public bool Dark, Tray=true, Keys=true, Discover=true;
    [ScriptIgnore] public Profile Current {get{return Accounts.Find(x=>x.Id==Selected)??Accounts.Find(x=>x.Id==Favorite)??Accounts.FirstOrDefault();}}
    public void Log(Profile a,string result) {
        History.Insert(0,new Entry{Id=a.Id,Title=a.Title,When=DateTime.Now.Ticks,Result=result});
        if(History.Count>500) History.RemoveRange(500,History.Count-500);
    }
    public void Remove(Profile a) {
        Accounts.Remove(a);
        if(Selected==a.Id)Selected="";
        if(Favorite==a.Id)Favorite="";
    }
    public bool Duplicate(Profile a) {return Accounts.Any(x=>x!=a&&x.Matches(a.Email));}
    public void Commit(Profile a,string result,Action<Model> save) {
        string old=Selected; long last=a.Last;
        var history=new List<Entry>(History);
        try { Selected=a.Id; a.Last=DateTime.Now.Ticks; Log(a,result); save(this); }
        catch {Selected=old;a.Last=last;History=history;throw;}
    }
}
static class Store {
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
    static extern bool MoveFileEx(string from,string to,int flags);
    internal static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static string Root=Path.Combine(Local,"GPTSwitch","Manager");
    internal static string FileName {get{return Path.Combine(Root,"profiles.json");}}
    internal static string DefaultHome=Path.GetFullPath(Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"));
    internal static string NewHome(){return Path.Combine(Local,"GPTSwitch","p",Guid.NewGuid().ToString("N").Substring(0,12));}
    internal static Model Load(){
        if(!File.Exists(FileName))return new Model();
        var m=new JavaScriptSerializer().Deserialize<Model>(File.ReadAllText(FileName));
        if(m==null||m.Accounts==null||m.History==null||m.Accounts.Any(x=>x==null||String.IsNullOrEmpty(x.Home)||!Path.IsPathRooted(x.Home)))throw new InvalidDataException();
        return m;
    }
    internal static void Save(Model m){
        Directory.CreateDirectory(Root);
        string file=FileName,temp=file+".new";
        File.WriteAllText(temp,new JavaScriptSerializer().Serialize(m),new UTF8Encoding(false));
        if(File.Exists(file))File.Copy(file,file+".bak",true);
        if(!MoveFileEx(temp,file,9))throw new IOException("保存失败");
    }
    internal static IEnumerable<Profile> Candidates(){
        yield return new Profile{Name="原有账号",Home=DefaultHome};
    }
}
public class Limits {
    public class Window {public double Left; public long Reset;}
    public Window Five,Week;
    public DateTime Updated;
    internal static Limits Parse(Map result){
        var v=new Limits();
        var keyed=Rpc.Get(result,"rateLimitsByLimitId") as Map;
        var r=Rpc.Get(keyed,"codex") as Map??Rpc.Get(result,"rateLimits") as Map;
        if(r==null)return v;
        foreach(string key in new[]{"primary","secondary"}){
            var w=Rpc.Get(r,key) as Map;
            if(w==null||Rpc.Get(w,"usedPercent")==null)continue;
            double used=Convert.ToDouble(w["usedPercent"]);
            if(used<0||used>100||Double.IsNaN(used))continue;
            int minutes=Convert.ToInt32(Rpc.Get(w,"windowDurationMins"));
            var window=new Window{Left=100-used,Reset=Convert.ToInt64(Rpc.Get(w,"resetsAt"))};
            if(minutes==300)v.Five=window;
            if(minutes==10080)v.Week=window;
        }
        if(v.Five!=null||v.Week!=null)v.Updated=DateTime.Now;
        return v;
    }
}
class Identity {
    public string Email="",Plan="",State="检查失败";
    public Limits Usage=new Limits();
    public bool Ready {get{return State=="已配置"||State=="本机已登录"||State=="已登录";}}
    public bool Apply(Profile a){
        if(Ready&&a.Email!=""&&!a.Matches(Email)){a.State="邮箱不符";a.Usage=new Limits();return false;}
        a.State=State; a.Usage=Usage;
        if(!Ready)return false;
        a.Email=Email;
        if(Plan!=""&&Plan!="unknown")a.Plan=Plan;
        return true;
    }
}
// Only allow-listed fields reach the model. Never forward diagnostics or arbitrary JSON to the UI.
class Rpc: IDisposable {
    Process proc;
    int seq;
    JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=4*1024*1024};
    internal static object Get(Map m,string k){object v;return m!=null&&m.TryGetValue(k,out v)?v:null;}
    internal string Provider;
    public Rpc(Profile a,bool experimental=false){
        Provider=a.IsApi?Gateway.Provider:"openai";
        proc=Codex.Background(a,"app-server --stdio");
        try{
        var hello=Call("initialize",new { clientInfo=new {name="gptswitch",version="2.2.0"},capabilities=new {experimentalApi=experimental} });
        if(!Codex.Same(Convert.ToString(Get(hello,"codexHome")),a.Home)){
            Dispose();throw new InvalidDataException();
        }
        Write(new {method="initialized",@params=new {}});
        }catch{Dispose();throw;}
    }
    void Write(object value){
        // A Windows console code page may be unable to encode project paths or Chinese titles.
        var bytes=Encoding.UTF8.GetBytes(json.Serialize(value)+"\n");
        var input=proc.StandardInput.BaseStream;
        input.Write(bytes,0,bytes.Length);input.Flush();
    }
    public Map Call(string name,object args){
        Write(new {id=++seq,method=name,@params=args});
        var sw=Stopwatch.StartNew();
        while(sw.ElapsedMilliseconds<13000){
            var data=proc.StandardOutput.ReadLineAsync();
            if(!data.Wait(Math.Max(1,13000-(int)sw.ElapsedMilliseconds))) throw new TimeoutException();
            if(data.Result==null)throw new EndOfStreamException();
            var msg=json.Deserialize<Map>(data.Result);
            if(Get(msg,"method")!=null||Convert.ToString(Get(msg,"id"))!=seq.ToString())continue;
            var error=Get(msg,"error") as Map;
            if(error!=null){
                string reason=Convert.ToString(Get(error,"message"));
                if(Regex.IsMatch(reason,@"(?i)\b401\b|refresh_token_(expired|reused|invalidated)|token_expired|sign in again|not authenticated"))throw new UnauthorizedAccessException();
                throw new InvalidOperationException();
            }
            return Get(msg,"result") as Map;
        }
        throw new TimeoutException();
    }
    public void Dispose(){
        if(proc==null)return;
        try{proc.StandardInput.Close();proc.WaitForExit(1200);}catch{}
        proc.Dispose();proc=null;
    }
}
static class Codex {
    internal static string Cli=FindCli();
    internal static string Alias=Path.Combine(Store.Local,@"Microsoft\WindowsApps\chatgpt-desktop.exe");
    static string FindCli(){
        var paths=new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"npm")}.Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(';'));
        foreach(string path in paths)try{
            string dir=path.Trim('"',' ');
            if(!Path.IsPathRooted(dir))continue;
            foreach(string n in new[]{"codex.cmd","codex.exe"}){
                string f=Path.Combine(dir,n);if(File.Exists(f))return f;
            }
        }catch{}
        return "";
    }
    internal static bool Same(string x,string y){
        return !String.IsNullOrEmpty(x)&&!String.IsNullOrEmpty(y)&&String.Equals(Path.GetFullPath(x).TrimEnd('\\'),Path.GetFullPath(y).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);
    }
    internal static ProcessStartInfo StartInfo(Profile a,string args,bool quiet,bool desktop){
        if(!Directory.Exists(a.Home))throw new DirectoryNotFoundException();
        var p=new ProcessStartInfo{UseShellExecute=false,CreateNoWindow=quiet,WorkingDirectory=quiet?a.Home:Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)};
        foreach(string k in new[]{"OPENAI_API_KEY","CODEX_API_KEY","CODEX_ACCESS_TOKEN","CODEX_AUTH_TOKEN","CODEX_THREAD_ID","CODEX_SESSION_ID","CODEX_INTERNAL_ORIGINATOR_OVERRIDE","CODEX_APP_TOOLS_PIPE_PATH","CODEX_APP_RUNTIME_CLI_PATH","CODEX_MCP_PARENT_BINDING","CODEX_MCP_PARENT_PID","CODEX_CI"})p.EnvironmentVariables.Remove(k);
        p.EnvironmentVariables["CODEX_HOME"]=a.Home;
        p.EnvironmentVariables.Remove(Gateway.Variable);
        if(a.IsApi){
            foreach(string variable in p.EnvironmentVariables.Keys.Cast<string>().ToArray())
                if(variable.StartsWith("OPENAI_",StringComparison.OrdinalIgnoreCase)||variable.StartsWith("CHATGPT_",StringComparison.OrdinalIgnoreCase)||variable.StartsWith("CODEX_",StringComparison.OrdinalIgnoreCase)&&variable!="CODEX_HOME")
                    p.EnvironmentVariables.Remove(variable);
            if(!quiet)p.EnvironmentVariables[Gateway.Variable]=Gateway.Key(a);
        }
        if(desktop){
            p.FileName=Alias;
            if(!Same(a.Home,Store.DefaultHome))p.Arguments="--user-data-dir=\""+a.Data+"\"";
        } else {
            if(!File.Exists(Cli))throw new FileNotFoundException();
            // Local checks can use the engine from the same npm installation without launching Node.
            var native=Path.Combine(Path.GetDirectoryName(Cli),@"node_modules\@openai\codex\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin\codex.exe");
            if(quiet&&args!="login"&&Cli.EndsWith(".cmd",StringComparison.OrdinalIgnoreCase)&&File.Exists(native)){
                p.FileName=native;p.Arguments=args;
            }else if(Cli.EndsWith(".cmd",StringComparison.OrdinalIgnoreCase)){
                p.FileName=Path.Combine(Environment.SystemDirectory,"cmd.exe");
                p.EnvironmentVariables["GPTSWITCH_CLI"]=Cli;
                p.Arguments="/d /v:off /s /c \"\"%GPTSWITCH_CLI%\" "+args+"\"";
            }else{p.FileName=Cli;p.Arguments=args;}
        }
        if(quiet){
            p.RedirectStandardInput=p.RedirectStandardOutput=p.RedirectStandardError=true;
            p.StandardOutputEncoding=Encoding.UTF8;
            p.StandardErrorEncoding=Encoding.UTF8;
        }
        return p;
    }
    internal static Process Background(Profile a,string args){
        var p=Process.Start(StartInfo(a,args,true,false));
        p.BeginErrorReadLine();
        return p;
    }
    internal static bool Status(Profile a){
        using(var p=Background(a,"login status")){
            p.StandardInput.Close();p.BeginOutputReadLine();
            if(!p.WaitForExit(10000))throw new TimeoutException();
            return p.ExitCode==0;
        }
    }
    internal static bool Login(Profile a){
        if(a.IsApi)return false;
        // Codex opens its own official login flow. Suppress URLs, auth codes and console output.
        using(var p=Background(a,"login")){
            p.BeginOutputReadLine();
            p.WaitForExit();
            return p.ExitCode==0;
        }
    }
    internal static Identity Read(Profile a,bool limits){
        var id=new Identity();
        if(!File.Exists(Cli))return new Identity{State="找不到 CLI"};
        if(!Directory.Exists(a.Home))return new Identity{State="目录不可用"};
        try{
            if(a.IsApi)return Gateway.Read(a);
            var status=Task.Run(()=>{try{return Status(a);}catch{return false;}});
            using(var rpc=new Rpc(a)){
                var info=rpc.Call("account/read",new {refreshToken=false});
                if(info==null||!info.ContainsKey("account"))return id;
                var account=info["account"] as Map;
                if(account==null)return new Identity{State=a.Email==""?"待授权":"需重新授权"};
                if(Convert.ToString(Rpc.Get(account,"type"))!="chatgpt")return new Identity{State="非 ChatGPT 登录"};
                id.Email=Convert.ToString(Rpc.Get(account,"email")).Trim();
                id.Plan=Convert.ToString(Rpc.Get(account,"planType"));
                if(!status.Result||!id.Email.Contains("@"))return new Identity{State="身份未确认"};
                id.State="本机已登录";
                if(limits)try{
                    var data=rpc.Call("account/rateLimits/read",new {});
                    if(data!=null){id.Usage=Limits.Parse(data);id.State="已登录";}
                }catch(UnauthorizedAccessException){throw;}catch{}
            }
        }catch(UnauthorizedAccessException){id.State="需重新授权";}
        catch(TimeoutException){id.State="检查超时";}
        catch{ id.State="检查失败"; }
        return id;
    }
    internal static void Terminal(Profile a){
        var p=StartInfo(a,"--no-daemon",false,false);
        using(Process.Start(p)){}
    }

    internal static bool DesktopRunning(){
        return Process.GetProcessesByName("ChatGPT").Length>0 || Process.GetProcessesByName("Codex").Any(p=>IsDesktop(p));
    }
    static bool IsDesktop(Process p){try{return p.MainModule.FileName.IndexOf("WindowsApps\\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0;}catch{return false;}}
    internal static int DesktopPid(Profile a){return DesktopPids(new[]{a})[a.Id];}
    internal static Dictionary<string,int> DesktopPids(IEnumerable<Profile> profiles){
        var accounts=profiles.ToArray();
        var found=accounts.ToDictionary(x=>x.Id,x=>0);
        try{
            using(var q=new ManagementObjectSearcher("SELECT ProcessId,CommandLine,ExecutablePath FROM Win32_Process WHERE Name='ChatGPT.exe'")){
                foreach(ManagementObject o in q.Get()){
                    string cmd=Convert.ToString(o["CommandLine"]);
                    if(cmd.Contains("--type=")||cmd==""||Convert.ToString(o["ExecutablePath"]).IndexOf("OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)<0)continue;
                    foreach(var a in accounts)if(Same(a.Home,Store.DefaultHome)?!cmd.Contains("--user-data-dir="):
                        Regex.IsMatch(cmd,@"--user-data-dir=""?"+Regex.Escape(a.Data)+@"(?=""|\s|$)",RegexOptions.IgnoreCase))
                        found[a.Id]=Convert.ToInt32(o["ProcessId"]);
                }
            }
        }catch{}
        return found;
    }
    internal static string Tasks(){
        string cli="未检测到独立 CLI";
        try{
            using(var q=new ManagementObjectSearcher("SELECT CommandLine,ExecutablePath FROM Win32_Process WHERE Name='codex.exe'")){
                foreach(ManagementObject o in q.Get()){
                    string cmd=Convert.ToString(o["CommandLine"]);
                    if(cmd==""){cli="CLI 状态未知";continue;}
                    if(!cmd.Contains("app-server")&&!cmd.Contains("exec-server")&&!cmd.Contains("code-mode-host")&&Convert.ToString(o["ExecutablePath"]).IndexOf("OpenAI\\Codex\\bin",StringComparison.OrdinalIgnoreCase)<0){
                        cli="检测到 CLI 进程";break;
                    }
                }
            }
        }catch{cli="CLI 状态未知";}
        return (DesktopRunning()?"Desktop 运行中":"Desktop 未运行")+"  ·  "+cli;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr handle);
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool IsIconic(IntPtr handle);
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr handle,int cmd);
    internal static int Activate(Profile a,int running=-1){
        if(running<0)running=DesktopPid(a);
        if(running!=0)try{
            using(var existing=Process.GetProcessById(running)){
                var handle=existing.MainWindowHandle;
                if(existing.ProcessName=="ChatGPT"&&handle!=IntPtr.Zero){
                    if(IsIconic(handle))ShowWindowAsync(handle,9);
                    SetForegroundWindow(handle);
                    return running;
                }
            }
        }catch(ArgumentException){}
        if(!File.Exists(Alias))throw new FileNotFoundException();
        using(var p=Process.Start(StartInfo(a,"",false,true))){
            for(int i=0;i<17;i++){
                Thread.Sleep(i<3?120:500);
                int pid=DesktopPid(a);
                if(pid>0)return pid;
                if(p.HasExited&&p.ExitCode!=0)throw new InvalidOperationException();
            }
        }
        return 0;
    }
}
}
