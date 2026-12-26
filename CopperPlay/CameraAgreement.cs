namespace CopperPlay;

public static partial class ObjectAttribution
{
    // Layers may move at different speeds. When there is no single camera
    // estimate, ask whether the responder is invariant to the translation
    // of every stable landmark outside the encounter. Never average layers.
    static int CameraAgreement(ObjectTrack[]?[][] left,ObjectTrack[]?[][] right,int k,int i,int j,
        out bool bounded)
    {
        bounded=false;
        if(k<2) return 0;
        (double X,double Y) Shift(int frame,int index)
        {
            var a=left[frame][index]!;var b=right[frame][index]!;
            double x=0,y=0;
            for(int n=0;n<a.Length;n++) {x+=a[n].X-b[n].X;y+=a[n].Y-b[n].Y;}
            return (x/a.Length,y/a.Length);
        }
        var first=Shift(k,i);var second=Shift(k,j);
        int eligible=0,stable=0,leader=0;
        List<ObjectTrack> landmarks=[];
        for(int m=0;m<left[k].Length;m++)
        {
            if(m==i || m==j || left[k][m] is not {} current || right[k][m]==null) continue;
            eligible++;
            var camera=Shift(k,m);
            bool Agrees(int frame)
            {
                if(left[frame][m]==null || right[frame][m]==null) return false;
                var prior=Shift(frame,m);
                return Math.Abs(prior.X-camera.X)<=1 && Math.Abs(prior.Y-camera.Y)<=1;
            }
            if(!Agrees(k-1) || !Agrees(k-2)) continue;
            stable++;
            // Preserve the usual two-pixel, two-to-one response margin
            // under every supported camera displacement.
            double Distance((double X,double Y) v)=>
                Math.Sqrt(Math.Pow(v.X-camera.X,2)+Math.Pow(v.Y-camera.Y,2));
            double a=Distance(first),b=Distance(second);
            if(Math.Max(a,b)<2 || Math.Max(a,b)<2*Math.Min(a,b)) return 0;
            int vote=a>b ? 1 : -1;
            if(leader!=0 && leader!=vote) return 0;
            leader=vote;
            if(landmarks.All(o=>Gap(o,current[0])>=1.25)) landmarks.Add(current[0]);
        }
        if(stable*2>eligible && landmarks.Count>=3) return leader;

        // Moving layers may have no stationary majority. Bound the camera
        // separately at each observation by every available bystander's
        // shift, including outliers. Require the weakest possible response
        // to beat twice the strongest possible response of the other body.
        if(eligible<5) return 0;
        List<int> witnesses=[];
        bool Measured(int m,int t)=>left[t][m]!=null && right[t][m]!=null;
        for(int m=0;m<left[k].Length;m++)
        {
            if(m==i || m==j || !Measured(m,k) || !Measured(m,k-1) || !Measured(m,k-2)) continue;
            bool Apart(int n)
            {
                for(int t=k-2;t<=k;t++)
                    if(Gap(left[t][m]![0],left[t][n]![0])<1.25 ||
                       Gap(right[t][m]![0],right[t][n]![0])<1.25) return false;
                return true;
            }
            if(witnesses.All(Apart)) witnesses.Add(m);
            if(witnesses.Count>=3) break;
        }
        if(witnesses.Count<3) return 0;
        for(int t=k-2;t<=k;t++)
        {
            if(!Measured(i,t) || !Measured(j,t)) return 0;
            double minX=double.PositiveInfinity,minY=minX,maxX=-minX,maxY=-minX;
            int count=0;
            for(int m=0;m<left[t].Length;m++)
            {
                if(m==i || m==j || !Measured(m,t)) continue;
                var offset=Shift(t,m);
                minX=Math.Min(minX,offset.X-1);maxX=Math.Max(maxX,offset.X+1);
                minY=Math.Min(minY,offset.Y-1);maxY=Math.Max(maxY,offset.Y+1);
                count++;
            }
            if(count<5) return 0;
            static double Squared(double x,double y)=>x*x+y*y;
            (double Min,double Max) Bounds(int m)
            {
                var (x,y)=Shift(t,m);
                return (Squared(x-Math.Clamp(x,minX,maxX),y-Math.Clamp(y,minY,maxY)),
                    Squared(Math.Max(Math.Abs(x-minX),Math.Abs(x-maxX)),
                            Math.Max(Math.Abs(y-minY),Math.Abs(y-maxY))));
            }
            var a=Bounds(i);var b=Bounds(j);
            int vote=a.Min>=4 && a.Min>=4*b.Max ? 1 : b.Min>=4 && b.Min>=4*a.Max ? -1 : 0;
            if(vote==0 || leader!=0 && leader!=vote) return 0;
            leader=vote;
        }
        bounded=true;
        return leader;
    }
}
