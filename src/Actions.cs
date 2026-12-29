using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;
namespace Switcher {
partial class MainView {
    bool Save(){
        try{if(!smoke)Store.Save(m);return true;}
        catch{Notice("无法保存本地数据，请检查目录权限和剩余空间。");return false;}
    }
    void StartWork(string text){
        if(page==5)ClearRelay();
        quotaEpoch++;busy=true;next=null;request=null;page=0;message=text;Render();
    }
    void Done(string text){
        busy=false;message=text;page=0;next=null;request=null;Render();
    }
    async void Discover(){
        if(busy)return;
        StartWork("正在核对已有环境，不会发起登录…");
        bool first=m.Discover;
        var candidates=first?Store.Candidates().ToList():m.Accounts.ToList();
        bool pending=false;
        var windows=Task.Run(()=>Codex.DesktopPids(candidates));
        var tasks=Task.Run(()=>Codex.Tasks());
        var gate=new System.Threading.SemaphoreSlim(2);
        var ids=await Task.WhenAll(candidates.Select(async account=>{
            await gate.WaitAsync();
            try{return await Task.Run(()=>Codex.Read(account,false));}
            finally{gate.Release();}
        }));
        gate.Dispose();
        pids=await windows;
        for(int i=0;i<candidates.Count;i++){
            var a=candidates[i];var info=ids[i];
            info.Apply(a);
            if(first){
                if(m.Accounts.Any(x=>Codex.Same(x.Home,a.Home))||m.Duplicate(a))continue;
                if(!info.Ready&&!Codex.Same(a.Home,Store.DefaultHome)){pending=true;continue;}
                if(info.Ready)a.Name="";
                m.Accounts.Add(a);
            }
        }
        if(first){m.Discover=false;if(m.Current!=null)m.Favorite=m.Current.Id;}
        if(m.Current!=null&&m.Selected==""&&Ready(m.Current))m.Selected=m.Current.Id;
        runtime=await tasks;

        Done(!Save()?"本地数据未保存":pending?"有环境未能识别。可通过「新增账号」关联原目录。":m.Accounts.Any(a=>a.State=="需重新授权")?"有账号需重新授权，请点击对应账号的授权按钮。":"");
        PollLimits(false);
    }
    async void Refresh(Profile a){
        if(busy)return;
        StartWork(a.IsApi?"正在核对网关配置…":"正在读取 Codex 登录状态与额度…");
        var id=await Task.Run(()=>Codex.Read(a,true));id.Apply(a);
        pids[a.Id]=await Task.Run(()=>Codex.DesktopPid(a));
        Done(!Save()?"状态未保存":a.IsApi?a.State+" · 仅本机核对，服务可用性请用「测试连接」检查。":a.State+"  ·  "+(a.Usage.Updated==default(DateTime)?"额度暂不可用":"额度已刷新"));
    }
    async void Authorize(Profile a){
        if(busy)return;
        StartWork("正在等待 Codex 官方授权，请在浏览器完成登录。不会自动重试。");
        try{
            bool ok=await Task.Run(()=>Codex.Login(a));
            if(!ok){Done("授权已取消或未完成。点击账号右侧的编辑按钮可以重试。");return;}
            var id=await Task.Run(()=>Codex.Read(a,true));
            if(!id.Apply(a)){Done(a.State+"，请核对授权时选择的邮箱。");return;}
            if(m.Duplicate(a)){a.Email="";a.State="邮箱重复";Done("此邮箱已关联其他环境，请检查账号记录。");return;}
            Done(Save()?"已核对账号，可点击「切换」。":"保存失败");
        }catch{Done("授权启动失败，请检查 CLI 路径或环境权限。");}
    }
    void Switch(Profile a){
        if(busy||a==null||!m.Accounts.Contains(a))return;
        ShowMain();
        if(page==5)ClearRelay();
        quotaEpoch++;page=0;request=a;
        message=a.IsApi?"切换至 "+a.Title+" · "+a.ApiModel+"？新对话内容将经过 "+new Uri(a.BaseUrl).Authority:
            "切换至 "+a.Title+"？已有窗口和任务将继续运行。";
        next=()=>Commit(a);Render();
    }
    async void Commit(Profile a,bool cliOnly=false){
        if(busy||!m.Accounts.Contains(a))return;
        StartWork(cliOnly?"正在确认新 CLI 环境…":"正在核对目标环境并打开桌面窗口…");
        var lookup=cliOnly?Task.FromResult(0):Task.Run(()=>Codex.DesktopPid(a));
        var check=await Task.Run(()=>Codex.Read(a,false));
        var usage=a.Usage;
        if(!check.Apply(a)){m.Log(a,"未切换 · "+a.State);Save();Done("未切换 · "+a.State+"，请检查账号设置。");return;}
        a.Usage=usage;
        int pid=0,running=await lookup;
        bool missing=cliOnly||(running==0&&!File.Exists(Codex.Alias));
        if(!missing)try{pid=await Task.Run(()=>Codex.Activate(a,running));}
        catch{
            busy=false;message="Desktop 启动失败，原配置未变。仅切换新 CLI 会话？";
            next=()=>Commit(a,true);Render();return;
        }
        pids[a.Id]=pid;a.ConfirmedPid=0;
        string result=a.IsApi?"网关配置已核对 · "+(pid>0?"Desktop 进程匹配，请新建对话":"Desktop 未核实，可启动 CLI"):"新 CLI 本机身份已核对 · "+(missing?"Desktop 不可用":pid>0?"Desktop 进程匹配，账号待核对":"Desktop 窗口未核实");
        try{m.Commit(a,result,Store.Save);}
        catch{Done("保存失败，已回滚 CLI 启动配置。Desktop 窗口未关闭。");return;}
        filter="";Done(result);
        if(!a.IsApi)PollLimits(false);
        if(tray!=null){tray.ShowBalloonTip(2000,"GPTSwitch · "+a.Title,result,System.Windows.Forms.ToolTipIcon.Info);}
    }
    async void LaunchCli(Profile a){
        if(a==null||busy)return;
        StartWork("正在确认 CLI 账号…");
        try{
            var info=await Task.Run(()=>Codex.Read(a,false));var usage=a.Usage;
            if(!info.Apply(a)){Done("CLI 未启动 · "+a.State);return;}
            a.Usage=usage;Codex.Terminal(a);Done("已请求使用 "+a.Title+" 启动独立 CLI，旧会话保持原状。");
        }catch{Done("CLI 启动失败");}
    }
    async void LaunchDesktop(Profile a){
        if(a==null||busy)return;
        StartWork("正在激活 Desktop…");
        try{
            if(a.IsApi&&!(await Task.Run(()=>Codex.Read(a,false))).Apply(a)){Done("请先检查中转站的配置和密钥。");return;}
            int pid=await Task.Run(()=>Codex.Activate(a));pids[a.Id]=pid;a.ConfirmedPid=0;
            Done(pid==0?"未核实 Desktop 窗口，请检查系统应用执行别名。":a.IsApi?"已匹配中转站窗口，请新建对话并核对模型。":"Desktop 进程已找到，请在桌面客户端核对邮箱。");
        }catch{Done("未能启动 Desktop，请检查 chatgpt-desktop.exe 应用执行别名。");}
    }
    void Edit(Profile a){if(busy)return;if(a!=null&&a.IsApi){EditApi(a);return;}editing=a;Go(3);}
    void Verify(Profile a){editing=a;Go(4);}
    void CheckDesktop(Grid area){
        var a=editing;var panel=V();panel.MaxWidth=570;
        Add(panel,T("核对 Desktop 账号",21,ink,true));
        Add(panel,T("在目标 Desktop 窗口的账号菜单中查看邮箱，输入下方进行比对。",14,muted)).Margin=M(0,16,0,12);
        var email=Field("",254);Add(panel,Input(email,"填写 Desktop 中实际显示的邮箱","monitor"));
        Add(panel,T("只记录本次人工核对，切换或重启管理器后需重新确认。",12,muted)).Margin=M(0,10);
        var actions=Add(panel,H());actions.Margin=M(0,18);
        Add(actions,Btn("返回",null,()=>Go(0)));
        Add(actions,Btn("核对邮箱","check",async ()=>{
            if(busy)return;
            busy=true;
            int pid=await Task.Run(()=>Codex.DesktopPid(a));
            busy=false;pids[a.Id]=pid;a.ConfirmedPid=0;
            if(pid==0){Notice("未找到该环境的 Desktop 进程，请先启动对应窗口。");return;}
            bool ok=a.Matches(email.Text);
            if(ok)a.ConfirmedPid=pid;
            var result=ok?"Desktop 邮箱已人工核对":"Desktop 邮箱不符，请检查当前窗口";
            m.Log(a,result);Save();Done(result);
        },1)).Margin=M(10);
        Add(area,Card(panel));
    }
    TextBox Pair(Panel parent,string title,string value,string hint,int max=90){
        Add(parent,T(title,12.5,muted,true)).Margin=M(0,0,0,6);
        var field=Field(value,max);Add(parent,Input(field,hint)).Margin=M(0,0,0,13);return field;
    }
    void Editor(Grid area){
        bool fresh=editing==null;var a=editing??new Profile();
        var panel=new StackPanel();
        var heading=Add(panel,G(-1,0));heading.Margin=M(0,0,0,10);
        Add(heading,T(fresh?"新增 ChatGPT 账号":"编辑账号",19,ink,true));
        if(fresh)Add(heading,Btn("改用 API 中转站","key-round",()=>EditApi(null),3),1);
        var g=Add(panel,G(-1,22,-1));
        var l=Add(g,new StackPanel());var r=Add(g,new StackPanel(),2);
        var name=Pair(l,"昵称",a.Name,"可留空，授权后按邮箱显示",35);
        var mail=Pair(r,"邮箱",a.Email,"可留空，登录后自动读取",254);
        var plan=Pair(l,"订阅类型",a.Plan,"优先采用 Codex 返回的套餐",30);
        var tags=Pair(r,"标签",a.Tags,"用空格或逗号分隔",70);
        var note=Pair(panel,"备注",a.Note,"仅保存在本机",240);
        var path=Pair(panel,"Codex 环境目录",a.Home,fresh?"留空创建独立目录，或填入已有的受信任目录":"",500);
        path.IsReadOnly=!fresh;
        var fav=Add(panel,new CheckBox{Content="设为默认账号",Foreground=ink,IsChecked=m.Favorite==a.Id||m.Accounts.Count==0});
        var actions=Add(panel,G(0,0,-1,0,0));actions.Margin=M(0,19,0,0);
        Action<bool> submit=async login=>{
            if(busy)return;
            string email=mail.Text.Trim();
            if(email!=""&&(!email.Contains("@")||email.Contains(" "))){Notice("请填写正确的邮箱或留空。");return;}
            string dir=path.Text.Trim();
            try{
                if(fresh){
                    if(dir==""){dir=Store.NewHome();Directory.CreateDirectory(dir);}
                    else if(!Path.IsPathRooted(dir)||!Directory.Exists(dir)||dir.StartsWith(@"\\")){Notice("请选择已存在的本地绝对路径。");return;}
                    dir=Path.GetFullPath(dir);
                    if(m.Accounts.Any(x=>Codex.Same(x.Home,dir))){Notice("此环境已经存在。");return;}
                    a.Home=dir;
                }
                if(m.Accounts.Any(x=>x!=a&&x.Matches(email))){Notice("该邮箱已经存在。");return;}
                if(!a.Matches(email)){a.State="待检查";a.ConfirmedPid=0;a.Usage=new Limits();}
                a.Name=name.Text.Trim();a.Email=email;a.Plan=plan.Text.Trim();a.Tags=tags.Text.Trim();a.Note=note.Text.Trim();
                if(fresh)m.Accounts.Add(a);
                if(fav.IsChecked==true)m.Favorite=a.Id;else if(m.Favorite==a.Id)m.Favorite="";
                if(!Save()){if(fresh)m.Remove(a);return;}
                filter="";
                if(login){Authorize(a);return;}
                if(fresh||a.State=="待检查"){
                    StartWork("正在核对环境，不会自动登录…");
                    var info=await Task.Run(()=>Codex.Read(a,true));info.Apply(a);
                    if(m.Duplicate(a)){m.Remove(a);Save();Done("此邮箱已存在。原环境保留，未重复添加。");return;}
                    Save();Done("记录已保存 · "+a.State);
                }else Go(0);
            }catch{Done("目录不可用或保存失败，请检查设置。");}
        };
        if(!fresh)Add(actions,Btn("删除记录","trash-2",()=>{
            request=null;message="仅删除本地账号记录，保留所有认证和聊天目录。";next=()=>{m.Remove(a);Save();Go(0);};
            Render();
        },4));
        Add(actions,Btn(fresh?"保存并授权":"重新授权","key-round",()=>submit(true),3),1);
        Add(actions,Btn("取消",null,()=>Go(0)),3).Margin=M(0,0,10);
        Add(actions,Btn("保存","check",()=>submit(false),1),4);
        Add(area,Card(Scroll(panel),22));
    }
}
}
