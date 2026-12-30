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
[assembly: AssemblyFileVersion("2.0.0.2")]
[assembly: AssemblyInformationalVersion("2.0.0-rc.2")]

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
            if(IsHandleCreated)ApplyCaptionTheme(this);
            Redraw();
        }
        void Redraw(){ui.dirty=true;Invalidate();}
        internal MonitorForm(){
            ui.prefs=Preferences.Load();
            ui.compact=prefs.Compact;ui.pinned=prefs.Pinned;
            ui.GoTo(prefs.StartPage);interval=ui.data.Interval=prefs.Interval;includeGpu=prefs.ShowGpu;
            Text="Billy Monitor"; AccessibleName=Text;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleMode=AutoScaleMode.None;KeyPreview=true;
            // Leave the frame, caption buttons, system menu and Snap to Windows.
            FormBorderStyle=FormBorderStyle.Sizable;
            ControlBox=MinimizeBox=MaximizeBox=ShowInTaskbar=true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
            StartPosition=FormStartPosition.Manual;
            RefreshPalette();Place(prefs.Remember?prefs.Bounds:Rectangle.Empty);
            TopMost=ui.pinned;
            timer.Tick+=Tick;
            initialized=true;
            UpdateLayoutMode();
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
        void Go(int page){
            if(ui.compact)Compact(false);
            if(page==4&&ui.page!=4)previous=ui.page;
            ui.GoTo(page);Redraw();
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
            if(initialized&&!closing)UpdateLayoutMode();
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
