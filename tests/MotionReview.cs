using System;
using System.Windows.Forms;
using System.Globalization;
using System.Diagnostics;
using Billy;

namespace Billy {
 internal sealed partial class MonitorForm {
    protected override bool ShowWithoutActivation {get{return true;}}
    internal void DrivePreview(int second){
        if(second==22)Go(1);
        if(second==26)Go(2);
        if(second==31)Go(3);
        if(second==35){Go(0);Compact(true);}
        if(second==39){Compact(false);Go(0);}
        if(second==41)Close();
    }
 }
}
internal static class MotionReview {
 [STAThread] public static void Main(){
    if(!Preferences.Preview)throw new InvalidOperationException("Session only");
    CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-US");
    Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
    using(var window=new MonitorForm())
    using(var timer=new Timer{Interval=125}){
        window.Text="Billy's Monitor · Motion review";
        var clock=Stopwatch.StartNew();
        int prev=0;
        timer.Tick+=(o,e)=>{int now=(int)clock.Elapsed.TotalSeconds;while(prev<now&&prev<41)window.DrivePreview(++prev);};
        window.Shown+=(o,e)=>{clock.Restart();timer.Start();};
        Application.Run(window);
    }
 }
}
