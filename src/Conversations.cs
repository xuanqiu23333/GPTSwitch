using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Switcher {
class Conversation {
    public string Id,Title,Folder;
    public long Updated;
}
class Exchange {
    public string Question,Answer;
}
class Snapshot {
    public Conversation Source;
    public List<Exchange> Turns=new List<Exchange>();
    public bool Limited;
    public string Name {get{return "接力 · "+Source.Title;}}
}
static class Conversations {
    internal static IEnumerable<Map> Items(object v){
        var array=v as IEnumerable;
        return array==null?Enumerable.Empty<Map>():array.OfType<Map>();
    }
    static string S(Map data,string key){return Convert.ToString(Rpc.Get(data,key));}
    static readonly Regex secret=new Regex(@"(?i)\b(?:sk-[a-z0-9_-]{12,}|eyJ[a-z0-9_-]{8,}\.[a-z0-9_-]+\.[a-z0-9_-]+|bearer\s+\S+|(?:access_token|refresh_token|id_token|api[_-]?key|password|authorization)[""']?\s*[:=]\s*[""']?[^\s""',}]+)",RegexOptions.CultureInvariant);
    static string Clean(string text){return secret.Replace(text,"[已隐藏]");}
    static void IdentityCheck(Rpc rpc,Profile a){
        if(a.IsApi){Gateway.Verify(rpc,a);return;}
        var account=Rpc.Get(rpc.Call("account/read",new{refreshToken=false}),"account") as Map;
        if(S(account,"type")!="chatgpt"||!a.Matches(S(account,"email")))throw new UnauthorizedAccessException();
    }
    public static List<Conversation> List(Profile a){
        using(var rpc=new Rpc(a)){
            IdentityCheck(rpc,a);
            var rows=new List<Conversation>();
            string cursor=null;
            do{
                var page=rpc.Call("thread/list",new{limit=40,currentAccountOnly=true,archived=false,modelProviders=new string[0],sortKey="updated_at",cursor=cursor,useStateDbOnly=true});
                foreach(var entry in Items(Rpc.Get(page,"data"))){
                    Guid key;
                    if(!Guid.TryParse(S(entry,"id"),out key))continue;
                    string title=S(entry,"name");
                    if(String.IsNullOrWhiteSpace(title))title=S(entry,"preview");
                    if(String.IsNullOrWhiteSpace(title))title="未命名对话";
                    title=Clean(title.Replace('\r',' ').Replace('\n',' ').Trim());
                    if(title.Length>60)title=title.Substring(0,Char.IsHighSurrogate(title[58])?58:59)+"…";
                    rows.Add(new Conversation{Id=key.ToString(),Title=title,Folder=S(entry,"cwd"),Updated=Convert.ToInt64(Rpc.Get(entry,"updatedAt"))});
                }
                cursor=S(page,"nextCursor");
            }while(cursor!=""&&rows.Count<200);
            return rows;
        }
    }
    internal static Exchange Visible(Map turn){
        if(S(turn,"status")!="completed")return null;
        var prompts=new List<string>();string answer="";
        foreach(var item in Items(Rpc.Get(turn,"items"))){
            string type=S(item,"type");
            if(type=="userMessage"){
                foreach(var chunk in Items(Rpc.Get(item,"content")))
                    if(S(chunk,"type")=="text")prompts.Add(S(chunk,"text"));
            }
            if(type=="agentMessage"&&(S(item,"phase")==""||S(item,"phase")=="final_answer"))answer=S(item,"text");
        }
        string q=String.Join("\n",prompts).Trim();
        if(q==""||String.IsNullOrWhiteSpace(answer))return null;
        return new Exchange{Question=Clean(q),Answer=Clean(answer.Trim())};
    }
    internal static Snapshot Read(Rpc server,Conversation row){
        var result=new Snapshot{Source=row};
        string cursor=null;int chars=0;
        for(int page=0;page<12;page++){
            var response=server.Call("thread/turns/list",new{threadId=row.Id,sortDirection="desc",limit=5,itemsView="summary",cursor=cursor});
            foreach(var turn in Items(Rpc.Get(response,"data"))){
                var visible=Visible(turn);
                if(visible==null){result.Limited=true;continue;}
                chars+=visible.Question.Length+visible.Answer.Length;
                if(chars>100000||result.Turns.Count>=30){result.Limited=true;return result;}
                result.Turns.Insert(0,visible);
            }
            cursor=S(response,"nextCursor");
            if(cursor=="")return result;
        }
        result.Limited=true;return result;
    }
    public static Snapshot Preview(Profile a,Conversation row){
        using(var rpc=new Rpc(a)){
            IdentityCheck(rpc,a);
            var allowed=rpc.Call("thread/list",new{currentAccountOnly=true,includedThreadIds=new[]{row.Id},modelProviders=new string[0]});
            if(!Items(Rpc.Get(allowed,"data")).Any(x=>S(x,"id")==row.Id))throw new UnauthorizedAccessException();
            return Read(rpc,row);
        }
    }

    // Only the reviewed Q&A is serialized. No access to original rollout files or SQLite.
    static void WriteSnapshot(Stream stream,Snapshot shot,string id,string provider){
        var json=new JavaScriptSerializer();
        using(var w=new StreamWriter(stream,new UTF8Encoding(false),4096,true)){
            string now=DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'",System.Globalization.CultureInfo.InvariantCulture);
            Action<string,object> record=(kind,payload)=>w.WriteLine(json.Serialize(new {timestamp=now,type=kind,payload=payload}));
            record("session_meta",new{id=id,timestamp=now,cwd=shot.Source.Folder,originator="gptswitch",cli_version="0.177.4",source="cli",model_provider=provider});
            foreach(var qa in shot.Turns){
                var turn=Guid.NewGuid().ToString();
                record("event_msg",new {type="task_started",turn_id=turn});
                record("event_msg",new {type="user_message",message=qa.Question,images=new string[0],local_images=new string[0],text_elements=new string[0]});
                record("response_item",new {type="message",role="user",content=new[]{new{type="input_text",text=qa.Question}}});
                record("response_item",new {type="message",role="assistant",content=new[]{new{type="output_text",text=qa.Answer}}});
                record("event_msg",new {type="agent_message",message=qa.Answer});
                record("event_msg",new {type="task_complete",turn_id=turn,last_agent_message=qa.Answer});
            }
        }
    }
    internal static string Fork(Rpc target,Snapshot shot,string tempRoot){
        if(shot.Turns.Count==0)throw new InvalidDataException();
        string cwd=shot.Source.Folder;
        if(!Path.IsPathRooted(cwd)||cwd.StartsWith(@"\\")||!Directory.Exists(cwd))throw new DirectoryNotFoundException();
        string id=Guid.NewGuid().ToString();
        Directory.CreateDirectory(tempRoot);
        string tmp=Path.Combine(tempRoot,"rollout-"+DateTime.Now.ToString("yyyy-MM-ddTHH-mm-ss")+"-"+id+".jsonl");
        Map thread;
        using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.Read|FileShare.Delete,4096,FileOptions.DeleteOnClose)){
            WriteSnapshot(stream,shot,id,target.Provider);
            stream.Flush();
            thread=Rpc.Get(target.Call("thread/fork",new{threadId=id,path=tmp,cwd=cwd,excludeTurns=true,ephemeral=false}),"thread") as Map;
        }
        string created=S(thread,"id");
        Guid key;
        if(!Guid.TryParse(created,out key)||created==id||created==shot.Source.Id||S(thread,"forkedFromId")!=id)throw new InvalidDataException();
        target.Call("thread/name/set",new{threadId=created,name=shot.Name});
        return created;
    }
    internal static void Confirm(Rpc rpc,Snapshot snapshot,string created){
        var indexed=rpc.Call("thread/list",new {currentAccountOnly=true,includedThreadIds=new[]{created},modelProviders=new string[0]});
        if(!Items(Rpc.Get(indexed,"data")).Any(e=>S(e,"id")==created&&S(e,"name")==snapshot.Name))throw new InvalidDataException();
        var back=Read(rpc,new Conversation{Id=created});
        if(back.Turns.Count!=snapshot.Turns.Count||!back.Turns.Zip(snapshot.Turns,(x,y)=>x.Question==y.Question&&x.Answer==y.Answer).All(x=>x))
            throw new InvalidDataException();
    }
    public static string Transfer(Profile source,Profile dest,Snapshot shot){
        if(Codex.Same(source.Home,dest.Home)||source.Matches(dest.Email))throw new InvalidOperationException();
        using(var check=new Rpc(source))IdentityCheck(check,source);
        string created;
        using(var rpc=new Rpc(dest,true)){
            IdentityCheck(rpc,dest);
            created=Fork(rpc,shot,Path.Combine(Store.Root,"transfer"));
        }
        using(var check=new Rpc(dest)){
            IdentityCheck(check,dest);
            Confirm(check,shot,created);
        }
        return created;
    }
}
}
