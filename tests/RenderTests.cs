using Billy;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Collections.Generic;

// Synthetic inputs only. Inspect both chart renderers on an in-memory surface.
namespace Billy {
    internal partial class Dashboard {
        // A process with two idle readings can produce a segment much smaller
        // than one pixel at the start of the sweep. Exercise the actual stroke
        // and fill at the scale that reproduced the GDI+ DrawPath failure.
        internal bool NewProcessTrace(int count,float factor) {
            var s=new Series(count);
            for(int i=0;i<count;i++)s.Add(count>2&&i%4==0?double.NaN:0);
            scale=factor;page=2;prefs.History=60;
            using(var b=new Bitmap(1300,1400,PixelFormat.Format32bppPArgb))
            using(var gr=Graphics.FromImage(b)){
                g=gr;g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;
                ClearTraces();collecting=true;
                try {
                    Plot(s,531.107f,786.823f,156.71f,20f,count,100,Color.Cyan,1.45f,true,false);
                    foreach(float t in new[]{0f,.0000001f,.00001f,.00002f,.00003f,.00004f,.00007f,.0005f,.002f,.5f,.9999999f,1f})
                        foreach(var trace in traces)trace.Draw(t);
                    g.Flush(FlushIntention.Sync);
                    return traces.Count==1 && b.GetPixel((int)(687*scale),(int)Math.Round(806.823f*scale)).B>0;
                }
                finally { collecting=false;ClearTraces();g=null; }
            }
        }
        internal Bitmap RenderPlot(double[] a,int p,bool moving,int window,float t,bool fill=false,int width=480, int height=100,bool cursor=false) {
            var s=new Series(a.Length);
            foreach(double v in a)s.Add(v);
            int n=Math.Min(window,a.Length);
            page=p;scale=1;
            prefs.History=window-1;
            var b=new Bitmap(40+width,40+height,PixelFormat.Format32bppPArgb);
            using(var gr=Graphics.FromImage(b)){
                g=gr;gr.Clear(Color.Black);gr.SmoothingMode=SmoothingMode.AntiAlias;
                ClearTraces();collecting=moving;
                Plot(s,20,20,width,height,n,100,Color.Cyan,2f,fill,cursor);
                collecting=false;
                foreach(var trace in traces)trace.Draw(t);
                g=null;
            }
            return b;
        }
    }
}
internal static class RenderTests {
    static int checks;
    static int failed;
    static void Expect(bool ok,string msg){
        checks++;
        if(!ok){ Console.WriteLine("FAILED "+msg);failed++; }
    }
    static int Delta(Bitmap a,Bitmap b,int pad,int w){
        int n=0;
        for(int x=20+pad;x<20+w-pad;x++)
         for(int y=12;y<=128;y++)
          if(a.GetPixel(x,y)!=b.GetPixel(x,y))n++;
        return n;
    }
    static int MaxBlue(Bitmap b,int x,int y,int rx,int ry){
        int m=0;
        for(int i=x-rx;i<=x+rx;i++)
         for(int j=y-ry;j<=y+ry;j++)
           m=Math.Max(m,b.GetPixel(i,j).B);
        return m;
    }
    static double Y(Bitmap b,int x){
        double total=0,m=0;
        for(int y=0;y<b.Height;y++){
            double w=b.GetPixel(x,y).B;
            total+=w*y;m+=w;
        }
        return m==0?double.NaN:total/m;
    }
    static void TestCase(Dashboard d,int n,int p){
        string name="n"+n+"p"+p;
        var values=Enumerable.Range(0,n).Select(k=>(double)(k%2==0?20:80)).ToArray();
        int step=480/(n-1);
        int middle=(n-1)/2;
        values[middle]=double.NaN;
        int window=n==9||n==25||n==61?61:901;
        using(var moving=d.RenderPlot(values,p,true,window,1))
        using(var still=d.RenderPlot(values,p,false,window,1))
        using(var next=d.RenderPlot(values.Concat(new[]{48d}).ToArray(),p,true,window,0)){

            int jump=Delta(moving,next,2,480);

            Expect(jump<10,name+" at rollover "+jump);
            foreach(var b in new[]{moving,still}){
                Expect(MaxBlue(b,260,70,step/2,60)==0,name+" gap");
                Expect(MaxBlue(b,260,20,238,15)==0&&MaxBlue(b,260,120,238,15)==0,name+" bounded");
                bool exact=true;
                for(int k=1;k<n-1;k++)if(k!=middle&&MaxBlue(b,20+k*step,120-(int)values[k],1,1)<127)exact=false;
                Expect(exact,name+" peaks and troughs");
                if(step>=20){
                    double top=Y(b,20+step+step/5),bottom=Y(b,20+2*step+step/5);

                    Expect(top<49&&bottom>91,name+" rounded");
                }
            }
        }
    }
    static void Spike(Dashboard d){
        var values=Enumerable.Repeat(55d,901).ToArray();
        values[299]=97;values[300]=3;
        for(int i=475;i<505;i++)values[i]=double.NaN;
        foreach(var t in new[]{0f,.25f,.5f,.75f,1f})
        using(var b=d.RenderPlot(values,0,true,901,t,false,228)){
            Expect(MaxBlue(b,96,23,2,2)>=128,"thin spike up "+t);
            Expect(MaxBlue(b,96,117,2,2)>=128,"thin spike down "+t);
            Expect(MaxBlue(b,144,70,2,58)==0,"dense gap "+t);

        }
    }
    static void Sweep(Dashboard d,int p,int n){
        var values=Enumerable.Range(0,n).Select(i=>63+17*Math.Sin(i*.88)+9*Math.Sin(i*.131)).ToArray();
        values[n-3]=38;values[n-2]=60;values[n-1]=85;
        int window=n>63?901:61;
        using(var old=d.RenderPlot(values,p,true,window,1,true,480,100,true))
        using(var next=d.RenderPlot(values.Concat(new[]{29d}).ToArray(),p,true,window,0,true,480,100,true)){
            int delta=Delta(old,next,3,480);

            Expect(delta<20,"sweep rollover "+n+" "+p);
        }
    }
    static void Cursor(Dashboard d,int n,int p){
        var values=Enumerable.Range(0,n).Select(i=>40+13*Math.Cos(.7*i)).ToArray();
        values[n-3]=65;values[n-2]=30;values[n-1]=65;
        var moves=new List<double>();
        int window=61;
        foreach(var t in Enumerable.Range(0,21).Select(i=>i/20f)){
            using(var trace=d.RenderPlot(values,p,true,window,t,false,480,100,false))
            using(var overlay=d.RenderPlot(values,p,true,window,t,false,480,100,true)){
                var colors=Enumerable.Range(0,overlay.Height).Select(y=>overlay.GetPixel(503,y).G).ToArray();
                var mid=(double)Enumerable.Range(0,colors.Length).Sum(i=>i*colors[i])/colors.Sum(i=>(int)i);
                double trail=Y(trace,499);
                Expect(mid>=53&&mid<=91&&(!double.IsNaN(trail)&&Math.Abs(trail-mid)<5),"cursor alignment n"+n+" p"+p+" t"+t+" center "+mid+" tail "+trail);
                moves.Add(mid);
            }
        }
        Expect(moves.Skip(1).Select((m,i)=>m<=moves[i]+.1).All(v=>v),"cursor monotone n"+n);
        Expect(Math.Abs(moves.First()-90)<1&&Math.Abs(moves.Last()-55)<1,"cursor endpoints n"+n);
    }
    static void Actual(){
        foreach(int n in new[]{9,61,901}){
            using(var d=new Dashboard()){
                d.processor="Example desktop processor";
                d.prefs.History=n>61?900:60;
                d.prefs.Theme=0;d.prefs.Smooth=true;
                var time=new DateTime(2026,12,30,12,0,0);
                for(int i=0;i<n;i++){
                    var s=new Snapshot{time=time.AddSeconds(i),Free=580,Capacity=1800,CpuTemp=65};
                    s.sys.Cpu=48+20*Math.Sin(.6*i)+10*Math.Cos(i*.22)+(i%17==12?12:0);
                    s.sys.ClockMHz=3800;s.sys.TotalMiB=65536;s.sys.UsedMiB=46000;
                    s.sys.Threads=Enumerable.Range(0,24).Select(k=>s.sys.Cpu+8*Math.Sin(.3*i+k)).ToArray();
                    s.sys.NetDown=520000*(1+.4*Math.Cos(i*.81));s.sys.NetUp=360000*(1+.8*Math.Sin(i*.47));s.sys.Adapter="Ethernet";
                    s.gpu=new GpuSample{Name="Example GPU",Load=40+18*Math.Cos(i*.8),Fan=0,Temperature=49,TotalMiB=24576,UsedMiB=4800,Power=57,PowerLimit=450};
                    s.procs=new ProcessSample{Rows=Enumerable.Range(0,8).Select(k=>new ProcessRow{Name="Process "+k,Pid=410+k,Cpu=6+3*Math.Cos(k+i*.36),MiB=123.4}).ToArray(),Count=8};
                    d.Accept(s);
                }
                foreach(bool light in new[]{false,true}){
                    d.Palette(light,false);d.dirty=true;
                    using(var b=new Bitmap(1580,1150,PixelFormat.Format32bppPArgb))
                    using(var g=Graphics.FromImage(b)){
                        d.PaintFrame(g,b.Width,b.Height,1);g.Flush(FlushIntention.Sync);

                        var r=d.buttons["chart.cpu"];
                        var rect=new Rectangle((int)(r.X*d.scale)-5,(int)(r.Y*d.scale)-5,(int)(r.Width*d.scale)+18,(int)(r.Height*d.scale)+10);

                        d.allowMotion=false;d.dirty=true;d.PaintFrame(g,b.Width,b.Height,0);g.Flush(FlushIntention.Sync);
                        using(var still=b.Clone(rect,b.PixelFormat)){
                            d.PaintFrame(g,b.Width,b.Height,1);g.Flush(FlushIntention.Sync);
                            using(var next=b.Clone(rect,b.PixelFormat)){
                                bool identical=true;
                                for(int x=0;x<still.Width;x++)for(int y=0;y<still.Height;y++)if(still.GetPixel(x,y)!=next.GetPixel(x,y))identical=false;
                                Expect(identical&&!d.Moving&&!d.NeedsFrame,"reduced motion "+n+" "+light);
                            }
                        }
                        d.allowMotion=true;
                    }
                }
            }
        }
    }
    // The first animated frames for a newly visible flat process produce
    // tiny fragments of a single curve, even on an otherwise full page.
    static void TinyProcessTrace() {
        using(var d=new Dashboard())
        using(var image=new Bitmap(1580,1150,PixelFormat.Format32bppPArgb))
        using(var g=Graphics.FromImage(image)) {
            d.prefs.Smooth=true;
            d.allowMotion=true;
            d.GoTo(2);
            var start=new DateTime(2026,1,1);
            for(int i=0;i<55;i++) {
                var v=new Snapshot{time=start.AddSeconds(i)};
                v.sys.Cpu=35;
                if(i>=53)v.procs=new ProcessSample{Count=1,Rows=new[]{new ProcessRow{Pid=123,Cpu=0,Name="Sample"}}};
                d.Accept(v);
            }
            if(!d.Moving||d.data.processes[123].Count!=2)throw new InvalidOperationException("Trace not ready.");
            foreach(float t in new[]{.0000001f,.00001f,.00002f,.00003f,.00007f,.0005f,.002f,.9999999f,1f}){
                d.PaintFrame(g,image.Width,image.Height,t);
                g.Flush(FlushIntention.Sync);
            }
        }
    }
    [STAThread]
    public static int Main(string[] args){
        TinyProcessTrace();
        using(var d=new Dashboard()){
            foreach(float factor in new[]{1.065f,1f,.67f,1.5f})
                foreach(int count in new[]{2,55})Expect(d.NewProcessTrace(count,factor),"New process stroke");
            TestCase(d,9,0);TestCase(d,25,3);TestCase(d,25,1);TestCase(d,61,0);TestCase(d,61,3);
            Spike(d);Cursor(d,8,0);Cursor(d,25,3);Cursor(d,25,1);
            foreach(int n in new[]{8,23,24,59,61,62,63,140,141,142,901,902})Sweep(d,0,n);
            foreach(int n in new[]{23,24,61,62,141,901,902}){Sweep(d,3,n);Sweep(d,1,n);}
        }
        Actual();
        Console.WriteLine("Rendered curve checks passed: {0}/{1}",checks-failed,checks);
        return failed==0?0:1;
    }
}
