namespace CopperPlay;

public static partial class ObjectAttribution
{
    // Layers may move at different speeds. When there is no single camera
    // estimate, ask whether the responder is invariant to the translation
    // of every stable landmark outside the encounter. Never average layers.
    static int CameraAgreement(ObjectTrack[]?[][] left,ObjectTrack[]?[][] right,int k,int i,int j)
    {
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
        return stable*2>eligible && landmarks.Count>=3 ? leader : 0;
    }
}
