using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Diagnostics;
using Switcher;
class CoreTests {
 static int count;
 static void Check(bool yes,string name){if(!yes)throw new Exception(name);Console.WriteLine("PASS "+name);count++;}
 static void Main(){
    string root=Path.Combine(Environment.CurrentDirectory,"tests","scratch",Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    Store.Root=root;
    try{
        var m=new Model{Discover=false};
        var a=new Profile{Home=Path.Combine(root,"A"),Name="A",Email="a@example.invalid",Tags="dev"};
        var b=new Profile{Home=Path.Combine(root,"B"),Name="B"};
        Directory.CreateDirectory(a.Home);Directory.CreateDirectory(b.Home);
        foreach(var e in new[]{a,b})File.WriteAllText(Path.Combine(e.Home,"config.toml"),"cli_auth_credentials_store = \"file\"\n[analytics]\nenabled = false\n");
        m.Accounts.Add(a);m.Accounts.Add(b);m.Favorite=b.Id;
        Check(m.Current==b&&a.Search("DEV"),"default and tag filter");
        var start=Codex.StartInfo(a,"--no-daemon",false,false);
        Check(start.EnvironmentVariables["CODEX_HOME"]==a.Home&&start.Arguments.Contains("--no-daemon"),"scoped CLI");
        Check(Codex.StartInfo(b,"",false,true).Arguments.Contains(b.Data),"scoped Desktop");
        var empty=Codex.Read(b,false);
        Check(empty.State=="待授权","empty RPC: "+empty.State);
        using(var p=Codex.Background(a,"login --with-api-key")){
            p.BeginOutputReadLine();p.StandardInput.WriteLine("offline-test-invalid");p.StandardInput.Close();
            Check(p.WaitForExit(8000)&&p.ExitCode==0,"local test fixture");
        }
        Check(Codex.Status(a)&&!Codex.Status(b)&&Codex.Status(a),"A B A real CLI status");
        var mode=Codex.Read(a,false);
        Check(mode.State=="非 ChatGPT 登录","reject API key: "+mode.State);
        Check(!new Identity{State="已登录",Email="other@example.invalid"}.Apply(a)&&a.State=="邮箱不符","wrong email blocked");
        Check(!new Identity{State="需重新授权"}.Apply(a),"expired blocked");
        b.Email=a.Email;Check(m.Duplicate(a),"dedup"); b.Email="";
        var raw=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>("{\"rateLimits\":{\"secondary\":{\"windowDurationMins\":300,\"usedPercent\":7,\"resetsAt\":123},\"primary\":{\"windowDurationMins\":10080,\"usedPercent\":88}}}");
        var limits=Limits.Parse(raw);
        Check(limits.Five.Left==93&&limits.Week.Left==12&&limits.Five.Reset==123,"quota by duration");
        Check(Limits.Parse(null).Five==null,"unavailable quota");
        Store.Save(m);m.Commit(a,"CLI",Store.Save);
        Check(Store.Load().Current.Email==a.Email&&Store.Load().History.Count==1,"atomic save and reload");
        try{m.Commit(b,"error",x=>{throw new IOException();});}catch(IOException){}
        Check(m.Current==a&&b.Last==0&&m.History.Count==1,"rollback on write failure");
        Check(!File.ReadAllText(Store.FileName).Contains("offline-test-invalid"),"metadata excludes fixture");
        m.Remove(a);Check(m.Current==b&&Codex.Status(a),"remove metadata only");
        Console.WriteLine(count+" checks passed");
    }catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.Message+" "+e.StackTrace);Environment.ExitCode=1;}
    finally{Directory.Delete(root,true);}
 }
}
