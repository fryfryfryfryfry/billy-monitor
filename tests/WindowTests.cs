using System;
using System.Drawing;
using System.Linq;
using Billy;

// Offscreen geometry and hit testing. These checks never open a window or load preferences.
internal static class WindowTests {
    static int checks;
    static void Check(bool ok,string message){
        if(!ok)throw new InvalidOperationException(message);
        checks++;
    }
    static void Surface(int width,int height,bool compact,bool pinned,int theme){
        using(var d=new Dashboard())
        using(var image=new Bitmap(width,height))
        using(var g=Graphics.FromImage(image)){
            d.compact=compact;d.pinned=pinned;
            d.Palette(theme==1,theme==2);
            d.Render(g,width,height);
            Check(MonitorForm.ProductTitle=="Billy's Monitor","Official window title");
            Check(d.Label("pin").Contains(MonitorForm.ProductTitle),"Accessible pin name");
            using(var font=new Font("Segoe UI Semibold",compact?(width/d.scale<390?15.5f:17f):25f,GraphicsUnit.Pixel))
            using(var format=StringFormat.GenericTypographic) {
                float right=(compact?51:84)+g.MeasureString(MonitorForm.ProductTitle,font,1000,format).Width;
                Check(right+4<=(compact?d.buttons["pause"].Left:271f),"Full product name has room");
            }
            Check(d.HeaderDrag(new Point((int)(30*d.scale),(int)(28*d.scale))),"Logo drag");
            Check(d.HeaderDrag(new Point((int)(82*d.scale),(int)(27*d.scale))),"Name drag");
            Check(d.HeaderDrag(new Point((int)(169*d.scale),(int)(28*d.scale))),"Empty space drag");
            Check(!d.HeaderDrag(new Point(-5,7))&&!d.HeaderDrag(new Point(2,-1))&&
                !d.HeaderDrag(new Point(width+1,7))&&!d.HeaderDrag(new Point(1,height-1)),"Header limits");
            Check(!d.keys.Intersect(new[]{"min","max","close"}).Any(),"Caption buttons belong to Windows");
            Check(d.buttons.ContainsKey("pin")&&d.labels["pin"].Contains("(P)")&&
                d.labels["pin"].StartsWith(pinned?"Unpin":"Keep"),"Pin state and shortcut");
            foreach(string key in d.keys){
                var r=d.buttons[key];
                if(r.Top>=76)continue;
                Check(r.Left>=0&&r.Right*d.scale<=width+1&&r.Top>=0&&r.Bottom*d.scale<=height+1,"Header bounds "+key);
                var center=new Point((int)((r.X+r.Width/2)*d.scale),(int)((r.Y+r.Height/2)*d.scale));
                Check(d.Hit(center.X,center.Y)==key&&!d.HeaderDrag(center),"Header click "+key);
            }
        }
    }
    [STAThread]
    public static int Main(){
        var restore=new DisplayPlacement();
        var desired=new Rectangle(2910,112,1430,1015);
        var temporary=MonitorForm.Within(desired,new Rectangle(0,0,1920,1040),MonitorForm.SmallestWindow);
        restore.Begin(desired,temporary);
        Check(restore.Pending&&restore.Retry(temporary,5000,true,false),"Delayed display during sign in");
        Check(restore.ToSave(temporary)==desired,"Keep original placement on temporary display");
        Check(!restore.Retry(temporary,90000,true,false),"Stop periodic checks after 90 seconds");
        Check(restore.Retry(temporary,125000,true,true),"Later display change can restore the target");
        restore.Begin(desired,desired);
        Check(!restore.Pending&&restore.ToSave(desired)==desired,"Exact saved position");
        restore.Begin(desired,temporary);
        var moved=temporary;moved.Offset(-10,0);
        Check(!restore.Retry(moved,500,true,false)&&restore.ToSave(moved)==moved,"Manual movement takes priority");
        restore.Begin(desired,temporary);
        Check(!restore.Retry(temporary,1200,false,true)&&!restore.Pending,"Maximize or minimize cancels restore");
        restore.Begin(desired,temporary);
        restore.Cancel();
        Check(!restore.Retry(temporary,600,true,true),"Do not fight a drag or compact toggle");
        restore.Begin(Rectangle.Empty,temporary);
        Check(!restore.Pending,"New profile uses default placement");
        var workspace=new Rectangle(2560,0,2560,1392);
        var full=new Rectangle(2553,0,2574,1399);
        var usable=MonitorForm.SnapArea(full,workspace,8);
        Check(MonitorForm.Within(full,usable,MonitorForm.SmallestWindow)==full,"Edge to edge Snap survives reopening");
        Check(usable.Contains(full),"Delayed screen can restore a window with an invisible frame");
        Check(MonitorForm.SnapArea(full,workspace,0)==workspace,"Respect a borderless window");
        Check(MonitorForm.SnapArea(full,new Rectangle(0,0,2560,1392),8)==new Rectangle(0,0,2560,1392),"Absent display stays reachable");
        Check(MonitorForm.SnapArea(new Rectangle(2553,-1,2574,1400),workspace,8)==workspace,"Caption must remain visible");
        Check(MonitorForm.SnapArea(new Rectangle(2553,0,2574,1404),workspace,8)==workspace,"Keep controls clear of the taskbar");
        var half=new Rectangle(-1931,0,982,1051);
        Check(MonitorForm.SnapArea(half,new Rectangle(-1920,0,1920,1040),12).Contains(half),"Scaled left Snap on negative coordinates");
        Check(MonitorForm.SnapArea(desired,workspace,8)==workspace,"Floating positions use normal workspace");
        Check(MonitorForm.SmallestWindow.Width<=330,"Narrow Snap zones");
        Check(MonitorForm.UseCompact(new Size(500,1000),false),"Narrow layout");
        Check(MonitorForm.UseCompact(new Size(1800,470),false),"Short layout");
        Check(!MonitorForm.UseCompact(new Size(952,940),false),"Half width desktop");
        Check(MonitorForm.UseCompact(new Size(1550,980),true),"Explicit compact view");
        var left=new Rectangle(-1920,-400,1920,1040);
        var narrow=new Rectangle(-1910,-399,330,900);
        Check(MonitorForm.Within(narrow,left,MonitorForm.SmallestWindow)==narrow,"Preserve a snapped location");
        Check(left.Contains(MonitorForm.Within(new Rectangle(0,300,3400,2400),left,MonitorForm.SmallestWindow)),
            "Avoid the taskbar on a secondary display");
        Check(MonitorForm.ScreenPoint(new IntPtr((-173<<16)|(-1526&65535)))==new Point(-1526,-173),
            "Signed coordinates on secondary displays");
        foreach(int theme in new[]{0,1,2})foreach(bool pin in new[]{false,true}){
            Surface(314,240,true,pin,theme);
            Surface(494,324,true,pin,theme);
            Surface(900,620,false,pin,theme);
            Surface(1580,1150,false,pin,theme);
        }
        Console.WriteLine("Window checks passed: {0}",checks);
        return 0;
    }
}
