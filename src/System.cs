using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
[assembly: System.Reflection.AssemblyVersion("2.2.0.0")]
namespace Switcher {
partial class MainView {
    Forms.NotifyIcon tray;
    Window quick;
    IntPtr hwnd;
    DispatcherTimer timer;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Exe {get{return System.Reflection.Assembly.GetExecutingAssembly().Location;}}
    void InitSystem(){
        hwnd=new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd).AddHook(Hook);
        tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Exe),Visible=!smoke};
        tray.DoubleClick+=delegate{ShowMain();};UpdateTray();
        Bind(m.Hotkeys,m.Keys);
        timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};
        bool polling=false;
        timer.Tick+=async delegate{
            if(busy||polling)return;polling=true;
            try{
                var profiles=m.Accounts.ToArray();
                var result=await Task.Run(()=>Codex.DesktopPids(profiles));
                if(busy)return;
                bool changed=profiles.Any(x=>Pid(x)!=result[x.Id]);pids=result;
                foreach(var a in profiles)if(a.ConfirmedPid!=Pid(a))a.ConfirmedPid=0;
                if(changed&&page==0&&next==null&&!(Keyboard.FocusedElement is TextBox))Render();
            }finally{polling=false;}
        };
        timer.Start();
        BeginPolling();
    }
    void ShutdownSystem(){
        closing=true;quotaEpoch++;if(quotaClock!=null)quotaClock.Stop();if(timer!=null)timer.Stop();Unbind();
        if(tray!=null){tray.Visible=false;tray.Dispose();}
        if(quick!=null)quick.Close();
    }
    void ShowMain(){Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();}
    void UpdateTray(){
        if(tray==null)return;
        var a=m.Current;
        string title="GPTSwitch · "+(a==null?"未选择":a.Title);
        tray.Text=title.Substring(0,Math.Min(62,title.Length));
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("打开 GPTSwitch",null,delegate{ShowMain();});
        menu.Items.Add("快速切换",null,delegate{Quick();});
        menu.Items.Add(new Forms.ToolStripSeparator());
        foreach(var profile in m.Accounts){
            var item=new Forms.ToolStripMenuItem(profile.Title.Replace("&","&&")){Checked=profile==a};
            item.Click+=delegate{Switch(profile);};menu.Items.Add(item);
        }
        menu.Items.Add(new Forms.ToolStripSeparator());
        if(a!=null){
            menu.Items.Add("启动 Desktop",null,delegate{LaunchDesktop(a);});
            menu.Items.Add("启动 CLI",null,delegate{LaunchCli(a);});
        }
        menu.Items.Add("退出 GPTSwitch",null,delegate{Close();});
        var old=tray.ContextMenuStrip;tray.ContextMenuStrip=menu;
        if(old!=null)Dispatcher.BeginInvoke(new Action(old.Dispose));
    }
    IntPtr Hook(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
        if(msg==0x312){
            int idx=wp.ToInt32()-100;
            if(idx==0)ShowMain();else if(idx==1)Quick();
            else if(idx>=2&&idx-2<m.Accounts.Count)Switch(m.Accounts[idx-2]);
            handled=true;
        }
        if(msg==Program.ActivateMessage){ShowMain();handled=true;}
        return IntPtr.Zero;
    }
    static bool ParseKey(string s,out uint mod,out uint code){
        mod=0;code=0;
        if(String.IsNullOrWhiteSpace(s))return true;
        string[] keys=s.ToUpperInvariant().Split('+');
        foreach(string k in keys.Take(keys.Length-1)){
            switch(k.Trim()){case "ALT":mod|=1;break;case "CTRL":mod|=2;break;case "SHIFT":mod|=4;break;case "WIN":mod|=8;break;default:return false;}
        }
        string str=keys.Last().Trim();
        if(str.Length==1&&"ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".Contains(str))code=str[0];
        else{int n;if(str.StartsWith("F")&&Int32.TryParse(str.Substring(1),out n)&&n>=1&&n<=24)code=(uint)(111+n);}
        return mod!=0&&code!=0;
    }
    void Unbind(){if(hwnd!=IntPtr.Zero)for(int i=0;i<11;i++)UnregisterHotKey(hwnd,100+i);}
    bool Bind(string text,bool enabled){
        Unbind();conflict="";
        if(!enabled)return true;
        var keys=text.Split(',');
        var seen=new HashSet<ulong>();
        for(int i=0;i<keys.Length;i++){
            uint mod,code;
            if(!ParseKey(keys[i],out mod,out code)){conflict="快捷键格式有误 · "+keys[i];break;}
            if(code==0)continue;
            if(!seen.Add(((ulong)mod<<32)|code)||!RegisterHotKey(hwnd,300+i,mod|0x4000,code)){conflict="快捷键冲突 · "+keys[i];break;}
            UnregisterHotKey(hwnd,300+i);
        }
        if(conflict!="")return false;
        for(int i=0;i<keys.Length;i++){
            uint mod,code;ParseKey(keys[i],out mod,out code);
            if(code!=0&&!RegisterHotKey(hwnd,100+i,mod|0x4000,code)){Unbind();conflict="无法注册 · "+keys[i];return false;}
        }
        return true;
    }
    void Settings(Grid area){
        var content=new StackPanel();
        Add(content,T("偏好设置",19,ink,true)).Margin=M(0,0,0,14);
        var g=Add(content,G(-1,-1,-1));
        bool auto=!smoke&&Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,"GPTSwitch",null)!=null;
        var checks=new CheckBox[3];string[] labels={"最小化到托盘","登录 Windows 时启动","启用全局快捷键"};
        for(int i=0;i<3;i++)checks[i]=Add(g,new CheckBox{Content=labels[i],IsChecked=new[]{m.Tray,auto,m.Keys}[i],Foreground=ink},i);
        Add(content,T("全局快捷键",15,ink,true)).Margin=M(0,21,0,5);
        Add(content,T("可组合 Ctrl、Alt、Shift、Win 与字母、数字或功能键。留空可关闭单项。",12,muted)).Margin=M(0,0,0,12);
        string[] keys=m.Hotkeys.Split(',');var inputs=new List<TextBox>();
        for(int i=0;i<11;i+=3){
            var line=Add(content,G(-1,16,-1,16,-1));line.Margin=M(0,0,0,8);
            for(int j=0;j<3&&i+j<11;j++){
                int k=i+j;var pair=Add(line,G(76,-1),j*2);
                Add(pair,T(k==0?"主界面":k==1?"切换面板":"账号 "+(k-1),12.5,muted));
                var field=Field(keys[k],40);inputs.Add(field);Add(pair,Input(field,"关闭"),1);
            }
        }
        var pref=Add(content,G(-1,0));
        var paths=Add(pref,V());
        Add(paths,T("CLI   "+(Codex.Cli==""?"未找到":Codex.Cli),12,muted));
        Add(paths,T("本地记录   "+Store.Root,12,muted)).Margin=M(0,4);
        Add(pref,Btn("保存设置","check",()=>{
            string value=String.Join(",",inputs.Select(x=>x.Text.Trim()));
            bool use=checks[2].IsChecked==true;
            if(value.Split(',').Length!=11){Notice("快捷键不能包含逗号。");return;}
            if(!Bind(value,use)){string why=conflict;Bind(m.Hotkeys,m.Keys);Notice(why+"，原设置保持不变。");return;}
            try{
                using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
                    if(checks[1].IsChecked==true)key.SetValue("GPTSwitch","\""+Exe+"\" --tray");
                    else key.DeleteValue("GPTSwitch",false);
                }
                m.Tray=checks[0].IsChecked==true;m.Keys=use;m.Hotkeys=value;
                if(Save())Notice("设置已保存。");
            }catch{Bind(m.Hotkeys,m.Keys);Notice("未能更新开机启动设置。");}
        },1),1);
        Add(area,Card(Scroll(content),22));
    }
    void Quick(){
        if(busy)return;
        if(quick!=null){quick.Activate();return;}
        var w=quick=new Window{Width=530,Height=362,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Topmost=true,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=bg,FontFamily=FontFamily};
        var grid=G(-1);
        grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(52)});grid.RowDefinitions.Add(new RowDefinition());grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(27)});
        var search=Field("");search.FontSize=16;
        Add(grid,Input(search,"输入昵称、邮箱或标签","search")).Margin=M(0,0,0,10);
        var items=Add(grid,new ListBox{Background=bg,BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch},0,1);
        Add(grid,T("↑ ↓ 选择账号      Enter 切换      Esc 关闭",12,muted),0,2);
        Action fill=()=>{
            items.Items.Clear();
            foreach(var a in m.Accounts.Where(x=>x.Search(search.Text))){
                var row=G(44,-1,80);row.Height=55;
                Add(row,Avatar(a,35));var names=Add(row,V(),1);
                Add(names,T(a.Title,14,ink,true));Add(names,T(a.Subtitle,12,muted));
                Add(row,T(a.State,12,muted),2);
                items.Items.Add(new ListBoxItem{Content=row,Tag=a,Background=paper});
            }
            items.SelectedIndex=items.Items.Count>0?0:-1;
        };
        Action accept=()=>{var x=items.SelectedItem as ListBoxItem;if(x!=null){var a=(Profile)x.Tag;w.Close();Switch(a);}};
        search.TextChanged+=delegate{fill();};items.MouseDoubleClick+=delegate{accept();};
        w.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape)w.Close();
            else if(e.Key==Key.Enter)accept();
            else if(e.Key==Key.Down||e.Key==Key.Up){
                items.SelectedIndex=Math.Min(items.Items.Count-1,Math.Max(0,items.SelectedIndex+(e.Key==Key.Down?1:-1)));
                items.ScrollIntoView(items.SelectedItem);
            }else return;
            e.Handled=true;
        };
        fill();w.Content=Box(grid,bg,10,16,line);w.Closed+=delegate{quick=null;};w.Show();w.Activate();search.Focus();
    }
}
static class Program {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")]static extern bool PostMessage(IntPtr target,int msg,IntPtr w,IntPtr l);
    internal static int ActivateMessage=RegisterWindowMessage("GPTSwitch.Manager.Activate.2");
    [STAThread] public static int Main(string[] args){
        try{
            if(args.Length==2&&args[0]=="--render-test")return MainView.Smoke(args[1]);
            if(args.Contains("--cli")){
                var a=Store.Load().Current;
                if(a==null||!Codex.Read(a,false).Apply(a))return 2;
                Codex.Terminal(a);return 0;
            }
            bool first;
            using(var mutex=new Mutex(true,@"Local\GPTSwitch.Manager.2",out first)){
                if(!first){PostMessage(new IntPtr(65535),ActivateMessage,IntPtr.Zero,IntPtr.Zero);return 0;}
                var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                var window=new MainView(Store.Load());
                if(args.Contains("--tray"))window.Loaded+=delegate{window.Hide();};
                return app.Run(window);
            }
        }catch(Exception e){
            if(args.Contains("--render-test")){File.WriteAllText(Path.Combine(args[1],"render-error.txt"),e.GetType().Name+"\n"+e.StackTrace);return 3;}
            MessageBox.Show("GPTSwitch 启动失败。请检查本地配置和 Codex 安装。原记录不会被覆盖。","GPTSwitch");return 1;
        }
    }
}
}
