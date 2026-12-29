using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Animation;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using W=System.Windows;
namespace Switcher {
partial class MainView:Window {
    static SolidColorBrush B(string c){return (SolidColorBrush)new BrushConverter().ConvertFromString(c);}
    Brush bg,paper,ink,muted,line,soft,accent,tint,hover,red,orange;
    void Palette(){
        bool d=m.Dark;
        bg=B(d?"#141619":"#F7F8FA");paper=B(d?"#1D2025":"#FFFFFF");ink=B(d?"#F0F3F5":"#192128");muted=B(d?"#A0AAB6":"#646F7D");
        line=B(d?"#31363E":"#E2E6EC");soft=B(d?"#292D34":"#F0F3F6");hover=B(d?"#343942":"#E9EDF2");
        accent=B(d?"#62D8BC":"#087864");tint=B(d?"#163831":"#E6F6F0");red=B(d?"#FF9595":"#BD4046");orange=B(d?"#F2BD7A":"#A65E09");
        Background=bg;Foreground=ink;
    }
    static T Add<T>(Panel p,T item,int col=0,int row=0) where T:UIElement{
        Grid.SetColumn(item,col);Grid.SetRow(item,row);p.Children.Add(item);return item;
    }
    static Grid G(params double[] widths){
        Grid g=new Grid();
        foreach(double w in widths)g.ColumnDefinitions.Add(new ColumnDefinition{Width=w==0?GridLength.Auto:w<0?new GridLength(-w,GridUnitType.Star):new GridLength(w)});
        return g;
    }
    static StackPanel H(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
    static StackPanel V(){return new StackPanel{VerticalAlignment=VerticalAlignment.Center};}
    static Thickness M(double left=0,double top=0,double right=0,double bottom=0){return new Thickness(left,top,right,bottom);}
    TextBlock T(string text,double size=13,Brush color=null,bool bold=false){
        return new TextBlock{Text=text??"",FontSize=size,Foreground=color??ink,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    Border Box(UIElement content,Brush fill,double radius=10,double pad=0,Brush edge=null){
        return new Border{Background=fill,BorderBrush=edge,BorderThickness=new Thickness(edge==null?0:1),CornerRadius=new CornerRadius(radius),Padding=new Thickness(pad),Child=content};
    }
    Border Card(UIElement child,double pad=18){
        var b=Box(child,paper,14,pad,line);
        b.Effect=new DropShadowEffect{BlurRadius=9,ShadowDepth=2,Color=Colors.Black,Opacity=m.Dark?.11:.035};
        return b;
    }
    static readonly Dictionary<string,Geometry> icons=new Dictionary<string,Geometry>();
    internal static Geometry Shape(string name){
        Geometry cached;
        if(icons.TryGetValue(name,out cached))return cached;
        var group=new GeometryGroup();
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("icons."+name)){
            var doc=XDocument.Load(stream);
            foreach(var el in doc.Root.Elements()){
                Func<string,double> n=k=>(double?)el.Attribute(k)??0;
                switch(el.Name.LocalName){
                    case "path":group.Children.Add(Geometry.Parse((string)el.Attribute("d")));break;
                    case "circle":group.Children.Add(new EllipseGeometry(new Point(n("cx"),n("cy")),n("r"),n("r")));break;
                    case "line":group.Children.Add(new LineGeometry(new Point(n("x1"),n("y1")),new Point(n("x2"),n("y2"))));break;
                    case "rect":group.Children.Add(new RectangleGeometry(new Rect(n("x"),n("y"),n("width"),n("height")),n("rx"),n("rx")));break;
                    case "polyline":group.Children.Add(Geometry.Parse("M"+(string)el.Attribute("points")));break;
                }
            }
        }
        group.Freeze();return icons[name]=group;
    }
    new FrameworkElement Icon(string name,Brush color,double size=16){
        var cv=new Canvas{Width=24,Height=24};
        Add(cv,new Path{Data=Shape(name),Stroke=color,StrokeThickness=1.85,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
        return new Viewbox{Width=size,Height=size,Child=cv,VerticalAlignment=VerticalAlignment.Center};
    }
    static readonly ControlTemplate ButtonTemplate=(ControlTemplate)XamlReader.Parse(
        @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
          <Border Name='b' Background='{TemplateBinding Background}' BorderThickness='{TemplateBinding BorderThickness}' BorderBrush='{TemplateBinding BorderBrush}' CornerRadius='7' Padding='{TemplateBinding Padding}'>
          <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center'/></Border>
          <ControlTemplate.Triggers><Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='.65'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='.46'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#419F96'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    Button Btn(string title,string icon,Action click,int style=0,string tip=null){
        Brush fore=style==1?Brushes.White:style==3?accent:style==4?red:style==2?muted:ink;
        Brush fill=style==1?B("#087B67"):style==3?tint:style==2||style==4?Brushes.Transparent:paper;
        var h=H();
        if(!String.IsNullOrEmpty(icon))Add(h,Icon(icon,fore));
        if(!String.IsNullOrEmpty(title))Add(h,T(title,13,fore,style==1)).Margin=M(h.Children.Count>1?7:0);
        var b=new Button{Content=h,Template=ButtonTemplate,BorderBrush=style==0?line:Brushes.Transparent,BorderThickness=new Thickness(1),
            Height=34,VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand,Padding=M(title==""?8:12,0,title==""?8:12),Background=fill,ToolTip=tip};
        b.MouseEnter+=delegate{b.Background=style==1?B("#056451"):hover;};b.MouseLeave+=delegate{b.Background=fill;};
        b.Click+=delegate{click();};
        System.Windows.Automation.AutomationProperties.SetName(b,tip??title);
        return b;
    }
    TextBox Field(string text,int max=90){
        return new TextBox{Text=text??"",BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=ink,CaretBrush=ink,MaxLength=max,VerticalContentAlignment=VerticalAlignment.Center,FontSize=13,MinHeight=24};
    }
    Border Input(TextBox t,string hint,string icon=null){
        var g=G(0,-1);
        if(icon!=null)Add(g,Icon(icon,muted,15)).Margin=M(0,0,8);
        var help=Add(g,T(hint,13,muted),1);help.IsHitTestVisible=false;
        Action render=()=>help.Visibility=t.Text.Length==0?Visibility.Visible:Visibility.Hidden;
        t.TextChanged+=delegate{render();};render();
        Add(g,t,1);
        var b=Box(g,paper,8,0,line);b.Padding=M(10,4,10,4);
        t.GotKeyboardFocus+=delegate{b.BorderBrush=accent;};t.LostKeyboardFocus+=delegate{b.BorderBrush=line;};
        return b;
    }
    Border Pill(string label,Brush fore=null,Brush fill=null){
        var b=Box(T(label,11.5,fore??muted,true),fill??soft,6);b.Padding=M(8,3,8,3);b.VerticalAlignment=VerticalAlignment.Center;
        return b;
    }
    FrameworkElement Avatar(Profile a,double size){
        int index=Math.Abs(a.Id.GetHashCode()%5);
        string[] colors={"#267B78","#6462B4","#B2603A","#4577AA","#986090"};
        Brush c=B(colors[index]);
        var t=T(StringInfo.GetNextTextElement(a.Title),size*.41,c,true);
        t.HorizontalAlignment=HorizontalAlignment.Center;
        var fill=c.Clone();fill.Opacity=m.Dark?.26:.11;
        if(m.Dark)t.Foreground=ink;
        var box=Box(t,fill,size*.36);box.Width=box.Height=size;box.VerticalAlignment=VerticalAlignment.Center;return box;
    }
    static void Fade(UIElement e){
        if(SystemParameters.ClientAreaAnimation)e.BeginAnimation(OpacityProperty,new DoubleAnimation(.4,1,TimeSpan.FromMilliseconds(145)));
    }
    static ScrollViewer Scroll(UIElement content){
        return new ScrollViewer{Content=content,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    }
    FrameworkElement Meter(string name,Limits.Window amount){
        var g=G(83,-1,56,126);g.Height=27;
        Add(g,T(name,12.5,muted));
        var track=G();
        if(amount!=null){
            double pct=amount.Left;
            track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(pct,GridUnitType.Star)});
            track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(100-pct,GridUnitType.Star)});
            Add(track,Box(null,pct<=10?red:pct<=30?B("#E79732"):B("#20A77F"),4));
            Add(g,T(pct.ToString("0.#")+"%",12.5,ink,true),2).HorizontalAlignment=HorizontalAlignment.Right;
            if(amount.Reset>0&&amount.Reset<253402200000L){
                var dt=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(amount.Reset).ToLocalTime();
                Add(g,T(dt.ToString("MM/dd HH:mm")+" 重置",11.5,muted),3).HorizontalAlignment=HorizontalAlignment.Right;
            }
        }else{
            var t=Add(g,T("暂不可用",12,muted),2);Grid.SetColumnSpan(t,2);t.HorizontalAlignment=HorizontalAlignment.Right;
        }
        var bar=Add(g,Box(track,soft,4),1);bar.Height=7;bar.VerticalAlignment=VerticalAlignment.Center;
        return g;
    }
}
}
