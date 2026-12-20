using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace H1R0.Network;

public partial class MainWindow
{
#if VISUAL_QA
    Action<Window,Button>? inspectDialog;
#endif
    bool WaveDialog(string title, string message, string? accept = null)
    {
        if (!IsVisible) return false;
        var dialog = new Window {
            Title=title, Owner=this, WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Resources=Resources, FontFamily=FontFamily, FontSize=FontSize, Foreground=Foreground,
            WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize, AllowsTransparency=true,
            Background=Brushes.Transparent, ShowInTaskbar=false, SizeToContent=SizeToContent.Height,
            Width=Math.Min(384,ActualWidth-12), UseLayoutRounding=true
        };
        var cancel=ActionButton(accept==null?"Закрыть":"Отмена",()=>dialog.DialogResult=false);
        cancel.IsCancel=true;
        cancel.IsDefault=true;
        var actions=new System.Windows.Controls.Primitives.UniformGrid {
            Columns=accept==null?1:2, Margin=new Thickness(0,14,0,0)
        };
        actions.Children.Add(cancel);
        if (accept!=null)
        {
            var apply=ActionButton(accept,()=>dialog.DialogResult=true);
            apply.Margin=new Thickness(8,3,0,3);
            apply.SetResourceReference(BackgroundProperty,"Accent");
            apply.SetResourceReference(ForegroundProperty,"OnAccent");
            actions.Children.Add(apply);
        }
        var text=LabelText(message);
        AutomationProperties.SetHelpText(cancel,message);
        var reader=new ScrollViewer {Content=text, MaxHeight=Math.Max(48,ActualHeight*.45),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var card=Section(title,accept==null?12:5,reader,actions);
        card.Margin=new Thickness(12);
        card.BorderThickness=new Thickness(1);
        card.SetResourceReference(Border.BorderBrushProperty,"Line");
        card.Effect=new DropShadowEffect {BlurRadius=15,ShadowDepth=3,Opacity=.28};
        dialog.Content=card;
        dialog.ContentRendered+=(_,_)=>{
            cancel.Focus();
#if VISUAL_QA
            inspectDialog?.Invoke(dialog,cancel);
#endif
        };
        return dialog.ShowDialog()==true;
    }
}
