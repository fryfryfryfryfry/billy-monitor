using System;
using System.Drawing;
using System.Linq;
using Billy;

static class StableTests {
    static int tests;
    static void Check(bool ok,string test){ if(!ok)throw new Exception(test);++tests; }
    static Snapshot Sample(int sec,int drop=-1){
        var s=new Snapshot{time=new DateTime(2026,12,30,16,00,00).AddSeconds(sec),CpuTemp=74.9};
        s.sys.Cpu=sec%2==1?9:100;
        s.sys.NetUp=5000;s.sys.NetDown=sec%2==1?15000:1500000;
        var rows=Enumerable.Range(1,30).Where(i=>i!=drop).Select(i=>new ProcessRow{
            Pid=i,Cpu=sec%2==1?i:31-i,Name="Task"+i,ReadBps=sec%3==0?98:1701100,MiB=1600-sec
        }).ToArray();
        s.procs=new ProcessSample{Count=rows.Length,Rows=rows};return s;
    }
    [STAThread]public static void Main(){
        using(var d=new Dashboard()){
            d.Accept(Sample(0));d.Accept(Sample(1));
            var first=d.DisplayRows(false).Select(r=>r.Pid).ToArray();
            Check(first[0]==30,"Initial rank");
            for(int i=2;i<=10;i++){
                d.Accept(Sample(i));
                var r=d.DisplayRows(false);
                Check(first.SequenceEqual(r.Select(o=>o.Pid)),"Stable rows");
                Check(r.All(p=>d.data.now.procs.Rows.Contains(p)),"No stale values");
            }
            d.Accept(Sample(11));d.DisplayRows(false);
            Check(d.rankChanges==2,"Timed re-sort");
            d.Accept(Sample(12,29));var q=d.DisplayRows(false);
            Check(q[0].Pid==30&&q[2].Pid==28&&!q.Any(r=>r.Pid==29),"Exit does not shift adjacent tracks");
            Check(q.Select(p=>p.Pid).Distinct().Count()==q.Length,"No duplicate PID");
            d.Accept(Sample(13));d.DisplayRows(false);
            d.steadyRows=false;d.Accept(Sample(14));Check(d.DisplayRows(false)[0].Pid==1,"Live sort available");
            d.steadyRows=true;d.SortBy(1);var rows=d.DisplayRows(true);
            Check(rows[0].Pid==1,"PID sorting");
            d.query="Task11";Check(d.DisplayRows(true).Single().Pid==11,"Filter");
            d.query="";d.SortBy(2);d.Accept(Sample(15));Check(d.DisplayRows(true)[0].Pid==30,"Explicit sort");
            d.Accept(Sample(16));Check(d.DisplayRows(true)[0].Pid==30&&d.DisplayRows(true)[0].Cpu==1,"Keep latest values during rank hold");
            d.Accept(Sample(30));Check(d.DisplayRows(true).All(r=>double.IsNaN(r.Cpu)),"Gap data");
        }
        foreach(var compact in new[]{false,true})foreach(int theme in new[]{0,1,2})
        using(var d=new Dashboard())using(var image=new Bitmap(compact?490:1400,compact?324:1030))
        using(var g=Graphics.FromImage(image)){
            d.prefs.Theme=theme;d.Palette(false,false);d.compact=compact;
            foreach(int page in new[]{0,1,2,3}){if(page==2&&!compact)d.Choose(d.data.now.procs.Rows[4]);
                d.GoTo(page);
                for(int n=0;n<4;n++){
                    d.Accept(Sample(n+page*4));
                    foreach(float f in new[]{0,.19f,.38f,1}) d.PaintFrame(g,image.Width,image.Height,f);
                }
                Check(d.Fades>0,"Transitions available");
                d.prefs.HideNames=true;d.dirty=true;
                d.PaintFrame(g,image.Width,image.Height,0);
                Check(!d.Summary().Contains("Task"),"Privacy");
                d.prefs.HideNames=false;d.dirty=true;
            }
        }
        var v=new TraceCurve(new[]{1f,3f,5f,float.NaN},4);
        float[] a={3,4,5,float.NaN},b={1,2,5,float.NaN};
        v.MoveScale(a,b,0);Check(v.Y[0]==3,"Previous axis");
        v.MoveScale(a,b,.5f);Check(v.Y[0]==2&&float.IsNaN(v.Y[3]),"Scale changes preserve missing samples");
        v.MoveScale(a,b,1);Check(v.Y[0]==1,"Current axis");
        Console.WriteLine("Row and motion checks passed: "+tests);
    }
}
