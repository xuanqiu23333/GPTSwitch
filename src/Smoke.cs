using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
namespace Switcher {
partial class MainView {
    // Offline layout regression harness. No profile discovery, live logins, registry or tray.
    internal static int Smoke(string dest){
        var app=new Application();
        var m=new Model{Discover=false};
        var a=new Profile{Id="sample-a",Name="个人账号",Email="alice@example.invalid",State="本机已登录",Home=dest};
        var b=new Profile{Id="sample-b",Name="工作账号",Email="work@example.invalid",State="本机已登录",Home=dest};
        m.Accounts.Add(a);m.Accounts.Add(b);m.Favorite=a.Id;
        var view=new MainView(m,true);
        view.runtime="演示数据 · 仅供界面预览";
        foreach(string s in new[]{"accounts","dark","settings","edit","history","verify","relay","preview","api","api-dark","api-home","empty"}){
            if(s=="dark"){m.Dark=true;m.Selected=a.Id;}
            if(s=="settings")view.page=2;
            if(s=="edit"){view.page=3;view.editing=a;m.Dark=false;}
            if(s=="history")view.page=1;
            if(s=="verify")view.page=4;
            if(s=="relay"){
                view.page=5;view.relayFrom=a;view.relayTo=b;
                view.threadList.Add(new Conversation{Title="界面测试",Folder=dest});
            }
            if(s=="preview"){
                view.preview=new Snapshot{Source=view.threadList[0]};
                view.preview.Turns.Add(new Exchange{Question="预览布局检查",Answer="离线测试"});
            }
            if(s=="api"){view.page=6;view.editing=null;}
            if(s=="api-dark")m.Dark=true;
            if(s=="api-home"){
                m.Dark=false;view.page=0;
                var api=new Profile{Name="示例网关",BaseUrl="https://example.invalid/v1",ApiModel="example-chat",Home=dest,Plan="API",State="已配置"};
                m.Accounts.Insert(0,api);m.Selected=api.Id;
            }
            if(s=="empty"){view.page=0;m.Accounts.Clear();}
            view.Render();
            var root=(FrameworkElement)view.Content;
            root.Measure(new Size(960,680));root.Arrange(new Rect(0,0,960,680));root.UpdateLayout();
            var bmp=new RenderTargetBitmap(960,680,96,96,PixelFormats.Pbgra32);bmp.Render(root);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
            using(var output=File.Create(Path.Combine(dest,s+".png")))enc.Save(output);
        }
        app.Shutdown();return 0;
    }
}
}
