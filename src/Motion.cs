using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Billy {
    // The source has one value per sample. A render clock reveals the newest
    // measured segment over the next interval. Never write a frame into history.
    internal partial class Dashboard {
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly List<Action<float>> traces=new List<Action<float>>();
        readonly List<Bitmap> tiles=new List<Bitmap>();
        void ClearTraces(){
            traces.Clear();foreach(var tile in tiles)tile.Dispose();tiles.Clear();
        }
        BufferedGraphics still;
        readonly BufferedGraphicsContext cache=new BufferedGraphicsContext();
        Size bufferSize;
        bool collecting;
        internal bool dirty=true, allowMotion=true;
        internal bool Moving {get{return prefs.Smooth&&allowMotion&&!paused&&inspect<0&&(compact||page!=4)&&data.cpu.Count>=2;}}
        internal bool NeedsFrame {get{return Moving && clock.ElapsedMilliseconds<=prefs.Interval*1000+50;}}
        internal float Progress {get{return !Moving?1:Math.Min(1f,(float)clock.Elapsed.TotalSeconds/prefs.Interval);}}
        internal void Accept(Snapshot sample){
            data.Add(sample);
            clock.Restart();dirty=true;
        }
        internal void ReleaseCache(){
            ClearTraces();if(still!=null){still.Dispose();still=null;}
            dirty=true;
        }
        internal void PaintFrame(Graphics target,int width,int height,float progress){
            if(width<1||height<1)return;
            if(!Moving || (long)width*height>16588800){
                if(still!=null)ReleaseCache();
                Render(target,width,height);
                return;
            }
            if(still==null||bufferSize.Width!=width||bufferSize.Height!=height){
                ReleaseCache();
                bufferSize=new Size(width,height);
                cache.MaximumBuffer=new Size(width+1,height+1);
                still=cache.Allocate(target,new Rectangle(0,0,width,height));
            }
            // Typography, grid, cards, lists and axes change at sampling speed.
            // Only the graph paths are recomputed between samples.
            if(dirty){
                ClearTraces();collecting=true;
                try{Render(still.Graphics,width,height);}
                finally{collecting=false;}
                dirty=false;
            }
            still.Render(target);
            var state=target.Save();g=target;
            g.ScaleTransform(scale,scale);g.InterpolationMode=InterpolationMode.Bilinear;g.SmoothingMode=SmoothingMode.AntiAlias;
            foreach(var trace in traces)trace(progress);
            target.Restore(state);g=null;
        }
        // While the history is filling, expand its scale continuously too.
        internal static float PlotX(float width,int index,int count,int window,float progress){
            float back=index-1+progress;
            float span=Math.Min(window-1,Math.Max(1,count-2+progress));
            return width-width*back/Math.Max(1,span);
        }
        void Plot(Series series,float x,float y,float w,float h,int span,double max,Color c,float thickness=2.2f,bool fill=true,bool cursor=true){
            if(series.Count==0||w<2||h<1||span<1)return;
            int window=span;
            if(collecting&&series.Count>=2){
                // Distinguish a filling trace from a full history window.
                if(span==series.Count)window=Math.Max(span,Math.Min(901,prefs.History/prefs.Interval+1));
                int n=Math.Min(series.Count,span+1);
                if(double.IsNaN(max)||max<=0)max=1;
                float[] ys=new float[n];
                for(int i=0;i<n;i++)ys[i]=y+h-h*(float)Math.Max(0,Math.Min(1,series[i]/max));
                if(n>=24&&(page==1||page==3||compact||n>140||h<40)&&h>28)
                    Tile(x,y,w,h,ys,series.Count,window,c,thickness,fill,cursor);
                else traces.Add(t=>DrawTrace(x,y,w,h,ys,series.Count,window,c,thickness,fill,cursor,t));
            }else{
                int n=Math.Min(series.Count,span);
                if(double.IsNaN(max)||max<=0)max=1;
                float[] ys=new float[n];
                for(int i=0;i<n;i++)ys[i]=y+h-h*(float)Math.Max(0,Math.Min(1,series[i]/max));
                DrawTrace(x,y,w,h,ys,n,n,c,thickness,fill,cursor,1);
            }
        }
        // Dense traces can hold several observations per physical pixel.
        // Keep the highest and lowest crossing within each pixel column, including
        // narrow peaks. Reuse the pixel buffer for the duration of the sweep.
        void Tile(float x,float y,float w,float h,float[] ys,int count,int window,Color c,float weight,bool fill,bool cursor){
            int left=(int)Math.Round(x*scale),top=(int)Math.Round(y*scale)-2;
            int width=Math.Max(2,(int)Math.Round(w*scale)),height=(int)Math.Round(h*scale)+5;
            var tile=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
            tiles.Add(tile);
            int[] pixels=new int[width*height],colors=new int[256];
            for(int i=0;i<256;i++)colors[i]=(i<<24)|((c.R*i/255)<<16)|((c.G*i/255)<<8)|(c.B*i/255);
            float[] low=new float[width],high=new float[width];
            float radius=Math.Max(.6f,scale*weight/2);
            traces.Add(t=>{
                Array.Clear(pixels,0,pixels.Length);
                for(int i=0;i<width;i++){low[i]=height;high[i]=-1;}
                float step=width/Math.Max(1,Math.Min(window-1,count-2+t));
                for(int j=ys.Length-1;j>0;j--){
                    float y1=ys[j]*scale-top,y2=ys[j-1]*scale-top;
                    if(float.IsNaN(y1)||float.IsNaN(y2))continue;
                    float x1=width-(j-1+t)*step;
                    int end=Math.Min(width,(int)Math.Ceiling(x1+step));
                    for(int i=Math.Max(0,(int)x1);i<end;i++){
                        float a=y1+(y2-y1)*Math.Max(0,(i-x1)/step);
                        float b=y1+(y2-y1)*Math.Min(1,(i+1-x1)/step);
                        low[i]=Math.Min(low[i],Math.Min(a,b));high[i]=Math.Max(high[i],Math.Max(a,b));
                    }
                }
                for(int i=0;i<width;i++){
                    if(high[i]<0)continue;
                    float a=low[i]-radius,b=high[i]+radius;
                    int k=Math.Max(0,(int)a),end=Math.Min(height,(int)Math.Ceiling(b));
                    for(;k<end;k++){
                        int intensity=(int)(255*(Math.Min(k+1,b)-Math.Max(k,a)));
                        pixels[k*width+i]=colors[Math.Min(255,Math.Max(0,intensity))];
                    }
                    if(fill)for(;k<height-2;k++)pixels[k*width+i]=colors[8+90*(height-k)/height];
                }
                var bits=tile.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
                try{System.Runtime.InteropServices.Marshal.Copy(pixels,0,bits.Scan0,pixels.Length);}
                finally{tile.UnlockBits(bits);}
                var save=g.Save();g.ResetTransform();g.DrawImageUnscaled(tile,left,top);g.Restore(save);
                if(cursor&&!float.IsNaN(ys[0])){
                    float yy=float.IsNaN(ys[1])?ys[0]:ys[1]+(ys[0]-ys[1])*t;
                    Dot(x+w,yy,8,A(c,40));Dot(x+w,yy,4.4f,c);Dot(x+w,yy,2,panel);
                }
            });
        }
        void DrawTrace(float x,float y,float w,float h,float[] ys,int count,int window,Color c,float weight,bool fill,bool cursor,float t){
            int n=ys.Length;
            var points=new List<PointF>(n);
            for(int i=n-1;i>=-1;i--){
                if(i>=0 && !float.IsNaN(ys[i])){
                    float xx=PlotX(w,i,count,window,t),yy=ys[i];
                    if(i==0 && n>=2) {
                        if(!float.IsNaN(ys[1]))yy=ys[1]+(ys[0]-ys[1])*t;
                        xx=w;
                    }
                    if(xx<0){
                        if(i>0&&!float.IsNaN(ys[i-1])){
                            float next=PlotX(w,i-1,count,window,t);
                            if(next>0)points.Add(new PointF(x,yy+(ys[i-1]-yy)*(-xx)/(next-xx)));
                        }
                    }else points.Add(new PointF(x+xx,yy));
                    continue;
                }
                if(points.Count>1){
                    var a=points.ToArray();
                    if(fill){
                        using(var path=new GraphicsPath()){
                            path.AddLines(a);path.AddLine(a[a.Length-1].X,y+h+.5f,a[0].X,y+h+.5f);path.CloseFigure();
                            using(var b=new LinearGradientBrush(new PointF(x,y-1),new PointF(x,y+h+2),A(c,98),A(c,9)))g.FillPath(b,path);
                        }
                    }
                    using(var pen=new Pen(c,weight)){pen.LineJoin=LineJoin.Round;g.DrawLines(pen,a);}
                }
                if(cursor&&points.Count>0&&i==-1) {
                    var last=points[points.Count-1];
                    Dot(last.X,last.Y,8,A(c,40));Dot(last.X,last.Y,4.4f,c);Dot(last.X,last.Y,2,panel);
                }
                points.Clear();
            }
        }
    }
}
