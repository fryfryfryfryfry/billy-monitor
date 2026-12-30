using System;
using System.Drawing;
using System.Windows.Forms;
using System.Globalization;
using System.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Reflection;
using Microsoft.Win32;
using System.IO;

[assembly: AssemblyTitle("Billy Monitor")]
[assembly: AssemblyProduct("Billy Monitor")]
[assembly: AssemblyDescription("Local resource monitor for Windows")]
[assembly: AssemblyCompany("200 IQ, LLC")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyInformationalVersion("2.0.0-rc.1")]

namespace Billy {
    internal sealed partial class MonitorForm:Form {
        readonly Dashboard ui=new Dashboard();
        Preferences prefs {get{return ui.prefs;}}
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=15};
        readonly ToolTip tip=new ToolTip{InitialDelay=550,ReshowDelay=200,AutoPopDelay=4200};
        Thread worker;
        volatile bool closing,paused,includeGpu;
        volatile int revision,interval;
        int posted;
        long nextCheck;
        readonly Stopwatch ticks=Stopwatch.StartNew();
        Rectangle expanded;
        int previous;
        bool initialized;
        string lastState="";
        internal static bool SystemLight(){
            try{return (int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",0)!=0;}
            catch(Exception){return false;}
        }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll",EntryPoint="SystemParametersInfoW",ExactSpelling=true)]
        static extern bool MotionSetting(uint key,uint zero,out int enabled,uint flags);
        static bool AnimationsEnabled(){
            int enabled;return MotionSetting(0x1042,0,out enabled,0)&&enabled!=0;
        }
        void RefreshPalette(){
            ui.Palette(SystemLight(),SystemInformation.HighContrast);
            ui.allowMotion=AnimationsEnabled();
            BackColor=ui.Background;
            Redraw();
        }
        void Redraw(){ui.dirty=true;Invalidate();}
        internal static Rectangle Fit(Rectangle target,Rectangle area,bool small){
            int w=Math.Min(area.Width,Math.Max(small?392:960,target.Width));
            int h=Math.Min(area.Height,Math.Max(small?260:690,target.Height));
            return new Rectangle(Math.Max(area.Left,Math.Min(area.Right-w,target.Left)),Math.Max(area.Top,Math.Min(area.Bottom-h,target.Top)),w,h);
        }
        void Place(Rectangle target){
            bool small=ui.compact;
            Rectangle area=target.IsEmpty?Screen.PrimaryScreen.WorkingArea:Screen.FromRectangle(target).WorkingArea;
            if(target.IsEmpty){
                int w=small?490:Math.Min(1580,area.Width*9/10),h=small?324:Math.Min(1150,area.Height*9/10);
                target=new Rectangle(area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h);
            }
            MinimumSize=new Size(Math.Min(area.Width,small?392:960),Math.Min(area.Height,small?260:690));
            MaximizedBounds=area;Bounds=Fit(target,area,small);
        }
        internal MonitorForm(){
            ui.prefs=Preferences.Load();
            ui.compact=prefs.Compact;ui.pinned=prefs.Pinned;
            ui.GoTo(prefs.StartPage);interval=ui.data.Interval=prefs.Interval;includeGpu=prefs.ShowGpu;
            Text="Billy Monitor"; AccessibleName=Text;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleMode=AutoScaleMode.None;KeyPreview=true;
            FormBorderStyle=FormBorderStyle.None;
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
            StartPosition=FormStartPosition.Manual;
            RefreshPalette();Place(prefs.Remember?prefs.Bounds:Rectangle.Empty);
            TopMost=ui.pinned;
            timer.Tick+=Tick;
            initialized=true;
        }
        void Tick(object sender,EventArgs e){
            if(ticks.ElapsedMilliseconds>=nextCheck){
                nextCheck=ticks.ElapsedMilliseconds+800;
                bool light=prefs.Theme==1||(prefs.Theme==0&&SystemLight());
                if(ui.light!=light||SystemInformation.HighContrast!=ui.highContrast||ui.allowMotion!=AnimationsEnabled()) RefreshPalette();
                if(lastState!=ui.State){lastState=ui.State;Redraw();}
            }
            bool animate=WindowState!=FormWindowState.Minimized && ui.NeedsFrame&&((long)Width*Height<=16588800);
            int target=animate?15:250;
            if(timer.Interval!=target)timer.Interval=target;
            if(animate)Invalidate();
        }
        protected override void OnShown(EventArgs e){
            base.OnShown(e);timer.Start();
            worker=new Thread(ReadLoop){IsBackground=true,Name="Local system counters"};
            worker.Start();
        }
        void ReadLoop(){
            while(!closing){
                if(paused){wake.WaitOne();continue;}
                try{
                    int epoch=revision;
                    using(var source=new Sampler()){
                        var cadence=Stopwatch.StartNew();long due=0;
                        while(!closing&&!paused&&epoch==revision){
                            var sample=source.Next(includeGpu);
                            if(closing)return;
                            // Bound queued work during a slow resize or blocked message loop.
                            if(Interlocked.Exchange(ref posted,1)==0){
                                BeginInvoke((Action)delegate{
                                    Interlocked.Exchange(ref posted,0);
                                    if(closing||paused||epoch!=revision)return;
                                    ui.Accept(sample);
                                    if(WindowState!=FormWindowState.Minimized){timer.Interval=15;Invalidate();}
                                });
                            }
                            due+=interval*1000;
                            if(due<cadence.ElapsedMilliseconds)due=cadence.ElapsedMilliseconds+interval*1000;
                            wake.WaitOne((int)Math.Max(0,due-cadence.ElapsedMilliseconds));
                        }
                    }
                }catch(Exception){if(!closing)wake.WaitOne(3000);}
            }
        }
        void ResetSource(){
            interval=prefs.Interval;includeGpu=prefs.ShowGpu;
            ui.data=new Data{Interval=interval};ui.inspect=-1;ui.selected=0;
            ui.paused=paused=false;revision++;wake.Set();Redraw();
        }
        void Pause(){
            if(paused){ui.selected=0;ui.inspect=-1;}
            ui.paused=paused=!paused;revision++;wake.Set();Redraw();
        }
        void Save(){
            if(prefs.Remember && WindowState==FormWindowState.Normal)prefs.Bounds=Bounds;
            else if(!prefs.Remember)prefs.Bounds=Rectangle.Empty;
            ui.saveFailed=!prefs.Save();
        }
        void Compact(bool small){
            if(ui.compact==small)return;
            if(WindowState!=FormWindowState.Normal)WindowState=FormWindowState.Normal;
            if(small)expanded=Bounds;
            prefs.Compact=ui.compact=small;
            ui.hover=ui.focus="";ui.inspect=-1;ui.editing=false;
            Place(small?new Rectangle(Left,Top,490,324):expanded);
            Save();Redraw();
        }
        void Go(int page){
            if(ui.compact)Compact(false);
            if(page==4&&ui.page!=4)previous=ui.page;
            ui.GoTo(page);Redraw();
        }
        void Zoom(){
            if(WindowState==FormWindowState.Maximized)WindowState=FormWindowState.Normal;
            else{MaximizedBounds=Screen.FromControl(this).WorkingArea;WindowState=FormWindowState.Maximized;}
            Redraw();
        }
        protected override void OnFormClosed(FormClosedEventArgs e){
            closing=true;wake.Set();timer.Stop();timer.Dispose();
            Save();
            if(worker==null||worker.Join(600))wake.Dispose();
            tip.Dispose();ui.Dispose();base.OnFormClosed(e);
        }
        protected override void OnPaint(PaintEventArgs e){
            if(!closing)ui.PaintFrame(e.Graphics,ClientSize.Width,ClientSize.Height,ui.Progress);
        }
        protected override void OnPaintBackground(PaintEventArgs e){}
        protected override void OnResize(EventArgs e){
            base.OnResize(e);
            if(ui!=null){ui.zoom=WindowState==FormWindowState.Maximized;ui.dirty=true;}
        }
        protected override void WndProc(ref Message m){
            if(initialized && !closing){
                if(m.Msg==0x1a||m.Msg==0x31a)RefreshPalette();
                if(m.Msg==0x7e&&WindowState==FormWindowState.Normal)Place(Bounds);
                if(m.Msg==0x84&&ui.scale>0){
                    int packed=unchecked((int)(long)m.LParam);
                    Point p=PointToClient(new Point((short)(packed&65535),(short)(packed>>16)));
                    bool left=p.X<6,right=p.X>=ClientSize.Width-6,top=p.Y<6,bottom=p.Y>=ClientSize.Height-6;
                    if(WindowState==FormWindowState.Normal&&(left||right||top||bottom)){
                        m.Result=(IntPtr)(top?(left?13:right?14:12):bottom?(left?16:right?17:15):left?10:11);return;
                    }
                    if(p.Y<(ui.compact?56:76)*ui.scale&&ui.Hit(p.X,p.Y)==""&&p.Y>=0){m.Result=(IntPtr)2;return;}
                }
                if(m.Msg==0xa3&&(int)m.WParam==2){Zoom();return;}
            }
            base.WndProc(ref m);
        }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern bool SetDefaultDllDirectories(uint flags);
        [STAThread]
        public static void Main(){
            if(!SetDefaultDllDirectories(0x800))return;
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-US");
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var window=new MonitorForm()) Application.Run(window);
        }
    }
}
