using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
[assembly: AssemblyTitle("GPTSwitch 安装程序")]
[assembly: AssemblyVersion("2.2.0.0")]
class Setup {
    static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Programs\GPTSwitch");
    static readonly string Exe=Path.Combine(Root,"GPTSwitch.exe"), Uninstaller=Path.Combine(Root,"Uninstall.exe");
    static readonly string Shortcut=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"GPTSwitch.lnk");
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\GPTSwitch";
    static void Extract(string dir,string name){
        Directory.CreateDirectory(dir);
        string dest=Path.Combine(dir,name),part=dest+".part";
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var output=File.Create(part))stream.CopyTo(output);
        if(File.Exists(dest))File.Replace(part,dest,null);else File.Move(part,dest);
    }
    static bool Running(){
        Mutex gate;
        if(!Mutex.TryOpenExisting(@"Local\GPTSwitch.Manager.2",out gate))return false;
        gate.Dispose();return true;
    }
    static void Link(){
        var shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        var link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{Shortcut});
        link.GetType().InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{Exe});
        link.GetType().InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Root});
        link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
    }
    static void Install(){
        Extract(Root,"GPTSwitch.exe");Extract(Root,"Lucide-LICENSE.txt");
        File.Copy(Application.ExecutablePath,Uninstaller,true);
        Link();
        using(var key=Registry.CurrentUser.CreateSubKey(Key)){
            key.SetValue("DisplayName","GPTSwitch");key.SetValue("DisplayVersion","2.2.0");
            key.SetValue("DisplayIcon",Exe);key.SetValue("InstallLocation",Root);
            key.SetValue("UninstallString","\""+Uninstaller+"\" /uninstall");
            key.SetValue("NoModify",1);key.SetValue("NoRepair",1);
        }
    }
    static void Remove(){
        for(int i=0;i<40&&File.Exists(Uninstaller);i++)try{File.Delete(Uninstaller);}catch(IOException){Thread.Sleep(150);}catch(UnauthorizedAccessException){Thread.Sleep(150);}
        if(File.Exists(Uninstaller))throw new IOException();
        File.Delete(Shortcut);File.Delete(Exe);File.Delete(Path.Combine(Root,"Lucide-LICENSE.txt"));
        using(var run=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true)){
            if(run!=null&&Convert.ToString(run.GetValue("GPTSwitch")).Contains(Exe))run.DeleteValue("GPTSwitch",false);
        }
        Registry.CurrentUser.DeleteSubKeyTree(Key,false);
        if(Directory.Exists(Root)&&Directory.GetFileSystemEntries(Root).Length==0)Directory.Delete(Root);
    }
    [STAThread]static int Main(string[] args){
        bool test=args.Length==2&&args[0]=="/extract-test";
        try{
            if(test){
                if(Directory.Exists(args[1]))return 2;
                Extract(args[1],"GPTSwitch.exe");Extract(args[1],"Lucide-LICENSE.txt");return 0;
            }
            Application.EnableVisualStyles();
            if(Running()){MessageBox.Show("请先从托盘退出 GPTSwitch，再继续。");return 1;}
            if(args.Length==1&&args[0]=="/uninstall"){
                if(MessageBox.Show("卸载 GPTSwitch？所有账号记录、认证和聊天目录均保留。","GPTSwitch",MessageBoxButtons.OKCancel)!=DialogResult.OK)return 0;
                string temp=Path.Combine(Path.GetTempPath(),"GPTSwitch-Uninstall-"+Guid.NewGuid().ToString("N")+".exe");
                File.Copy(Application.ExecutablePath,temp);
                Process.Start(temp,"/finish-uninstall");return 0;
            }
            if(args.Length==1&&args[0]=="/finish-uninstall"&&Path.GetFileName(Application.ExecutablePath).StartsWith("GPTSwitch-Uninstall-")){
                Remove();return 0;
            }
            using(var form=new Form{Text="安装 GPTSwitch",StartPosition=FormStartPosition.CenterScreen,Font=new Font("Microsoft YaHei UI",10),BackColor=Color.White,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(505,246)}){
                form.Controls.Add(new Label{Text="GPTSwitch",Font=new Font("Segoe UI",20,FontStyle.Bold),Left=25,Top=20,AutoSize=true});
                var label=new Label{Text="为当前用户安装，并添加开始菜单快捷方式。\n\n"+Root,Left=28,Top=78,Width=456,Height=89};form.Controls.Add(label);
                var button=new Button{Text="安装",Left=345,Top=179,Width=130,Height=39,BackColor=Color.FromArgb(8,123,103),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
                bool installed=false;
                button.Click+=delegate{
                    if(installed){Process.Start(Exe);form.Close();return;}
                    try{Install();installed=true;button.Text="打开 GPTSwitch";label.Text="安装完成。可以从开始菜单打开 GPTSwitch。";}
                    catch{label.Text="安装失败。请退出管理器，并检查安装目录和当前用户权限。";}
                };
                form.Controls.Add(button);Application.Run(form);
            }
            return 0;
        }catch{if(!test)MessageBox.Show("操作未完成，请检查安装目录权限。","GPTSwitch");return 1;}
    }
}
