using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Linq;
using Billy;

internal static class FadeTests {
    static int count;
    static void Check(bool ok,string reason){
        if(!ok)throw new InvalidOperationException(reason);
        ++count;
    }
    static Snapshot Sample(int n,double load){
        var s=new Snapshot {time=new DateTime(2026,1,1,10,0,0).AddSeconds(n),CpuTemp=50+n,Free=240,Capacity=600};
        s.sys.Cpu=load;s.sys.TotalMiB=32768;s.sys.UsedMiB=12480+n*140;
        s.sys.ClockMHz=3500+10*n;s.sys.NetDown=10000+n*123456;s.sys.NetUp=6000+n*210;
        s.gpu.Load=load;s.sys.DiskBusy=load;
        s.sys.Threads=Enumerable.Repeat(load,16).ToArray();
        s.procs=new ProcessSample{Count=1,Rows=new[]{new ProcessRow{Name="Example",Pid=15,Cpu=load,MiB=500+n,ReadBps=80000+n*30000,WriteBps=1000+n*700}}};
        return s;
    }
    static int[] Frame(Dashboard d,Bitmap image,Graphics g,float ms){
        d.PaintFrame(g,image.Width,image.Height,ms/1000/d.prefs.Interval);
        g.Flush();
        // Crop just the headline number, clear of the traces and annotations.
        int[] pixels=new int[147*76];
        int i=0;
        for(int y=186;y<262;y++)for(int x=46;x<193;x++)pixels[i++]=image.GetPixel(x,y).ToArgb();
        return pixels;
    }
    static long Diff(int[] a,int[] b){
        long v=0;
        for(int i=0;i<a.Length;i++)for(int s=0;s<=16;s+=8)v+=Math.Abs(((a[i]>>s)&255)-((b[i]>>s)&255));
        return v;
    }
    static void Continuity(bool light,int interval){
        using(var d=new Dashboard())
        using(var image=new Bitmap(1400,1030,PixelFormat.Format32bppPArgb))
        using(var g=Graphics.FromImage(image)){
            d.prefs.Theme=light?1:2;d.Palette(light,false);d.prefs.Interval=d.data.Interval=interval;
            d.Accept(Sample(0,7));d.Accept(Sample(interval,8));
            var prior=Frame(d,image,g,1000);
            d.Accept(Sample(interval*2,93));
            string accessible=d.Summary();
            var first=Frame(d,image,g,0);
            Check(d.Fades>5,"Headline and supporting readings should change");
            var half=Frame(d,image,g,Dashboard.FadeMilliseconds/2);
            var last=Frame(d,image,g,Dashboard.FadeMilliseconds);
            long full=Diff(first,last);
            Check(full>150000,"Two very different values must be visible");
            Check(Diff(prior,first)<full*.03,"Discontinuity at sample boundary");
            Check(Math.Abs(Diff(first,half)-full*.5)<full*.025,"Midpoint belongs halfway between measurements");
            Check(Diff(last,Frame(d,image,g,800))==0,"New text should settle before next sample");
            Check(d.data.cpu[0]==93&&d.data.cpu[1]==8&&d.data.cpu.Count==3,"Do not interpolate sensor data");
            Check(d.Summary()==accessible&&accessible.Contains("93%"),"Accessible value must be current during the transition");
            d.dirty=true;
            Check(Diff(half,Frame(d,image,g,Dashboard.FadeMilliseconds/2))==0,"A hover redraw must not restart the fade");
            d.paused=true;
            Check(Diff(last,Frame(d,image,g,0))<full*.03&&d.Fades==0,"Pausing must show the actual latest reading");
            d.paused=false;d.Accept(Sample(interval*3,16));d.inspect=1;
            Frame(d,image,g,0);Check(d.Fades==0,"Historical inspection is exact");
            d.inspect=-1;d.allowMotion=false;d.Accept(Sample(interval*4,28));
            Frame(d,image,g,0);Check(!d.NeedsFrame&&d.Fades==0,"System animations off");
            d.allowMotion=true;d.prefs.Smooth=false;d.Accept(Sample(interval*5,31));
            Frame(d,image,g,0);Check(!d.NeedsFrame&&d.Fades==0,"Step mode has no transition");
            d.prefs.Smooth=true;d.Accept(Sample(interval*12,30));Frame(d,image,g,0);
            Check(d.Fades==0&&double.IsNaN(d.data.cpu[0]),"No fade across a time gap");
        }
    }
    [STAThread] public static void Main(){
        Check(Dashboard.FadeWeight(-1)==0&&Dashboard.FadeWeight(999)==1,"Clamp motion");
        Check(Dashboard.FadeWeight(1)<.001f&&Dashboard.FadeWeight(379)>.999f,"Ease each end");
        Check(Dashboard.MixPixel(-1,0,128)==unchecked((int)0x80808080),"Premultiplied midpoint");
        var random=new Random(95);
        for(int i=0;i<4096;i++){
            int c=random.Next()|int.MinValue;
            if(Dashboard.MixPixel(c,c,i%257)!=c)throw new Exception("Identical strokes should never dim");
        }
        Check(true,"Equal glyphs are stable across all 257 blend weights");
        foreach(int hz in new[]{60,120,144,165,240}){
            var steps=new List<float>();
            for(int n=0;n<Dashboard.FadeMilliseconds*hz/1000f;n++)steps.Add(Dashboard.FadeWeight(n*1000f/hz));
            Check(steps.SequenceEqual(steps.OrderBy(v=>v).Distinct()),"Monotonic at "+hz+" Hz");
        }
        foreach(int interval in new[]{1,2,5})foreach(bool light in new[]{true,false})Continuity(light,interval);
        foreach(int p in new[]{0,1,2,3,4,5}){
            using(var d=new Dashboard())
            using(var image=new Bitmap(p==5?490:1400,p==5?324:1030))
            using(var g=Graphics.FromImage(image)){
                d.GoTo(p==5?0:p);d.compact=p==5;
                d.Accept(Sample(0,18));d.Accept(Sample(1,24));d.PaintFrame(g,image.Width,image.Height,1);
                d.Accept(Sample(2,73));d.PaintFrame(g,image.Width,image.Height,.18f);
                Check(p==4?d.Fades==0:d.Fades>=4,"Active dashboard "+p);
                d.prefs.HideNames=true;d.dirty=true;d.PaintFrame(g,image.Width,image.Height,.2f);
                Check(d.Fades==0&&!d.Summary().Contains("Example"),"No private stale text");
                d.Accept(Sample(3,22));d.Palette(false,true);d.dirty=true;d.PaintFrame(g,image.Width,image.Height,.2f);
                Check(d.Fades==0,"High contrast readings are immediate");
            }
        }
        Console.WriteLine("Fade tests passed: "+count);
    }
}
