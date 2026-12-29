using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Collections;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Switcher {
static class Gateway {
    internal const string Variable="GPTSWITCH_GATEWAY_KEY";
    internal const string Provider="gptswitch";
    internal static string Normalize(string input){
        Uri u;
        string s=input.Trim().TrimEnd('/');
        if(!Uri.TryCreate(s,UriKind.Absolute,out u)||u.Scheme!="https"||u.UserInfo!=""||u.Query!=""||u.Fragment!=""||
           !Regex.IsMatch(s,@"\Ahttps://[A-Za-z0-9.-]+(:\d+)?(/[a-zA-Z0-9._~-]+)*\z",RegexOptions.IgnoreCase)||
           Regex.IsMatch(u.AbsolutePath,@"/(key|models|responses|chat/completions)$",RegexOptions.IgnoreCase))
            throw new ArgumentException("请填写 HTTPS Base URL，包含 API 路径，不带 /key、/models 或 /responses。");
        return u.AbsoluteUri.TrimEnd('/');
    }
    internal static bool Valid(string model){return Regex.IsMatch(model??"",@"\A[A-Za-z0-9][A-Za-z0-9._:/+-]{0,159}\z");}
    internal static bool Chat(string id){
        return Valid(id)&&!Regex.IsMatch(id,@"(?i)(^|[/:_-])(image|dall-e|embedding|whisper|tts|sora|audio|realtime|moderation|auto-review)([/:_.-]|$)");
    }
    internal static void CheckKey(string key){
        if(!Regex.IsMatch(key??"",@"\A[\x21-\x7e]{1,4096}\z"))throw new ArgumentException("请输入有效的 API Key，不能填写控制台密码或带空格的文本。");
    }
    static byte[] Context(Profile a){return Encoding.UTF8.GetBytes("GPTSwitch|"+a.Id+"|"+a.BaseUrl);}
    internal static string Encrypt(Profile a,string key){
        CheckKey(key);
        byte[] raw=Encoding.UTF8.GetBytes(key);
        try{return Convert.ToBase64String(ProtectedData.Protect(raw,Context(a),DataProtectionScope.CurrentUser));}
        finally{Array.Clear(raw,0,raw.Length);}
    }
    internal static string Key(Profile a){
        byte[] raw=ProtectedData.Unprotect(Convert.FromBase64String(a.ProtectedKey),Context(a),DataProtectionScope.CurrentUser);
        try{string key=Encoding.UTF8.GetString(raw);CheckKey(key);return key;}
        finally{Array.Clear(raw,0,raw.Length);}
    }
    internal static string KeyFor(Profile a,string url,string entered){
        if(entered!=""){CheckKey(entered);return entered;}
        if(a==null||a.BaseUrl!=url)throw new ArgumentException("首次使用或更换地址时，请重新输入此地址的 API Key。");
        return Key(a);
    }
    internal static string Config(Profile a){
        if(!Chat(a.ApiModel)||Normalize(a.BaseUrl)!=a.BaseUrl)throw new InvalidDataException();
        return "model = \""+a.ApiModel+"\"\nmodel_provider = \"gptswitch\"\ncli_auth_credentials_store = \"file\"\n\n"+
            "[model_providers.gptswitch]\nname = \"GPTSwitch\"\nbase_url = \""+a.BaseUrl+"\"\n"+
            "wire_api = \"responses\"\nrequires_openai_auth = false\nenv_key = \""+Variable+"\"\n\n"+
            "[shell_environment_policy]\nexclude = [\""+Variable+"\"]\n";
    }
    internal static void Commit(Profile profile,Profile old,Action save){
        string file=Path.Combine(profile.Home,"config.toml");
        string config=Config(profile);
        if(old==null){
            if(Directory.Exists(profile.Home))throw new IOException();
            Directory.CreateDirectory(profile.Home);
        }else{
            if(!old.IsApi||old.Home!=profile.Home||old.BaseUrl!=profile.BaseUrl)throw new InvalidOperationException();
            string current=File.ReadAllText(file);
            // Only update the managed top-level model. Keep Desktop additions and project trust settings.
            var section=Regex.Match(current,@"(?m)^[ \t]*\[");
            int pos=section.Success?section.Index:current.Length;
            var model=new Regex(@"(?m)^([ \t]*model[ \t]*=[ \t]*)[""'][^""'\r\n]*[""']");
            if(!model.IsMatch(current.Substring(0,pos)))throw new InvalidDataException();
            config=model.Replace(current.Substring(0,pos),m=>m.Groups[1].Value+"\""+profile.ApiModel+"\"",1)+current.Substring(pos);
        }
        var temp=file+"."+Guid.NewGuid().ToString("N")+".new";
        var backup=temp+".old";
        File.WriteAllText(temp,config,new UTF8Encoding(false));
        if(old==null)File.Move(temp,file);else File.Replace(temp,file,backup);
        try{save();}
        catch{
            if(old!=null)File.Replace(backup,file,null);else File.Delete(file);
            throw;
        }
        if(old!=null)try{File.Delete(backup);}catch(IOException){}
    }
    internal static void Verify(Rpc rpc,Profile a){
        var config=Rpc.Get(rpc.Call("config/read",new{}),"config") as Map;
        var providers=Rpc.Get(config,"model_providers") as Map;
        var p=Rpc.Get(providers,Provider) as Map;
        if(Convert.ToString(Rpc.Get(config,"model_provider"))!=Provider||
           Convert.ToString(Rpc.Get(p,"base_url"))!=a.BaseUrl||Convert.ToString(Rpc.Get(p,"env_key"))!=Variable||
           Convert.ToString(Rpc.Get(p,"wire_api"))!="responses"||!Object.Equals(Rpc.Get(p,"requires_openai_auth"),false))
           throw new InvalidDataException();
    }
    internal static Identity Read(Profile a){
        try{
            Config(a);Key(a);
            using(var rpc=new Rpc(a))Verify(rpc,a);
            return new Identity{State="已配置",Plan="API"};
        }catch(CryptographicException){return new Identity{State="需更新密钥"};}
        catch{return new Identity{State="配置待检查"};}
    }
    internal static string[] Models(string body){
        var json=new JavaScriptSerializer();
        var root=json.DeserializeObject(body);
        var list=(Rpc.Get(root as Map,"data")??Rpc.Get(root as Map,"models")??root) as IList;
        if(list==null)throw new InvalidDataException();
        var ids=list.Cast<object>().Select(x=>x as string??Convert.ToString(Rpc.Get(x as Map,"id")??Rpc.Get(x as Map,"slug")))
            .Where(Valid).Distinct().Take(1000).ToArray();
        if(ids.Length==0)throw new InvalidDataException();
        return ids;
    }
    internal static bool Completed(string body){
        if(!body.TrimStart().StartsWith("{")){
            foreach(string line in body.Split('\n')){
                if(!line.StartsWith("data:"))continue;
                string value=line.Substring(5).Trim();
                if(!value.StartsWith("{"))continue;
                var evt=new JavaScriptSerializer().Deserialize<Map>(value);
                string type=Convert.ToString(Rpc.Get(evt,"type"));
                if(type=="error"||type=="response.failed")return false;
                if(type=="response.completed")return Success(Rpc.Get(evt,"response") as Map);
            }
            return false;
        }
        return Success(new JavaScriptSerializer().Deserialize<Map>(body));
    }
    static bool Success(Map r){
        var output=Rpc.Get(r,"output") as IList;
        return Convert.ToString(Rpc.Get(r,"status"))=="completed"&&Rpc.Get(r,"error")==null&&output!=null&&output.Count>0;
    }
    internal static string Request(string url,string key,string model){
        CheckKey(key);
        bool test=model!=null;
        if(test&&!Chat(model))throw new ArgumentException("请选择可用于 Codex 的对话模型。");
        ServicePointManager.SecurityProtocol=SecurityProtocolType.SystemDefault;
        var req=(HttpWebRequest)WebRequest.Create(Normalize(url)+(test?"/responses":"/models"));
        req.AllowAutoRedirect=false;req.Timeout=30000;req.ReadWriteTimeout=30000;
        req.Headers[HttpRequestHeader.Authorization]="Bearer "+key;
        req.Accept=test?"text/event-stream":"application/json";
        if(test){
            var data=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new{
                model=model,instructions="Be concise.",input=new[]{new{role="user",content=new[]{new{type="input_text",text="Reply only OK."}}}},store=false,stream=true
            }));
            req.Method="POST";req.ContentType="application/json";req.ContentLength=data.Length;
            using(var s=req.GetRequestStream())s.Write(data,0,data.Length);
        }
        using(var resp=(HttpWebResponse)req.GetResponse()){
            if(resp.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException();
            using(var input=new StreamReader(resp.GetResponseStream(),Encoding.UTF8)){
                var sb=new StringBuilder();var chunk=new char[4096];int n;
                while((n=input.Read(chunk,0,chunk.Length))>0){
                    if(sb.Length+n>2000000)throw new InvalidDataException();
                    sb.Append(chunk,0,n);
                }
                return sb.ToString();
            }
        }
    }
    internal static string Reason(WebException e){
        using(var resp=e.Response as HttpWebResponse){
            if(resp==null)return "无法连接。请检查网络、地址和 HTTPS 证书。";
            int code=(int)resp.StatusCode;
            return "HTTP "+code+" · "+(code==401||code==403?"请检查密钥与模型权限。":code==429?"请求受限，请检查额度或稍后重试。":
                code==404?"请检查 Base URL、接口路径与模型名称。":"请核对服务状态、模型和 Responses 接口。");
        }
    }
}
}
