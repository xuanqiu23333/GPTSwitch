using System;
using System.Linq;
using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;

namespace Switcher {
partial class MainView {
    void EditApi(Profile a){if(busy)return;editing=a;Go(6);}
    FrameworkElement ApiDetails(Profile a){
        var panel=V();
        Add(panel,T(new Uri(a.BaseUrl).Authority,12,muted)).ToolTip=a.BaseUrl;
        Add(panel,T("Responses API",12,muted)).Margin=M(0,4);
        return panel;
    }
    void ApiPage(Grid area){
        var old=editing;
        bool fresh=old==null;
        var a=old??new Profile();
        var wrapper=G(-1);
        wrapper.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        wrapper.RowDefinitions.Add(new RowDefinition());
        wrapper.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var title=Add(wrapper,G(0,0,-1,0));
        Add(title,T(fresh?"添加中转站":"编辑中转站",19,ink,true));
        Add(title,Pill("Responses API",accent,tint),1).Margin=M(12);
        if(fresh)Add(title,Btn("改用 ChatGPT 登录","user-round",()=>Edit(null),2),3);
        else Add(title,Btn("删除记录","trash-2",()=>{
            if(MessageBox.Show(this,"从账号列表移除此中转站？保留本地对话目录和历史备份。","删除中转站",MessageBoxButton.OKCancel,MessageBoxImage.Warning)!=MessageBoxResult.OK)return;
            var copy=m.Accounts.ToList();var selected=m.Selected;var favId=m.Favorite;
            m.Remove(a);
            if(!Save()){m.Accounts=copy;m.Selected=selected;m.Favorite=favId;return;}
            Go(0);
        },4),3);
        var columns=Add(wrapper,G(-1.08,26,-1),0,1);columns.Margin=M(0,12,0,12);
        var left=new StackPanel();Add(columns,Scroll(left));
        var name=Pair(left,"名称",a.Name,"例如 工作网关",35);
        var url=Pair(left,"Base URL",a.BaseUrl,"https://…/v1",500);
        url.IsReadOnly=!fresh;
        if(!fresh)url.ToolTip="为保护已保存的密钥，换地址请新建中转站。";
        var lineKey=Add(left,G(-1,0));
        Add(lineKey,T("API Key",12.5,muted,true));
        var secret=new PasswordBox{MaxLength=4096,BorderThickness=M(),Background=Brushes.Transparent,Foreground=ink,CaretBrush=ink,Height=24,VerticalContentAlignment=VerticalAlignment.Center};
        var host=G(-1);
        var hint=Add(host,T(fresh?"从控制台复制 API Key":"留空沿用已加密的密钥",13,muted));
        hint.IsHitTestVisible=false;Add(host,secret);
        var frame=Add(left,Box(host,paper,8,0,line));frame.Padding=M(10,4,10,4);frame.Margin=M(0,4,0,5);
        secret.GotKeyboardFocus+=delegate{frame.BorderBrush=accent;};secret.LostKeyboardFocus+=delegate{frame.BorderBrush=line;};
        secret.PasswordChanged+=delegate{hint.Visibility=secret.Password.Length==0?Visibility.Visible:Visibility.Hidden;Notice("");};
        Add(left,T("由 Windows 加密保存，仅供此中转站使用。",11.5,muted)).Margin=M(0,0,0,11);
        var model=Pair(left,"默认模型",a.ApiModel,"从右侧选择或输入模型 ID",160);
        var fav=Add(left,new CheckBox{Content="设为默认账号",Foreground=ink,IsChecked=m.Favorite==a.Id||m.Accounts.Count==0});
        var right=Add(columns,G(-1),2);
        foreach(int h in new[]{36,45,0,24})right.RowDefinitions.Add(new RowDefinition{Height=h==0?new GridLength(1,GridUnitType.Star):new GridLength(h)});
        var header=Add(right,G(-1,0));var count=Add(header,T("",14,ink,true));
        var search=Field("",160);
        var searchHost=Add(right,Input(search,"搜索模型","search"),0,1);searchHost.VerticalAlignment=VerticalAlignment.Center;
        var rowsPanel=new StackPanel();
        var list=Scroll(rowsPanel);
        Add(right,Box(list,paper,8,4,line),0,2);
        var caption=Add(right,T("",11.5,muted),0,3);
        var catalog=a.Catalog??new string[0];
        string origin=fresh?"未获取":"本地列表";
        Action redraw=()=>{
            rowsPanel.Children.Clear();
            count.Text="模型列表  ·  "+catalog.Length;
            caption.Text=origin+"  ·  图像和专用模型仅供复制 ID";
            foreach(bool chat in new[]{true,false}){
                var subset=catalog.Where(x=>Gateway.Chat(x)==chat&&x.IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                if(subset.Length==0)continue;
                Add(rowsPanel,T((chat?"对话候选":"图像与专用")+"  ·  "+subset.Length,11.5,muted,true)).Margin=M(9,6,0,4);
                foreach(string id in subset){
                    bool chosen=chat&&model.Text.Trim()==id;
                    var row=G(-1,0);row.Height=30;row.Margin=M(9,0,9);
                    Add(row,T(id,12.5,chosen?accent:chat?ink:muted,chosen));
                    if(chosen||!chat)Add(row,Icon(chat?"check":"layers",chosen?accent:muted,14),1);
                    var box=Add(rowsPanel,Box(row,chosen?tint:paper,5));
                    box.Cursor=System.Windows.Input.Cursors.Hand;box.ToolTip=chat?"设为默认模型 · "+id:"复制模型 ID · "+id;
                    box.MouseEnter+=delegate{box.Background=chosen?tint:soft;};
                    box.MouseLeave+=delegate{box.Background=chosen?tint:paper;};
                    box.MouseLeftButtonUp+=delegate{
                        if(chat){model.Text=id;Notice("已选 "+id+"，请测试连接或保存。");}
                        else try{Clipboard.SetText(id);Notice("已复制模型 ID。图像与专用模型不能设为 Codex 默认模型。");}catch{Notice("剪贴板暂不可用。");}
                    };
                }
            }
            if(rowsPanel.Children.Count==0)Add(rowsPanel,T(catalog.Length==0?"请获取模型列表，也可以直接填写模型 ID。":"没有匹配项",12,muted)).Margin=M(8,16);
        };
        search.TextChanged+=delegate{redraw();list.ScrollToTop();};
        model.TextChanged+=delegate{redraw();Notice("");};
        url.TextChanged+=delegate{
            secret.Clear();catalog=new string[0];origin="未获取";redraw();Notice("");
        };
        redraw();
        var footer=Add(wrapper,G(-1,0,0,0),0,2);
        Add(footer,T("测试会向所填地址发送一条简短请求，可能消耗额度。",11.5,muted));
        Action<bool> requestApi=async test=>{
            if(busy)return;
            string endpoint,token,id=model.Text.Trim();
            try{
                endpoint=Gateway.Normalize(url.Text);
                if(test&&!Gateway.Chat(id))throw new ArgumentException("请填写对话模型 ID。");
                token=Gateway.KeyFor(old,endpoint,secret.Password.Trim());
            }catch(ArgumentException ex){Notice(ex.Message);return;}catch{Notice("请重新填写此中转站的 API Key。");return;}
            busy=true;area.IsEnabled=false;
            Notice(test?"正在测试 "+id+" 的 Responses 接口…":"正在获取模型列表…");
            try{
                string body=await Task.Run(()=>Gateway.Request(endpoint,token,test?id:null));
                if(test){
                    Notice(Gateway.Completed(body)?"测试通过 · "+id+" 已完成 Responses 请求。":"未返回已完成的 Responses 结果，请核对模型与协议。");
                }else{
                    catalog=Gateway.Models(body);origin="接口返回";search.Clear();
                    if(!catalog.Contains(id)||!Gateway.Chat(id))model.Text=catalog.FirstOrDefault(Gateway.Chat)??"";
                    redraw();list.ScrollToTop();
                    Notice("已读取 "+catalog.Length+" 个模型。请再测试选中的对话模型。");
                }
            }catch(WebException ex){Notice(Gateway.Reason(ex));}
            catch{Notice(test?"响应格式不匹配，请确认支持流式 Responses。":"没有读到模型列表，可手动填写模型 ID。");}
            finally{busy=false;area.IsEnabled=true;}
        };
        Add(header,Btn("获取模型","refresh-cw",()=>requestApi(false),3),1);
        Add(footer,Btn("测试连接","zap",()=>requestApi(true),3),1);
        Add(footer,Btn("取消",null,()=>Go(0)),2).Margin=M(9,0,9);
        Add(footer,Btn("保存","check",()=>{
            if(busy)return;
            try{
                string endpoint=Gateway.Normalize(url.Text);
                string id=model.Text.Trim();
                if(!Gateway.Chat(id))throw new ArgumentException("请选择对话模型或输入有效的对话模型 ID。");
                string input=secret.Password.Trim();
                string key=Gateway.KeyFor(old,endpoint,input);
                if(!fresh&&(input!=""||id!=old.ApiModel)&&Codex.DesktopPid(old)>0){
                    Notice("请先正常退出此中转站的 Desktop 窗口，再修改密钥或默认模型。");return;
                }
                var draft=new Profile{Id=a.Id,Name=name.Text.Trim()==""?new Uri(endpoint).Host:name.Text.Trim(),
                    Plan="API",Home=fresh?Store.NewHome():a.Home,BaseUrl=endpoint,ApiModel=id,
                    Last=a.Last,Catalog=catalog,State="已配置"};
                draft.ProtectedKey=Gateway.Encrypt(draft,key);
                int index=fresh?m.Accounts.Count:m.Accounts.IndexOf(old);
                string preferred=m.Favorite;
                Gateway.Commit(draft,old,()=>{
                    if(fresh)m.Accounts.Add(draft);else m.Accounts[index]=draft;
                    if(fav.IsChecked==true)m.Favorite=draft.Id;else if(m.Favorite==draft.Id)m.Favorite="";
                    try{Store.Save(m);}
                    catch{if(fresh)m.Accounts.Remove(draft);else m.Accounts[index]=old;m.Favorite=preferred;throw;}
                });
                secret.Clear();editing=null;filter="";quotaEpoch++;
                Done("已保存 "+draft.Title+" · 点击「切换」进入独立环境。已有会话保持原样。");
            }catch(ArgumentException ex){Notice(ex.Message);}
            catch{Notice("保存失败，请检查密钥、目录权限和中转站的 config.toml。");}
        },1),3);
        Add(area,Card(wrapper,18));
    }
}
}
