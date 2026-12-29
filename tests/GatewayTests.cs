using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Switcher;
class GatewayTests{
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS "+message);}
 static void Reject(Action action){try{action();}catch(ArgumentException){return;}throw new Exception("unexpected acceptance");}
 static int Main(){
    var root=Path.Combine(Environment.CurrentDirectory,"tests","scratch",Guid.NewGuid().ToString("N"));
    Store.Root=root;
    try{
        Directory.CreateDirectory(root);
        var legacy=new JavaScriptSerializer().Deserialize<Model>(@"{""Accounts"":[{""Email"":""old@example.invalid"",""Home"":""C:\\Old""}]}");
        Check(!legacy.Current.IsApi&&legacy.Current.Subtitle=="old@example.invalid","2.1 profile defaults");
        var a=new Profile{Name="test",Home=Path.Combine(root,"api"),BaseUrl="https://example.invalid/v1",ApiModel="example-chat",Plan="API"};
        var key="test-only-"+Guid.NewGuid().ToString("N");
        a.ProtectedKey=Gateway.Encrypt(a,key);
        var b=new Profile{Home=Path.Combine(root,"official")};Directory.CreateDirectory(b.Home);
        var m=new Model{Discover=false};m.Accounts.Add(b);m.Accounts.Add(a);
        Gateway.Commit(a,null,()=>Store.Save(m));
        var file=Path.Combine(a.Home,"config.toml");
        File.AppendAllText(file,"\n[analytics]\nenabled=false\n");
        string cfg=File.ReadAllText(file);
        Check(Gateway.Key(Store.Load().Accounts[1])==key&&!File.ReadAllText(Store.FileName).Contains(key)&&!cfg.Contains(key),"DPAPI round trip, no plaintext in JSON or TOML");
        Reject(()=>Gateway.KeyFor(a,"https://other.invalid/v1",""));
        string original=a.BaseUrl;a.BaseUrl="https://other.invalid/v1";
        bool failed=false;try{Gateway.Key(a);}catch(CryptographicException){failed=true;}a.BaseUrl=original;
        Check(failed,"key bound to endpoint");
        foreach(string bad in new[]{"http://host","https://host/key","https://host/v1/models","https://user:pass@host","https://host/?k=secret","https://host/\"","https://host/v1/responses"})Reject(()=>Gateway.Normalize(bad));
        Check(Gateway.Normalize("https://other.invalid/v1"+"/")=="https://other.invalid/v1"&&Gateway.Chat("example-chat")&&!Gateway.Chat("example-image")&&!Gateway.Chat("codex-auto-review")&&!Gateway.Chat("bad\nmodel"),"URL validation and model filtering");
        Check(Gateway.Models(@"{""data"":[{""id"":""a""},{""id"":""a""},{""id"":""b""},{""id"":""invalid id""}]}").Length==2&&Gateway.Models(@"{""models"":[{""slug"":""test""}]}")[0]=="test","model list schemas and sanitation");
        Check(Gateway.Completed(@"{""status"":""completed"",""output"":[{}]}")&&!Gateway.Completed(@"{""error"":{}}"),"Responses status check");
        Check(Gateway.Completed("event: response.completed\ndata: {\"type\":\"response.completed\",\"response\":{\"status\":\"completed\",\"output\":[{}]}}\n\n")&&!Gateway.Completed("data: [DONE]"),"stream completion and interrupted stream");
        var draft=new JavaScriptSerializer().Deserialize<Profile>(new JavaScriptSerializer().Serialize(a));
        draft.ApiModel="example-alt";
        try{Gateway.Commit(draft,a,()=>{throw new IOException();});}catch(IOException){}
        Check(File.ReadAllText(file)==cfg,"rollback config on failed save");
        Gateway.Commit(draft,a,()=>{m.Accounts[1]=draft;Store.Save(m);});
        Check(File.ReadAllText(file).Contains("[analytics]")&&File.ReadAllText(file).Contains("example-alt"),"edit retains extra config");
        a=draft;
        Environment.SetEnvironmentVariable("OPENAI_API_KEY","test-only");
        Environment.SetEnvironmentVariable(Gateway.Variable,"test-inherited");
        var desktop=Codex.StartInfo(a,"",false,true);
        var cli=Codex.StartInfo(a,"--no-daemon",false,false);
        Check(desktop.EnvironmentVariables[Gateway.Variable]==key&&cli.EnvironmentVariables[Gateway.Variable]==key&&desktop.EnvironmentVariables["OPENAI_API_KEY"]==null&&desktop.Arguments.Contains(a.Data)&&!desktop.Arguments.Contains(key),"scoped Desktop and CLI launch");
        Check(Codex.StartInfo(b,"",false,true).EnvironmentVariables[Gateway.Variable]==null&&Codex.StartInfo(a,"",true,false).EnvironmentVariables[Gateway.Variable]==null,"no relay key in official or local checks");
        var saved=Codex.Cli;
        foreach(string binary in new[]{saved,Environment.GetEnvironmentVariable("CODEX_APP_RUNTIME_CLI_PATH")}.Where(File.Exists).Distinct()){
            Codex.Cli=binary;
            using(var rpc=new Rpc(a))Gateway.Verify(rpc,a);
            Check(Codex.Read(a,true).Apply(a)&&!File.Exists(Path.Combine(a.Home,"auth.json")),"local gateway provider verification, no official login: "+Path.GetFileName(binary));
        }
        Codex.Cli=saved;
        var shot=new Snapshot{Source=new Conversation{Title="local",Folder=root,Id=Guid.NewGuid().ToString()}};
        shot.Turns.Add(new Exchange{Question="sample",Answer="ok"});
        string copied;
        using(var rpc=new Rpc(a,true))copied=Conversations.Fork(rpc,shot,Path.Combine(root,"tmp"));
        using(var rpc=new Rpc(a))Conversations.Confirm(rpc,shot,copied);
        Check(Conversations.List(a).Any(x=>x.Id==copied),"local conversation handoff into gateway home");
        foreach(var x in new[]{b,a,b}){m.Commit(x,"test",Store.Save);Check(Store.Load().Current.Id==x.Id,"profile switch "+x.IsApi);}
        File.WriteAllText(file,cfg.Replace("example.invalid","wrong.invalid"));
        Check(!Codex.Read(a,false).Ready,"reject changed gateway destination");
        return 0;
    }catch(Exception ex){Console.WriteLine(ex.GetType().Name+" "+ex.StackTrace);return 1;}
    finally{if(Directory.Exists(root))Directory.Delete(root,true);}
 }
}
