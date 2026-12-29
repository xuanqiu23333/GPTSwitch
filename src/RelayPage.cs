using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Collections.Generic;
namespace Switcher {
partial class MainView {
    Profile relayFrom,relayTo;
    List<Conversation> threadList=new List<Conversation>();
    Snapshot preview;
    bool transferred;
    string threadFilter="";
    void ClearRelay(){
        preview=null;transferred=false;threadList.Clear();threadFilter="";
    }
    void OpenRelay(){
        if(busy)return;
        ClearRelay();
        relayFrom=m.Current;
        relayTo=m.Accounts.FirstOrDefault(x=>x!=relayFrom&&Ready(x))??m.Accounts.FirstOrDefault(x=>x!=relayFrom);
        page=5;next=null;request=null;message="";
        LoadThreads();
    }
    void RelayWork(string info){
        quotaEpoch++;busy=true;message=info;Render();
    }
    void RelayDone(string info){busy=false;message=info;Render();}
    async void LoadThreads(){
        if(busy)return;
        ClearRelay();
        if(relayFrom==null||relayTo==null){RelayDone("请先添加两个账号。");return;}
        if(!Ready(relayFrom)||!Ready(relayTo)){RelayDone("请先在账号管理中核对两个账号的登录状态。");return;}
        RelayWork("正在读取来源账号的本地对话标题…");
        try{
            threadList=await Task.Run(()=>Conversations.List(relayFrom));
            RelayDone("已读取 "+threadList.Count+" 条本地对话 · 最多列出最近 200 条未归档对话");
        }catch{RelayDone("无法读取来源账号的本地对话，请核对登录状态和 CLI 版本。");}
    }
    async void Inspect(Conversation row){
        if(busy)return;
        RelayWork("正在读取已完成的问答…");
        try{
            var shot=await Task.Run(()=>Conversations.Preview(relayFrom,row));
            if(shot.Turns.Count==0){RelayDone("没有可接力的已完成文字问答。请等待当前任务结束，或选择其他对话。");return;}
            preview=shot;
            RelayDone(relayTo.IsApi?"在目标窗口继续对话时，下方文字将发送到中转站，请先确认可以分享。":"请检查下面的文字，确认可以在目标账号使用。不会自动提交给模型。");
        }catch{RelayDone("预览失败，可能是对话已变更、内容过大或本机版本不兼容。");}
    }
    async void Transfer(){
        if(busy||preview==null||transferred)return;
        RelayWork("正在建立独立分支，随后会重新打开目标环境核对内容…");
        try{
            await Task.Run(()=>Conversations.Transfer(relayFrom,relayTo,preview));
            transferred=true;
            RelayDone("目标环境已回读并核对 "+preview.Turns.Count+" 轮问答，来源对话保留。");
        }catch(UnauthorizedAccessException){RelayDone("账号核验或文件访问失败，请检查登录与目录权限。");}
        catch(DirectoryNotFoundException){RelayDone("原项目目录不在本机或已移动，无法创建接力对话。");}
        catch{RelayDone("接力未能核实。请先在目标账号搜索「接力」，避免重复创建。");}
    }
    void PickSide(bool source){
        if(busy||m.Accounts.Count<2)return;
        if(m.Accounts.Count==2){Swap();return;}
        var old=source?relayFrom:relayTo;
        var rest=m.Accounts.Where(x=>x!=(source?relayTo:relayFrom)).ToList();
        var chosen=rest[(rest.IndexOf(old)+1)%rest.Count];
        if(source)relayFrom=chosen;else relayTo=chosen;
        LoadThreads();
    }
    void Swap(){if(busy)return;var old=relayTo;relayTo=relayFrom;relayFrom=old;LoadThreads();}
    FrameworkElement Side(Profile a,bool from){
        var g=G(0,-1,0);
        Add(g,Avatar(a,34));var labels=Add(g,V(),1);labels.Margin=M(11,0,6);
        Add(labels,T((from?"来源  ·  ":"目标  ·  ")+a.Title,13,from?ink:accent,true));
        Add(labels,T(a.Subtitle,12,muted)).Margin=M(0,2);
        if(preview==null)Add(g,Btn("","chevrons-up-down",()=>PickSide(from),2,"更换账号"),2);
        var box=Box(g,from?paper:tint,11,12,from?line:tint);
        box.ToolTip=a.Subtitle;return box;
    }
    void RelayPage(Grid area){
        if(relayFrom==null||relayTo==null){
            var blank=V();blank.HorizontalAlignment=HorizontalAlignment.Center;
            Add(blank,T("需要两个已登录的账号",17,ink,true));
            Add(blank,Btn("新增账号","plus",()=>Edit(null),1)).Margin=M(0,16);
            Add(area,Card(blank));return;
        }
        foreach(int h in new[]{70,59,0,48})area.RowDefinitions.Add(new RowDefinition{Height=h==0?new GridLength(1,GridUnitType.Star):new GridLength(h)});
        var route=Add(area,G(-1,62,-1));
        Add(route,Side(relayFrom,true));Add(route,Side(relayTo,false),2);
        if(preview==null)Add(route,Btn("","arrow-right-left",Swap,2,"交换来源和目标"),1).HorizontalAlignment=HorizontalAlignment.Center;
        else Add(route,T("→",19,accent,true),1).HorizontalAlignment=HorizontalAlignment.Center;
        var heading=Add(area,G(-1,0,0),0,1);
        var bottom=Add(area,G(-1,0,0),0,3);
        if(preview==null){
            Add(heading,T("选择要继续的对话",15,ink,true));
            var field=Field(threadFilter);var input=Add(heading,Input(field,"搜索标题或项目目录","search"),1);input.Width=232;input.VerticalAlignment=VerticalAlignment.Center;
            Add(heading,Btn("","refresh-cw",LoadThreads,2,"刷新对话"),2).Margin=M(9);
            var stack=new StackPanel();
            Action populate=()=>{
                stack.Children.Clear();
                foreach(var row in threadList.Where(x=>(x.Title+" "+x.Folder).IndexOf(threadFilter,StringComparison.OrdinalIgnoreCase)>=0)){
                    var lineRow=G(-1,119,86);lineRow.Height=63;lineRow.Margin=M(14,0,10);
                    var label=Add(lineRow,V());label.Margin=M(0,0,14);
                    Add(label,T(row.Title,13.5,ink,true)).ToolTip=row.Title;
                    Add(label,T(row.Folder,11.5,muted)).Margin=M(0,3);
                    if(row.Updated>0&&row.Updated<253402200000L)Add(lineRow,T(Time(new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(row.Updated).ToLocalTime().Ticks),12,muted),1);
                    Add(lineRow,Btn("预览",null,()=>Inspect(row),3),2);
                    var b=Add(stack,Box(lineRow,paper,0,0,line));b.BorderThickness=M(0,0,0,1);
                }
                if(stack.Children.Count==0){var t=Add(stack,T(busy?"正在读取…":"未找到对话，可交换来源和目标后再试。",13,muted));t.Margin=M(0,36);t.HorizontalAlignment=HorizontalAlignment.Center;}
            };
            field.TextChanged+=delegate{threadFilter=field.Text;populate();};populate();
            Add(area,Card(Scroll(stack),5),0,2);
            Add(bottom,T("生成独立的文字副本，保留项目目录。两边之后的消息不会自动同步。",12,muted));
            return;
        }
        var meta=Add(heading,V());meta.Margin=M(0,0,12);
        Add(meta,T(preview.Name,14,ink,true)).ToolTip=preview.Name;
        Add(meta,T(preview.Source.Folder,11.5,muted)).ToolTip=preview.Source.Folder;
        Add(heading,Pill((preview.Limited?"部分内容 · ":"")+preview.Turns.Count+" 轮问答",accent,tint),1);
        Add(heading,Btn("返回列表",null,()=>{preview=null;transferred=false;RelayDone("");},2),2).Margin=M(10);
        if(!transferred){
            var text=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=13,Foreground=ink,Background=paper,BorderThickness=new Thickness(0),
                Text=String.Join("\r\n\r\n",preview.Turns.Select(x=>"你\r\n"+x.Question+"\r\n\r\nCodex\r\n"+x.Answer))};
            Add(area,Card(text,14),0,2);
            Add(bottom,T("仅带入预览文字和原项目目录，最多 30 轮。请先检查隐私信息。",12,muted));
            Add(bottom,Btn("在目标账号创建副本","layers",Transfer,1),2);
        }else{
            var ok=V();ok.HorizontalAlignment=HorizontalAlignment.Center;
            Add(ok,T("已创建接力对话",18,accent,true));
            var title=Add(ok,T(preview.Name,14,ink,true));title.Margin=M(0,14);title.MaxWidth=660;
            Add(ok,T("在目标窗口打开原项目，搜索上方标题。未显示时请刷新列表或正常重启该窗口。",12.5,muted)).Margin=M(0,10);
            Add(ok,T(preview.Source.Folder,12,muted)).Margin=M(0,6);
            Add(area,Card(ok),0,2);
            Add(bottom,T("新对话已保存到目标环境。原对话和运行中的任务保持不变。",12,muted));
            Add(bottom,Btn("打开目标 Desktop","monitor",()=>LaunchDesktop(relayTo),1),2);
        }
    }
}
}
