using System;
using Billy;

internal static class SessionTests {
    static int count;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);count++;}
    [STAThread]public static void Main(){
        Check(FrameClock.FallbackDelay(60,0)==17,"60 Hz fallback");
        Check(FrameClock.FallbackDelay(144,0)==7,"144 Hz fallback");
        Check(FrameClock.FallbackDelay(240,0)==4,"240 Hz fallback");
        Check(FrameClock.FallbackDelay(120,3)==5,"Deduct paint time");
        Check(FrameClock.FallbackDelay(0,0)==17,"Unknown refresh rate");
        Check(FrameClock.FallbackDelay(60,90)==1,"Slow compositor cannot spin");
        bool first,second;
        using(var a=InstanceSignal.Open(out first))using(var b=InstanceSignal.Open(out second)){
            Check(first&&!second,"One session owner");
            b.Set();Check(a.WaitOne(0)&&!a.WaitOne(0),"Exactly one restore request");
        }
        using(var c=InstanceSignal.Open(out first))Check(first,"Release on close");
        var q=new PendingSamples();
        var at=new DateTime(2026,12,1);
        for(int i=0;i<63;i++)Check(q.Push(1,new Snapshot{time=at.AddSeconds(i)})==(i==0),"One queued callback");
        var batch=q.Take(1);
        Check(batch.Length==60&&batch[0].time==at.AddSeconds(3)&&batch[59].time==at.AddSeconds(62),"Bounded ordered backlog");
        q.Push(1,new Snapshot());q.Push(2,new Snapshot{time=at});
        Check(q.Take(2).Length==1,"Old sampler revision cleared");
        q.Push(2,new Snapshot());Check(q.Take(3).Length==0,"Paused samples never delivered");
        var d=new Data();
        d.Add(new Snapshot{time=at,CpuTemp=77});
        d.Add(new Snapshot{time=at.AddSeconds(5),CpuTemp=60});
        Check(d.Back(5)==5&&d.Back(4)==0&&d.cpuHeat[5]==77&&d.cpuHeat[0]==60,"Gap bounds and readings");
        Check(double.IsNaN(d.cpuHeat[4])&&double.IsNaN(d.stamps[1])&&d.SampleCount(5)==2,"Missing data is absent");
        d.Add(new Snapshot{time=at});Check(d.stamps.Count==1,"Backwards clock boundary");
        Console.WriteLine("Session tests passed: "+count);
    }
}
