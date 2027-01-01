using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Drawing.Imaging;
using System.Collections.Generic;
using Billy;

internal static class ViewTests {
    static int checks;
    static bool capture;
    static void Check(bool ok,string message){
        if(!ok)throw new InvalidOperationException(message);
        checks++;
    }
    static void Draw(Dashboard d,int w,int h,string filename=null) {
        using(var b=new Bitmap(w,h))
        using(var g=Graphics.FromImage(b)){
            d.Render(g,w,h);
            if(capture&&filename!=null)b.Save(filename+".png",ImageFormat.Png);
            Check(d.buttons.All(pair=>pair.Value.X>=0&&pair.Value.Y>=0&&pair.Value.Right*d.scale<=w+1&&pair.Value.Bottom*d.scale<=h+1),"Control outside window "+d.page);
            Check(d.buttons.All(pair=>d.Hit((pair.Value.Left+pair.Value.Width/2)*d.scale,(pair.Value.Top+pair.Value.Height/2)*d.scale)==pair.Key),"Unreachable control "+d.page);
            Check(d.keys.Distinct().Count()==d.keys.Count&&d.keys.All(k=>d.labels[k].Length>1),"Unique keys and accessible labels");
        }
    }
    static double Noise(Random r,double x,double basis){
        return Math.Min(100,Math.Max(0,basis+Math.Sin(x*.32)*8+Math.Cos(x*.11)*6+Math.Sin(x*.68)*4+r.NextDouble()*12));
    }
    static readonly int[] iconSizes={16,20,24,32,40,48,64,128,256};
    // System.Drawing reads the 256 px entry's size byte, 0, as no size at all, so that image is opened where it lies.
    static Bitmap IconImage(byte[] ico,int index,int size){
        if(size<256)using(var icon=new Icon(new MemoryStream(ico),size,size))return icon.ToBitmap();
        int entry=6+16*index;
        return new Bitmap(new MemoryStream(ico,BitConverter.ToInt32(ico,entry+12),BitConverter.ToInt32(ico,entry+8)));
    }
    static bool Same(Bitmap a,Bitmap b){
        for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++)if(a.GetPixel(x,y)!=b.GetPixel(x,y))return false;
        return true;
    }
    // Only the small emblem's larger sphere reaches this point. The full emblem leaves it clear between sphere and dots.
    static bool Small(Dashboard d,int size){
        using(var b=d.Emblem(size))return b.GetPixel(size*15/64,size*15/64).A>127;
    }
    static void Emblem(Dashboard d){
        using(var stream=new MemoryStream()){
            d.SaveIcon(stream);
            byte[] ico=stream.ToArray();
            Check(ico[4]==iconSizes.Length,"Icon holds every size");
            for(int i=0;i<iconSizes.Length;i++){
                int size=iconSizes[i];
                using(var b=IconImage(ico,i,size))
                    Check(ico[6+16*i]==(byte)size&&b.Width==size&&b.GetPixel(size/2,size/2).A==255&&b.GetPixel(0,0).A==0,"Icon at "+size+" px");
            }
        }
        using(var big=d.WindowIcon(16,32))using(var small=new Icon(big,16,16))
            Check(big.Width==32&&small.Width==16&&big.Handle!=IntPtr.Zero&&small.Handle!=IntPtr.Zero,"Window icon drawn at both sizes");
        d.Palette(true,false);
        using(var light=d.Emblem(64)){
            d.Palette(false,false);
            using(var dark=d.Emblem(64))Check(Same(light,dark),"Emblem keeps its colours in every palette");
        }
        Check(Small(d,16)&&Small(d,20)&&Small(d,24)&&!Small(d,32)&&!Small(d,40),"Small emblem at 24 px and below");
    }
    // Package icons for the Microsoft Store build, drawn by the same code as Billy.ico.
    static void StoreIcons(Dashboard d,string folder){
        Action<string,int> save=(name,size)=>{using(var b=d.Emblem(size))b.Save(Path.Combine(folder,name+".png"),ImageFormat.Png);};
        foreach(int scale in new[]{100,200}){
            save("StoreLogo.scale-"+scale,scale/2);
            save("Square44x44Logo.scale-"+scale,44*scale/100);
            save("Square150x150Logo.scale-"+scale,150*scale/100);
        }
        foreach(int size in new[]{16,24,32,48,256})
            foreach(string form in new[]{"","_altform-unplated","_altform-lightunplated"})
                save("Square44x44Logo.targetsize-"+size+form,size);
    }
    static readonly DateTime start=new DateTime(2026,1,1,19,17,0);
    static string[] tasks={"Canvas Studio","Video Editor","Browser","Desktop Composer","Music Player","Explorer","Search","Streaming Studio","Terminal","Notes","Calendar"};
    static void Sample(Dashboard d,int i,Random rand){
        var sample=new Snapshot{time=start.AddSeconds(i),Free=718,Capacity=1863,CpuTemp=55.7};
        sample.sys=new SystemSample{Cpu=Noise(rand,i,29),ClockMHz=4370,TotalMiB=32768,UsedMiB=13623,DiskRead=20231358,DiskWrite=3416467,
            DiskBusy=Noise(rand,i+20,19),NetUp=273232+rand.Next(754023),NetDown=124000*Noise(rand,i-7,39),Adapter="Ethernet",Uptime=182184,
            Threads=Enumerable.Range(0,d.data.logical.Length).Select(k=>Noise(rand,i+5*k,16+k%6*7)).ToArray()};
        if(i==47)sample.sys.Cpu=96;
        sample.gpu=new GpuSample{Name="Graphics adapter",Load=Noise(rand,i+17,51),Temperature=54,UsedMiB=4928,TotalMiB=12288,Power=124,PowerLimit=275,ClockMHz=2250,MemClockMHz=9300,Fan=39,Encoder=4,Decoder=18};
        sample.procs=new ProcessSample{Rows=tasks.Select((t,j)=>new ProcessRow{Name=t,Pid=4402+j*31,Cpu=(i==47&&j==1?65:15.0/(1+j)+rand.NextDouble()),MiB=2103.0/(j+1),ReadBps=rand.Next(4212324),WriteBps=rand.Next(500000)}).ToArray(),
            Count=tasks.Length,ThreadCount=366,HandleCount=14532};
        d.Accept(sample);
    }
    [STAThread]
    public static int Main(string[] args){
        using(var d=new Dashboard()){
            if(args.Contains("icon")){using(var s=File.Create("Billy.ico"))d.SaveIcon(s);return 0;}
            if(args.Length==2&&args[0]=="store"){StoreIcons(d,args[1]);return 0;}
            Emblem(d);
            capture=args.Contains("capture");d.processor="Desktop processor";
            if(capture)using(var b=d.Emblem(300))b.Save("logo.png",ImageFormat.Png);
            for(int i=0;i<5;i++){d.GoTo(i);Draw(d,960,690);}
            var r=new Random(42);
            for(int i=0;i<=60;i++)Sample(d,i,r);
            Check(d.span==60&&d.Peak()==13&&d.data.Leader(13).Name==tasks[1],"Peak linked to original sample");
            d.paused=true;
            for(int theme=0;theme<2;theme++){
                d.Palette(theme==1,false);
                string prefix=theme==1?"light":"dark";
                Check(d.light==(theme==1),"System palette");
                for(int i=0;i<5;i++){
                    d.GoTo(i);
                    if(i==3)d.selected=d.Peak();
                    Draw(d,1527,1108,prefix+i);Draw(d,960,690,prefix+i+"small");Draw(d,1920,1080,prefix+i+"wide");
                }
                d.compact=true;Draw(d,490,324,prefix+"mini");Draw(d,392,260,prefix+"compact");Draw(d,314,240,prefix+"narrow");d.compact=false;
            }
            d.prefs.Theme=2;d.Palette(true,false);Check(!d.light,"Dark override");
            d.prefs.Theme=1;d.Palette(false,false);Check(d.light,"Light override");
            d.Palette(false,true);Check(d.highContrast,"Contrast override");
            d.GoTo(0);Draw(d,1527,1108,"contrast");
            var rect=d.buttons["chart.cpu"];
            Check(d.InspectIndex("chart.cpu",rect.Left*d.scale)==60&&d.InspectIndex("chart.cpu",rect.Right*d.scale)==0,"Timeline bounds");
            d.prefs.HideNames=true;Check(!d.Summary().Contains("Video Editor")&&!d.Summary().Contains("Canvas Studio")&&!d.Summary().Contains("4402"),"Private summary");
            d.prefs.ShowGpu=false;Draw(d,960,690);
            d.GoTo(3);Draw(d,960,690);d.GoTo(2);Draw(d,960,690);
            Check(!d.buttons.ContainsKey("search"),"Private table");
            d.prefs.HideNames=false;
            d.query="vIDeo";Check(d.Sorted(true).Single().Name==tasks[1],"Name filter");
            d.query="4402";Check(d.Sorted(true).Single().Name==tasks[0],"PID filter");
            d.query="";d.SortBy(3);Check(d.Sorted(true).First().Name==tasks[0],"Sort by memory");
            d.SortBy(3);Check(d.Sorted(true).Last().Name==tasks[0],"Reverse sort");
            d.query="absent";Draw(d,960,690);
            d.GoTo(0);d.prefs.ShowGpu=true;d.Palette(false,false);
            Check(!d.Moving,"Pause stops animation");d.paused=false;
            d.allowMotion=false;Check(!d.Moving,"Reduced motion");d.allowMotion=true;
            d.prefs.Smooth=false;Check(!d.Moving,"Manual motion preference");d.prefs.Smooth=true;
            float prev=100;
            for(int i=0;i<=60;i++){
                float x=Dashboard.PlotX(100,12,62,61,i/60f);
                Check(x<prev,"Continuous leftward sweep");prev=x;
            }
            Check(Math.Abs(prev-Dashboard.PlotX(100,13,63,61,0))<.001,"Sweep continuity");
            using(var b=new Bitmap(1440,1050))using(var g=Graphics.FromImage(b)){
                for(int j=0;j<3;j++)d.PaintFrame(g,b.Width,b.Height,j/2f);
            }
            Check(d.data.cpu.Count==61&&d.data.cpu[13]==96,"Rendering does not add or change samples");
            d.Accept(new Snapshot{time=start.AddSeconds(83)});
            Check(d.data.cpu.Count==84&&d.data.stamps.Count==84&&d.data.Leader(0)==null,"Keep samples before a gap");
            Check(d.data.cpu[36]==96&&double.IsNaN(d.data.cpu[1])&&d.At(1)=="Gap"&&d.data.SampleCount(83)==62,"No fabricated gap readings");
            for(int i=0;i<902;i++)d.data.Add(new Snapshot{time=start.AddSeconds(84+i)});
            d.prefs.History=900;Check(d.span==900,"15 minutes bounded");
            var area=new Rectangle(-1280,0,1280,720);
            Check(area.Contains(MonitorForm.Fit(new Rectangle(900,500,1700,900),area,false)),"Removed display recovery");
            Check(MonitorForm.Fit(new Rectangle(0,0,12,34),area,true).Width==392,"Compact minimum");
            Console.WriteLine("View tests passed: {0}",checks);
            return 0;
        }
    }
}
