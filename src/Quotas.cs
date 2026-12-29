using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;

namespace Switcher {
partial class MainView {
    Button allRefresh;
    TextBox searchInput;
    int quotaEpoch;
    bool quotaBusy,closing;
    DateTime lastPoll=DateTime.MinValue;
    DispatcherTimer quotaClock;
    void BeginPolling(){
        if(smoke)return;
        quotaClock=new DispatcherTimer{Interval=TimeSpan.FromSeconds(60)};
        quotaClock.Tick+=delegate{PollLimits(false);};
        quotaClock.Start();
        Activated+=delegate{if(IsLoaded)PollLimits(false);};
    }
    async void PollLimits(bool manual){
        if(smoke||closing||quotaBusy||busy||page!=0||next!=null||!IsVisible||WindowState==WindowState.Minimized)return;
        if(!manual&&(DateTime.UtcNow-lastPoll).TotalSeconds<55)return;
        var accounts=m.Accounts.Where(a=>!a.IsApi&&(manual||a.Email!=""||Ready(a))).ToList();
        if(accounts.Count==0){if(manual)Notice("中转站额度请在对应控制台查看。");return;}
        int epoch=quotaEpoch;
        lastPoll=DateTime.UtcNow;
        quotaBusy=true;
        if(allRefresh!=null)allRefresh.IsEnabled=false;
        if(manual)Notice("正在刷新所有账号的额度…");
        try{
            using(var gate=new SemaphoreSlim(2)){
                var results=await Task.WhenAll(accounts.Select(async a=>{
                    await gate.WaitAsync();
                    try{
                        if(epoch!=quotaEpoch||closing)return null;
                        return await Task.Run(()=>Codex.Read(a,true));
                    }finally{gate.Release();}
                }));
                if(epoch!=quotaEpoch||closing||page!=0||next!=null){lastPoll=DateTime.MinValue;return;}
                int count=0;bool changed=false;
                for(int i=0;i<results.Length;i++){
                    var a=accounts[i];var id=results[i];
                    if(id==null||!m.Accounts.Contains(a))continue;
                    var plan=a.Plan;var email=a.Email;
                    if(id.Apply(a)&&a.Usage.Updated!=default(DateTime))count++;
                    changed|=plan!=a.Plan||email!=a.Email;
                }
                if(manual)message="已获取 "+count+" / "+accounts.Count+" 个账号的额度"+(count<accounts.Count?"，其余额度暂不可用。":"。");
                if(accounts.Any(x=>x.State=="需重新授权"))message="有账号需重新授权，点击账号旁的「授权」处理。";
                if(changed&&!Save())message="状态已更新，本地记录保存失败。";
                bool focus=searchInput!=null&&searchInput.IsKeyboardFocused;
                int pos=focus?searchInput.CaretIndex:0;
                Render();
                if(focus){searchInput.Focus();searchInput.CaretIndex=pos;}
            }
        }catch{if(!closing&&page==0)Notice("本次额度查询失败，请稍后刷新。");}
        finally{quotaBusy=false;if(allRefresh!=null)allRefresh.IsEnabled=true;}
    }
    FrameworkElement CompactLimits(Profile a){
        var list=V();
        foreach(var item in new[]{new {Name="5 小时",Data=a.Usage.Five},new{Name="每周",Data=a.Usage.Week}}){
            var g=Add(list,G(43,-1,53));g.Height=22;
            Add(g,T(item.Name,11.5,muted));
            if(item.Data==null){
                var text=Add(g,T("暂不可用",11.5,muted),1);Grid.SetColumnSpan(text,2);text.HorizontalAlignment=HorizontalAlignment.Right;
                continue;
            }
            double pct=item.Data.Left;
            Brush color=pct<=10?red:pct<=30?orange:accent;
            var track=G();
            foreach(double n in new[]{pct,100-pct})track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(n,GridUnitType.Star)});
            if(pct>0)Add(track,Box(null,color,3));
            var bar=Add(g,Box(track,line,3),1);bar.Height=6;bar.VerticalAlignment=VerticalAlignment.Center;
            Add(g,T(pct.ToString("0.#")+"%",12,color,true),2).HorizontalAlignment=HorizontalAlignment.Right;
            if(item.Data.Reset>0&&item.Data.Reset<253402200000L){
                g.ToolTip="下次重置  "+new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(item.Data.Reset).ToLocalTime().ToString("MM/dd HH:mm");
                g.Background=Brushes.Transparent;
            }
        }
        Add(list,T(a.Usage.Updated==default(DateTime)?"尚无额度数据":a.Usage.Updated.ToString("HH:mm:ss")+" 更新",10.5,muted)).Margin=M(0,2);
        return list;
    }
}
}
