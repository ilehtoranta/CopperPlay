namespace CopperPlay;

// A branch-local map. Motion must differ from the passive timeline and still
// be visible at follow-up. Appearance alone never establishes displacement.
public sealed record PlaceSample(int X,int Y,byte[] Descriptor)
{
    public static PlaceSample Measure(int width,int height,int[] before,int[] end,int[] later,
        IReadOnlyList<int[]> controls)
    {
        if(width<12 || height<8 || end.Length!=checked(width*height))
            throw new ArgumentException("Expected full rasters.");
        // Same pooled colour representation and clipped distance as the semantic
        // place probe, sampled from the host raster without a route demonstration.
        var descriptor=new byte[12*6*3];
        int i=0;
        for(int y=1;y<7;y++)
        for(int x=0;x<12;x++)
        for(int channel=0;channel<24;channel+=8)
        {
            long sum=0;
            int count=0;
            for(int v=y*height/8;v<(y+1)*height/8;v++)
            for(int u=x*width/12;u<(x+1)*width/12;u++)
            {
                sum+=(end[v*width+u]>>channel)&255;
                count++;
            }
            descriptor[i++]=(byte)(sum/count);
        }
        var shift=CameraMotion.Detect(before,end,width,height);
        bool Forward(CameraMotion m) => (long)m.X*shift.X+(long)m.Y*shift.Y>0;
        if(shift==default || controls.Count==0 || !Forward(CameraMotion.Detect(before,later,width,height)) ||
           controls.Any(c=>Forward(CameraMotion.Detect(before,c,width,height))))
            return new(0,0,descriptor);
        return new((int)Math.Round(1000.0*shift.X/width),(int)Math.Round(1000.0*shift.Y/height),descriptor);
    }
}

internal sealed record ColdPlace(int X,int Y,byte[] View,ColdPlace? Parent,int Covered)
{
    private static double Difference(byte[] a,byte[] b)
    {
        int total=0;
        for(int i=0;i<a.Length;i++) total+=Math.Min(64,Math.Abs(a[i]-b[i]));
        return (double)total/a.Length;
    }

    internal static ColdPlace Advance(ColdPlace? previous,PlaceSample sample)
    {
        if(sample.Descriptor.Length!=216) throw new ArgumentException("Expected 12 by 6 RGB tiles.");
        int x=(previous?.X??0)+sample.X,y=(previous?.Y??0)+sample.Y;
        var current=new ColdPlace(x,y,sample.Descriptor.ToArray(),previous,previous?.Covered??0);
        if(sample.X==0 && sample.Y==0) return current;
        // Only reward new territory. Compare recent observations in order to
        // reject loops without conflating equal pictures on different forks.
        for(var old=previous;old!=null;old=old.Parent)
        {
            if(old.Parent?.Covered==old.Covered) continue;
            if(Math.Abs(x-old.X)<50 && Math.Abs(y-old.Y)<50) return current;
            int matched=0;
            var cursor=old;
            for(var p=current;p!=null && cursor!=null && matched<6;p=p.Parent)
            {
                if(Difference(p.View,cursor.View)>2) break;
                matched++;
                cursor=cursor.Parent;
            }
            if(matched>=3) return current;
        }
        if(Math.Abs(x)<50 && Math.Abs(y)<50) return current;
        return current with {Covered=current.Covered+1};
    }
}
