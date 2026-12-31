using Billy;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

// Synthetic only. Does not start the sampler, create a form, open the live app,
// load user preferences or save images. Time only PaintFrame + synchronous flush.
internal static class MotionBench {
    const int W=1440,H=1060, Threads=24, Processes=128;
    const PixelFormat Format=PixelFormat.Format32bppPArgb;
    static readonly List<object> profiles=new List<object>(), boundaries=new List<object>();
    static readonly List<string> failures=new List<string>();
    static int checks;
    static void Check(string label,bool ok){checks++; if(!ok)failures.Add(label);}
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(IntPtr thread,out ulong cycles);
    static ulong Cycles(){
        ulong cycles;
        if(!QueryThreadCycleTime(GetCurrentThread(),out cycles))throw new InvalidOperationException();
        return cycles;
    }
    static double Clamp(double n){return Math.Min(100,Math.Max(0,n));}
    static Snapshot Sample(int t,DateTime time) {
        var v=new Snapshot{time=time,Free=618,Capacity=1024,CpuTemp=49+7*Math.Cos(t*.05)};
        var s=v.sys;
        s.Adapter="Ethernet";s.Uptime=32456+t;s.TotalMiB=32768;s.UsedMiB=16143+840*Math.Sin(.02*t);
        s.ClockMHz=3850+200*Math.Cos(.06*t);
        s.Threads=new double[Threads];
        var r=new Random(657823+t);
        double baseLine=31+15*Math.Sin(.13*t)+7*Math.Sin(.41*t)+r.NextDouble()*12+(t%27<3?28:0);
        for(int i=0;i<Threads;i++)s.Threads[i]=Clamp(baseLine+17*Math.Cos(t*.27+i*.88)+42*(r.NextDouble()-.5));
        s.Cpu=s.Threads.Average();
        s.NetDown=1500000*(1+Math.Sin(.19*t))+r.NextDouble()*1500000;
        s.NetUp=140000*(1+Math.Cos(.78*t))+r.NextDouble()*360000;
        s.DiskBusy=Clamp((t%11==0?46:0)+15*r.NextDouble());
        s.DiskRead=s.DiskBusy*180000;s.DiskWrite=90000+r.NextDouble()*1300000;
        v.gpu=new GpuSample{Name="Example Graphics",Load=Clamp(45+28*Math.Cos(.27*t)+22*(r.NextDouble()-.5)),
            Temperature=54,Power=81,PowerLimit=170,TotalMiB=8192,UsedMiB=4800,ClockMHz=1845,
            MemClockMHz=6850,Fan=25,Encoder=21,Decoder=14};
        var rows=new ProcessRow[Processes];
        for(int i=0;i<Processes;i++){
            rows[i]=new ProcessRow{Pid=100+i,Name="Example "+i,Cpu=(i<12?.03:.001)*s.Cpu*(1+.6*Math.Sin(.33*t+2*i)),
                MiB=1750.0/(1+i*.42),ReadBps=500000*r.NextDouble(),WriteBps=250000*r.NextDouble()};
        }
        v.procs=new ProcessSample{Rows=rows,Count=rows.Length,ThreadCount=840,HandleCount=38500};
        return v;
    }
    static Dashboard Filled(int seconds,int samples) {
        var d=new Dashboard();
        d.prefs.Theme=2;d.prefs.History=seconds;d.prefs.Smooth=true;d.allowMotion=true;d.Palette(false,false);
        // Choose a fixed synthetic topology, retaining the implementation's series capacities.
        d.data.logical=Enumerable.Range(0,Threads).Select(i=>i<d.data.logical.Length?d.data.logical[i]:new Series(902)).ToArray();
        var first=DateTime.Now.AddSeconds(-samples-120);
        for(int t=0;t<samples;t++)d.Accept(Sample(t,first.AddSeconds(t)));
        return d;
    }
    static long[] CopyHistory(Data data){
        var result=new List<long>();
        var series=new[]{data.cpu,data.gpu,data.up,data.down,data.cpuHeat,data.gpuHeat,data.memory,
            data.disk,data.reads,data.writes,data.stamps}.Concat(data.logical).Concat(data.processes.OrderBy(x=>x.Key).Select(x=>x.Value));
        foreach(var a in series){
            result.Add(a.Count);
            for(int i=0;i<a.Count;i++)result.Add(BitConverter.DoubleToInt64Bits(a[i]));
        }
        result.Add(data.now.time.Ticks);
        foreach(var row in data.leaders.Concat(data.now.procs.Rows)) {
            result.Add(row.Pid);result.Add(BitConverter.DoubleToInt64Bits(row.Cpu));
            result.Add(BitConverter.DoubleToInt64Bits(row.ReadBps));
        }
        return result.ToArray();
    }
    static Bitmap Surface(int w,int h){var b=new Bitmap(w,h,Format);b.SetResolution(96,96);return b;}
    static int[] Pixels(Bitmap image,Rectangle area){
        int[] p=new int[area.Width*area.Height];
        var locked=image.LockBits(area,ImageLockMode.ReadOnly,Format);
        try {
            for(int i=0;i<area.Height;i++)
                Marshal.Copy(IntPtr.Add(locked.Scan0,i*locked.Stride),p,i*area.Width,area.Width);
        } finally {image.UnlockBits(locked);}
        return p;
    }
    static long Diff(int[] a,int[] b){
        long sum=0;
        for(int i=0;i<a.Length;i++)if(a[i]!=b[i]){
            for(int k=0;k<24;k+=8)sum+=Math.Abs(((a[i]>>k)&255)-((b[i]>>k)&255));
        }
        return sum;
    }
    static void Draw(Dashboard d,Graphics g,int w,int h,float t){
        d.PaintFrame(g,w,h,t);
        g.Flush(FlushIntention.Sync);
    }
    static bool Static(Dashboard d,Bitmap image,Graphics g){
        d.dirty=true;Draw(d,g,W,H,0);
        Rectangle full=new Rectangle(0,0,W,H);
        int[] before=Pixels(image,full);
        Draw(d,g,W,H,1);
        return !d.Moving && !d.NeedsFrame && d.Progress==1 && Diff(before,Pixels(image,full))==0;
    }
    static double Round(double v){return Math.Round(v,3);}
    static double P(double[] samples,double p){return samples.OrderBy(n=>n).ElementAt((int)Math.Ceiling(p*samples.Length)-1);}

    static void Continuity(int seconds,int samples,bool processes=false){
        string label=(processes?"process ":"cpu ")+"history "+seconds+" points "+samples;
        using(var d=Filled(seconds,samples))
        using(var image=Surface(W,H))
        using(var g=Graphics.FromImage(image)) {
            if(processes){d.GoTo(2);d.SortBy(1);}
            Draw(d,g,W,H,0);
            Rectangle plot;
            if(processes){
                // Stable PID ordering and all synthetic process traces under the chart's 5% floor.
                var r=d.buttons["sort0"];
                float dw=W-2*r.X*d.scale;
                plot=new Rectangle((int)(r.X*d.scale+.351f*dw)+4,(int)(r.Bottom*d.scale)+2,(int)(.113f*dw)-8,220);
            }else{
                var r=d.buttons["chart.cpu"];
                plot=new Rectangle((int)(r.X*d.scale)+4,(int)(r.Y*d.scale)+2,(int)(r.Width*d.scale)-8,(int)(r.Height*d.scale)-4);
            }
            var before=CopyHistory(d.data);
            int[] prior=Pixels(image,plot);
            var diffs=new double[60];
            for(int i=0;i<diffs.Length;i++){
                Draw(d,g,W,H,(i+1)/(float)diffs.Length);
                var pixels=Pixels(image,plot);
                diffs[i]=Diff(prior,pixels);prior=pixels;
            }
            Check(label+" trace moves each frame",diffs.Min()>0);
            Check(label+" no large frame jump",diffs.Max()<P(diffs,.5)*4);
            Check(label+" history immutable",before.SequenceEqual(CopyHistory(d.data)));
            d.Accept(Sample(samples,d.data.now.time.AddSeconds(1)));
            Draw(d,g,W,H,0);
            var next=Pixels(image,plot);
            double boundary=Diff(prior,next);
            double ratio=boundary/Math.Max(1,P(diffs,.5));
            boundaries.Add(new { plot=processes?"Processes":"CPU", seconds,samples,distinct=diffs.Count(x=>x>0),boundaryVsMedianFrame=Round(ratio),
                maxVsMedianFrame=Round(diffs.Max()/Math.Max(1,P(diffs,.5))) });
            Check(label+" sample boundary",ratio<2);
        }
    }
    static void States(){
        using(var d=Filled(60,1))
        using(var image=Surface(W,H))
        using(var g=Graphics.FromImage(image)){
            Check("single point still",Static(d,image,g));
            d.Accept(Sample(1,d.data.now.time.AddSeconds(1)));
            Check("second point starts motion",d.Moving && d.NeedsFrame && d.Progress<.25);
            var prior=CopyHistory(d.data);
            d.paused=true; Check("paused",Static(d,image,g));
            d.paused=false; d.prefs.Smooth=false; Check("motion steps",Static(d,image,g));
            d.prefs.Smooth=true;d.allowMotion=false; Check("system reduced motion",Static(d,image,g));
            d.allowMotion=true; d.inspect=0;Check("inspecting",Static(d,image,g));
            d.inspect=-1;d.GoTo(4);Check("settings",Static(d,image,g));
            Check("states preserve readings",prior.SequenceEqual(CopyHistory(d.data)));
        }
    }
    static void Profile(Dashboard d,int page,int frames){
        bool compact=page==5;
        string view=compact?"Compact":Dashboard.Pages[page];
        int w=compact?490:W,h=compact?324:H;
        d.compact=compact;d.GoTo(compact?0:page);d.dirty=true;
        using(var b=Surface(w,h))
        using(var g=Graphics.FromImage(b))
        using(var process=Process.GetCurrentProcess()){
            var wall=new double[frames];var cycles=new double[frames];
            var rebuild=new double[6];
            // Paint the preceding sample first so a real set of changing
            // glyphs participates in both the rebuild and the timed sweep.
            Draw(d,g,w,h,1);
            d.Accept(Sample(d.data.cpu.Count,d.data.now.time.AddSeconds(1)));
            var prior=CopyHistory(d.data);
            Draw(d,g,w,h,0);Draw(d,g,w,h,.02f);
            if(d.Fades<1)throw new InvalidOperationException("Expected a live reading transition in "+view);
            for(int i=0;i<rebuild.Length;i++){
                d.dirty=true;
                long t=Stopwatch.GetTimestamp();Draw(d,g,w,h,0);
                rebuild[i]=1000.0*(Stopwatch.GetTimestamp()-t)/Stopwatch.Frequency;
            }
            Cycles();
            var cpuStart=process.TotalProcessorTime;
            for(int i=0;i<frames;i++){
                ulong c=Cycles();long t=Stopwatch.GetTimestamp();
                Draw(d,g,w,h,(i+1)/(float)frames);
                wall[i]=1000.0*(Stopwatch.GetTimestamp()-t)/Stopwatch.Frequency;
                cycles[i]=(Cycles()-c)/1000000.0;
            }
            double cpuMs=(process.TotalProcessorTime-cpuStart).TotalMilliseconds;
            Check(view+" immutable "+d.prefs.History,prior.SequenceEqual(CopyHistory(d.data)));
            var end=Pixels(b,new Rectangle(0,0,w,h));
            Draw(d,g,w,h,0);
            Check(view+" motion "+d.prefs.History,Diff(end,Pixels(b,new Rectangle(0,0,w,h)))>0);
            profiles.Add(new { view, samples=d.data.cpu.Count, frames, fadingLabels=d.Fades, wallMsP50=Round(P(wall,.5)),
                wallMsP95=Round(P(wall,.95)),wallMsMax=Round(wall.Max()),over16ms=wall.Count(v=>v>16.667),
                processCpuMsMean=Round(cpuMs/frames),threadMCyclesP50=Round(P(cycles,.5)),
                threadMCyclesP95=Round(P(cycles,.95)),rebuildMsP50=Round(P(rebuild,.5)) });
        }
    }
    [STAThread]
    public static int Main(string[] args) {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        int frames=int.Parse(args[0]);States();
        foreach(int seconds in new[]{60,900}) {
            Continuity(seconds,seconds);
            Continuity(seconds,seconds+2);
            Continuity(seconds,63,true);
            foreach(int page in new[]{0,1,2,3,5})
                using(var d=Filled(seconds,seconds-1))Profile(d,page,frames);
        }
        var result=new { width=W,height=H,dpi=96,threads=Threads,processes=Processes,checks,failures,boundaries,profiles };
        Console.WriteLine(new JavaScriptSerializer().Serialize(result));
        return failures.Count==0?0:1;
    }
}
