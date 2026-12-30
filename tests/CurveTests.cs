using System;
using System.Linq;
using Billy;

internal static class CurveTests {
    static int checks;
    static void Check(bool pass,string label){
        if(!pass)throw new InvalidOperationException(label);
        checks++;
    }
    static bool Near(float a,float b){return Math.Abs(a-b)<.0001f;}
    static void TestShape(float[] y){
        var original=(float[])y.Clone();
        var curve=new TraceCurve(y,y.Length-1);
        foreach(float progress in new[]{0f,.2f,.5f,.9f,1f}){
            bool knots=true,bounds=true,turns=true,continuous=true,gaps=true;
            for(int i=1;i<y.Length;i++){
                var s=curve.Between(i,progress);
                if(float.IsNaN(y[i])||float.IsNaN(y[i-1])){
                    gaps&=float.IsNaN(curve.GetY(i,.5f,progress));continue;
                }
                knots&=curve.GetY(i,0,progress)==y[i]&&curve.GetY(i,1,progress)==y[i-1];
                if(i>1&&!float.IsNaN(y[i-2])){
                    var next=curve.Between(i-1,progress);
                    continuous&=Near(s.ThirdSlope(1),next.ThirdSlope(0));
                    if((y[i-1]-y[i])*(y[i-2]-y[i-1])<=0)
                        turns&=s.Second==s.End&&next.First==next.Start;
                }
                float last=y[i];
                for(int j=1;j<=128;j++){
                    float v=curve.GetY(i,j/128f,progress);
                    bounds&=v>=Math.Min(y[i],y[i-1])-.0001f&&v<=Math.Max(y[i],y[i-1])+.0001f;
                    bounds&=(y[i]<=y[i-1]?v>=last-.0001f:v<=last+.0001f);
                    last=v;
                }
            }
            Check(knots,"Reading changed");
            Check(bounds,"Overshoot or invented reversal");
            Check(turns,"Turn is not horizontal");
            Check(continuous,"Mismatched adjacent tangents");
            Check(gaps,"Bridged a missing segment");
        }
        Check(y.SequenceEqual(original),"Input changed");
    }
    public static int Main(){
        TestShape(new[]{0f,100,0,100,0,0,0});
        TestShape(new[]{1f,2,3,98,99,94,0,1,98,98,99});
        TestShape(new[]{99f,0,float.NaN,2,8,15,float.NaN,0,100});
        var r=new Random(42);
        TestShape(Enumerable.Range(0,902).Select(i=>(float)(100*r.NextDouble())).ToArray());
        var peak=new TraceCurve(new[]{0f,100,0},3);
        Check(peak.GetY(2,.85f,1)>94,"Pointed peak");
        Check(peak.GetY(1,.15f,1)>94,"Pointed trailing edge");
        bool axis=true;
        for(int j=0;j<=10000;j++){
            float f=j/10000f;
            axis&=Near(TraceCurve.Axis.At(TraceCurve.Parameter(f)),f);
        }
        Check(axis,"Marker drifts horizontally");
        foreach(int n in new[]{2,3,23,24,60,61,62,140,141,902}){
            float[] before=Enumerable.Range(0,n).Select(i=>(float)(50+45*Math.Sin(i*.4))).ToArray();
            int window=Math.Min(n,61);
            var first=new TraceCurve(before.Take(window+1).ToArray(),window);
            var second=new TraceCurve(new[]{20f}.Concat(before).Take(window+1).ToArray(),window);
            bool stable=true;
            for(int i=1;i<window;i++)
                for(int j=0;j<=32;j++)
                    stable&=Near(first.GetY(i,j/32f,1),second.GetY(i+1,j/32f,0));
            Check(stable,"Boundary jump at "+n);
        }
        Console.WriteLine("Curve tests passed: {0}",checks);
        return 0;
    }
}
