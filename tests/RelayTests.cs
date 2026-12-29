using System;
using System.IO;
using System.Linq;
using Switcher;
using Map=System.Collections.Generic.Dictionary<string,object>;
class RelayTests {
    static int Main(){
        string root=Path.Combine(Environment.CurrentDirectory,"tests","scratch",Guid.NewGuid().ToString("N").Substring(0,12));
        var a=new Profile{Home=Path.Combine(root,"a")};var b=new Profile{Home=Path.Combine(root,"b")};
        try{
            foreach(var p in new[]{a,b}){
                Directory.CreateDirectory(p.Home);
                File.WriteAllText(Path.Combine(p.Home,"config.toml"),"cli_auth_credentials_store=\"file\"\n[analytics]\nenabled=false\n");
            }
            var turn=new Map{{"status","completed"},{"items",new[]{
                new Map{{"type","userMessage"},{"content",new[]{new Map{{"type","text"},{"text","测试 access_token=example-only"}}}}},
                new Map{{"type","agentMessage"},{"phase","commentary"},{"text","omit"}},
                new Map{{"type","commandExecution"},{"text","omit"}},
                new Map{{"type","agentMessage"},{"phase","final_answer"},{"text","回答"}}
            }}};
            var text=Conversations.Visible(turn);
            if(text.Question.Contains("example-only")||text.Answer!="回答")throw new Exception("Filtering");
            turn["status"]="inProgress";if(Conversations.Visible(turn)!=null)throw new Exception("In progress");
            Console.WriteLine("PASS allowlist, redaction, skip active turn");
            var shot=new Snapshot{Source=new Conversation{Title="测试对话",Folder=root,Id=Guid.NewGuid().ToString()}};
            shot.Turns.Add(text);
            for(int i=1;i<8;i++)shot.Turns.Add(new Exchange{Question="提问 "+i,Answer="多行\n回答 "+i});
            var temp=Path.Combine(root,"tmp");
            string first,copy;
            using(var rpc=new Rpc(a,true))first=Conversations.Fork(rpc,shot,temp);
            Snapshot preview;
            using(var rpc=new Rpc(a)){
                Conversations.Confirm(rpc,shot,first);
                preview=Conversations.Read(rpc,new Conversation{Id=first,Title="第二份",Folder=root});
            }
            using(var rpc=new Rpc(b,true))copy=Conversations.Fork(rpc,preview,temp);
            if(first==copy||Directory.GetFiles(temp).Any())throw new Exception("Temp file or id");
            using(var rpc=new Rpc(b))Conversations.Confirm(rpc,preview,copy);
            using(var rpc=new Rpc(a))Conversations.Confirm(rpc,shot,first);
            Console.WriteLine("PASS A to B, 8 completed turns, pagination, Chinese text, reopen both, cleanup");
            return 0;
        }catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.StackTrace);return 1;}
        finally{Directory.Delete(root,true);}
    }
}
