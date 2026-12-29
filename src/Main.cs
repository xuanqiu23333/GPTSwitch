using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using System.Threading.Tasks;
using System.Collections.Generic;
namespace Switcher {
partial class MainView:Window {
    Model m;
    int page;
    bool busy,smoke;
    string message="",filter="",runtime="",conflict="";
    StackPanel rows;
    TextBlock status;
    Profile editing,request;
    Action next;
    Dictionary<string,int> pids=new Dictionary<string,int>();
    public MainView(Model model,bool test=false){
        m=model;smoke=test;
        Width=960;Height=680;MinHeight=615;MinWidth=850;Title="GPTSwitch 2.2";
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        FontFamily=new FontFamily("Microsoft YaHei UI, Segoe UI");FontSize=13;
        UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        WindowStyle=WindowStyle.None;
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(10),ResizeBorderThickness=new Thickness(6),UseAeroCaptionButtons=false});
        if(!test){
            SourceInitialized+=delegate{InitSystem();};
            StateChanged+=delegate{if(WindowState==WindowState.Minimized&&m.Tray)Hide();};
            Loaded+=delegate{Discover();};
            Closed+=delegate{ShutdownSystem();};
        }
        Render();
    }
    static string Time(long ticks){
        if(ticks<=0)return "尚未切换";
        var t=new DateTime(ticks);
        return t.Date==DateTime.Today?"今天 "+t.ToString("HH:mm"):t.ToString("MM/dd HH:mm");
    }
    void Notice(string info){
        message=info;if(status!=null){status.Text=info;status.ToolTip=info;}
    }
    void Go(int tab){
        if(busy)return;
        if(page==5&&tab!=5)ClearRelay();
        page=tab;next=null;request=null;message="";Render();
        if(tab==0)PollLimits(false);
    }
    void Render(){
        Palette();
        var shell=G(-1);
        foreach(int h in new[]{68,42,0,46})shell.RowDefinitions.Add(new RowDefinition{Height=h==0?new GridLength(1,GridUnitType.Star):new GridLength(h)});
        var header=Add(shell,G(0,-1,0,0,0,0,0,0));
        header.Background=Brushes.Transparent;header.Margin=M(28,0,14);
        header.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)Maximize();else if(e.LeftButton==MouseButtonState.Pressed)DragMove();};
        var logo=Add(header,Box(Icon("arrow-right-left",Brushes.White,22),B("#087B67"),10));logo.Width=logo.Height=34;
        var brand=Add(header,H(),1);brand.Margin=M(11);
        Add(brand,T("GPTSwitch",21,ink,true));Add(brand,Pill("2.2")).Margin=M(9,2);
        var api=Add(header,Btn("添加中转站","key-round",()=>EditApi(null),3),2);api.IsEnabled=!busy;api.Margin=M(0,0,9);
        var add=Add(header,Btn("新增账号","plus",()=>Edit(null),1),3);add.IsEnabled=!busy;add.Margin=M(0,0,16);
        Add(header,Btn("",m.Dark?"sun":"moon",()=>{if(!busy){m.Dark=!m.Dark;Save();Render();}},2,"切换主题"),4).Margin=M(0,0,8);
        Add(header,Btn("─",null,()=>WindowState=WindowState.Minimized,2,"最小化"),5);
        Add(header,Btn("□",null,Maximize,2,"最大化 / 还原"),6);
        Add(header,Btn("","x",Close,2,"关闭"),7);
        var nav=H();nav.Margin=M(27);nav.HorizontalAlignment=HorizontalAlignment.Left;
        Add(shell,Box(nav,Brushes.Transparent,0,0,line),0,1).BorderThickness=M(0,0,0,1);
        string[] titles={"账号管理","对话接力","切换记录","设置"},names={"users","layers","history","settings-2"};
        for(int i=0;i<4;i++){
            int tab=new[]{0,5,1,2}[i];bool active=page==tab||(page==3||page==4||page==6)&&tab==0;
            var h=H();Add(h,Icon(names[i],active?accent:muted));Add(h,T(titles[i],13.5,active?accent:muted,active)).Margin=M(7);
            var b=Add(nav,Box(h,Brushes.Transparent,0,0,active?accent:Brushes.Transparent));b.Height=41;b.Padding=M(5,0,5);b.Margin=M(0,0,26);b.BorderThickness=M(0,0,0,2);
            b.Cursor=Cursors.Hand;b.MouseLeftButtonUp+=delegate{if(tab==5)OpenRelay();else Go(tab);};
        }
        var area=Add(shell,G(-1),0,2);area.Margin=M(30,17,30,14);
        area.IsEnabled=!busy;
        if(page==0)Home(area);else if(page==1)History(area);else if(page==2)Settings(area);else if(page==3)Editor(area);else if(page==5)RelayPage(area);else if(page==6)ApiPage(area);else CheckDesktop(area);
        var foot=G(0,-1,0,0);foot.Margin=M(30,0,26);
        Add(foot,Icon(busy?"refresh-cw":"circle-check",busy?muted:accent,15));
        status=Add(foot,T(message!=""?message:(conflict!=""?conflict:runtime),12,muted),1);status.Margin=M(8,0,10);status.ToolTip=status.Text;
        if(next!=null){
            var fn=next;
            Add(foot,Btn("取消",null,()=>{next=null;message="";Render();},2),2);
            Add(foot,Btn(request==null?"确认":"继续切换",null,()=>{next=null;fn();},1),3);
        } else Add(foot,T("共 "+m.Accounts.Count+" 个账号",12,muted),3);
        Add(shell,Box(foot,paper,0,0,line),0,3).BorderThickness=M(0,1);
        Content=Box(shell,bg,0,0,line);Fade(area);UpdateTray();
    }
    void Maximize(){WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
    int Pid(Profile a){int id;return pids.TryGetValue(a.Id,out id)?id:0;}
    string DesktopText(Profile a){
        if(a.IsApi)return Pid(a)==0?"Desktop 未核实":"Desktop 进程匹配";
        if(Pid(a)==0)return "Desktop 未核实";
        if(a.ConfirmedPid==Pid(a))return "Desktop 已人工核对";
        return "Desktop 待核对";
    }
    bool Ready(Profile a){return a.State=="已配置"||a.State=="已登录"||a.State=="本机已登录";}
    void Home(Grid area){
        area.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        area.RowDefinitions.Add(new RowDefinition{Height=new GridLength(60)});
        area.RowDefinitions.Add(new RowDefinition());
        var current=m.Current;
        if(current!=null){
            var top=V();
            var label=Add(top,G(-1,0));
            Add(label,T(m.Selected==""?"首选环境":"当前账号  ·  新 CLI 会话",13,muted,true));
            string update=current.IsApi?"自定义网关  ·  Responses API":current.Usage.Updated==default(DateTime)?"额度暂不可用":current.Usage.Updated.ToString("HH:mm")+" 已刷新";
            Add(label,T(update,12,muted),1);
            var g=G(-1,195);
            var card=Add(top,Card(g,19));card.Margin=M(0,9,0);
            var left=Add(g,V());left.Margin=M(0,0,24);
            var head=Add(left,G(0,-1,0,0));
            Add(head,Avatar(current,44));
            var names=Add(head,V(),1);names.Margin=M(12,0,10);
            Add(names,T(current.Title,18,ink,true));
            Add(names,T(current.IsApi?current.BaseUrl:current.Email==""?"尚未核对邮箱":current.Email,12.5,muted)).Margin=M(0,2);
            if(current.Plan!="")Add(head,Pill(current.Plan.ToUpperInvariant(),accent,tint),2);
            Add(head,Btn("","refresh-cw",()=>Refresh(current),2,current.IsApi?"核对本机网关配置":"刷新登录状态和额度"),3).Margin=M(8);
            var detail=Add(left,H());detail.Margin=M(0,10,0,7);
            Add(detail,Icon("monitor",muted,15));Add(detail,T(DesktopText(current),12.5,muted)).Margin=M(6,0,22);
            Add(detail,Icon("square-terminal",Ready(current)?accent:muted,15));
            Add(detail,T("CLI "+current.State,12.5,Ready(current)?accent:orange)).Margin=M(6);
            if(current.IsApi){
                Add(left,T("默认模型    "+current.ApiModel,13,accent,true)).Margin=M(0,4,0,7);
                Add(left,T("新对话会经过中转站。切换前请核对目标窗口。",12,muted));
            }else{Add(left,Meter("5 小时额度",current.Usage.Five));Add(left,Meter("每周额度",current.Usage.Week));}
            var actions=V();actions.Margin=M(20);
            Add(g,Box(actions,Brushes.Transparent,0,0,line),1).BorderThickness=M(1);
            Add(actions,Btn("启动 Desktop","monitor",()=>LaunchDesktop(current)));
            Add(actions,Btn("启动 CLI","square-terminal",()=>LaunchCli(current))).Margin=M(0,8);
            if(current.IsApi)Add(actions,Btn("模型与连接","settings-2",()=>EditApi(current),3)).Margin=M(0,8);
            else Add(actions,Btn(Ready(current)?"核对桌面账号":"前往授权",Ready(current)?"circle-check":"log-in",()=>{if(Ready(current))Verify(current);else Edit(current);},3)).Margin=M(0,8);
            Add(area,top);
        }else{
            var empty=V();empty.HorizontalAlignment=HorizontalAlignment.Center;
            Add(empty,T("添加你的第一个账号",18,ink,true));Add(empty,T("点击右上角「新增账号」，保存后再授权。",13,muted)).Margin=M(0,10);
            Add(area,Card(empty,40));
        }
        var controls=Add(area,G(0,-1,0,218),0,1);
        Add(controls,T("全部账号",15,ink,true));
        Add(controls,T("官方额度 · 每分钟更新",12,muted),1).Margin=M(12);
        allRefresh=Add(controls,Btn("刷新全部","refresh-cw",()=>PollLimits(true),2,"重新读取所有账号的登录状态和额度"),2);
        allRefresh.IsEnabled=!quotaBusy;allRefresh.Margin=M(0,0,10);
        var search=searchInput=Field(filter);
        var box=Add(controls,Input(search,"搜索邮箱、昵称或标签","search"),3);box.VerticalAlignment=VerticalAlignment.Center;
        search.TextChanged+=delegate{filter=search.Text;FillRows();};
        rows=new StackPanel();FillRows();
        var list=Add(area,Card(Scroll(rows),4),0,2);list.VerticalAlignment=VerticalAlignment.Stretch;
    }
    void FillRows(){
        rows.Children.Clear();
        foreach(var a in m.Accounts.Where(x=>x.Search(filter))){
            bool selected=m.Selected==a.Id;
            var row=G(25,42,-1,74,123,207,80,37);row.Height=87;row.Margin=M(9,0,8);
            var grip=Add(row,Icon("grip-vertical",muted,16));grip.Cursor=Cursors.SizeAll;grip.ToolTip="拖动此处调整排序";
            grip.MouseMove+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed)DragDrop.DoDragDrop(grip,new DataObject("GPTSwitchId",a.Id),DragDropEffects.Move);};
            Add(row,Avatar(a,35),1);
            var label=Add(row,V(),2);label.Margin=M(6,0,12);
            var name=Add(label,G(-1,0));
            Add(name,T(a.Title+(m.Favorite==a.Id?"   ★":""),14,selected?accent:ink,true));
            if(a.Tags!=""){var p=Add(name,Pill(a.Tags),1);p.MaxWidth=84;}
            Add(label,T(a.IsApi?a.ApiModel:a.Email==""?"未绑定邮箱":a.Email,12,muted)).Margin=M(0,3);
            label.ToolTip=a.Note==""?a.Home:a.Note+"\n"+a.Home;
            Add(row,T(a.Plan==""?"—":a.Plan.ToUpperInvariant(),12,muted,true),3);
            var st=Add(row,V(),4);
            Add(st,T("CLI "+a.State,12,Ready(a)?accent:orange));
            Add(st,T(DesktopText(a),11.5,muted)).Margin=M(0,3);
            Add(st,T(Time(a.Last),11,muted)).ToolTip="最近切换时间";
            Add(row,a.IsApi?ApiDetails(a):CompactLimits(a),5).Margin=M(0,0,15);
            var action=Add(row,Btn(Ready(a)?(selected?"再切换":"切换"):a.IsApi?"设置":"授权",null,()=>{if(Ready(a))Switch(a);else Edit(a);},selected?3:0),6);action.Margin=M(3,0,8);
            Add(row,Btn("","ellipsis",()=>Edit(a),2,"编辑账号与默认设置"),7);
            var br=Add(rows,Box(row,selected?tint:paper,9));br.AllowDrop=true;
            br.MouseEnter+=delegate{br.Background=selected?tint:soft;};br.MouseLeave+=delegate{br.Background=selected?tint:paper;};
            br.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)Switch(a);};
            br.Drop+=(s,e)=>{
                var src=m.Accounts.Find(x=>x.Id==(string)e.Data.GetData("GPTSwitchId"));
                if(src==null||src==a)return;
                int pos=m.Accounts.IndexOf(a);m.Accounts.Remove(src);m.Accounts.Insert(pos,src);Save();FillRows();UpdateTray();
            };
        }
        if(rows.Children.Count==0){var t=Add(rows,T("没有匹配的账号",13,muted));t.HorizontalAlignment=HorizontalAlignment.Center;t.Margin=M(0,28);}
    }
    void History(Grid area){
        var list=new StackPanel();Add(list,T("切换记录",19,ink,true)).Margin=M(4,4,0,18);
        if(m.History.Count==0)Add(list,T("还没有切换记录。",14,muted));
        foreach(var item in m.History){
            var row=G(160,148,-1);row.Height=52;row.Margin=M(16,0,16);
            Add(row,T(new DateTime(item.When).ToString("yyyy-MM-dd HH:mm"),12,muted));
            Add(row,T(item.Title,13,ink,true),1);Add(row,T(item.Result,12.5,muted),2).ToolTip=item.Result;
            Add(list,Box(row,paper,8)).Margin=M(0,0,0,3);
        }
        Add(area,Scroll(list));
    }
}
}
