namespace CopperPlay;

// Displacement of reference pixels in the new frame. No scene geometry,
// palette or expected direction is supplied by the host.
public readonly record struct CameraMotion(int X,int Y)
{
    public static CameraMotion Detect(int[] reference,int[] current,int width,int height)
    {
        if(width<=0 || height<=0 || reference.Length!=checked(width*height) || current.Length!=reference.Length)
            throw new ArgumentException("Expected equally sized rasters.");
        // Sample textured changed patches in the reference. Repetitive
        // patterns must not vote multiple times for the same translation.
        uint Shape(int[] image,int i)
        {
            uint h=2166136261;
            for(int y=-2;y<=2;y+=2)
            for(int x=-2;x<=2;x+=2) h=unchecked((h^(uint)image[i+x+y*width])*16777619);
            return h;
        }
        var anchors=new Dictionary<uint,int>();
        int spacing=Math.Max(4,Math.Min(width,height)/48);
        for(int y=2;y<height-2;y+=spacing)
        for(int x=2;x<width-2;x+=spacing)
        {
            int i=y*width+x;
            if(reference[i]==current[i] || reference[i]==reference[i+2] && reference[i]==reference[i+2*width]) continue;
            uint h=Shape(reference,i);
            if(!anchors.TryAdd(h,i)) anchors[h]=-1;
        }
        if(anchors.Count<8) return default;
        var matches=new Dictionary<int,int>();
        for(int y=2;y<height-2;y++)
        for(int x=2;x<width-2;x++)
        {
            int i=y*width+x;
            if(current[i]==current[i+2] && current[i]==current[i+2*width]) continue;
            if(anchors.TryGetValue(Shape(current,i),out int origin) && origin>=0 &&
                !matches.TryAdd(origin,i)) matches[origin]=-1;
        }
        var best=matches.Where(p=>p.Value>=0).GroupBy(p=>new CameraMotion(
            p.Value%width-p.Key%width,p.Value/width-p.Key/width)).MaxBy(g=>g.Count());
        if(best==null || best.Count()<8 || best.Count()*2<matches.Count(p=>p.Value>=0)) return default;
        int spanX=best.Max(p=>p.Key%width)-best.Min(p=>p.Key%width);
        int spanY=best.Max(p=>p.Key/width)-best.Min(p=>p.Key/width);
        if(spanX<width/5 || spanY<height/6) return default;
        return best.Key;
    }

    // Work in reference coordinates. Ignore newly exposed strips and
    // fixed overlays. Keep local deviations inside the common view.
    public int[] Compensate(int[] reference,int[] current,int width)
    {
        if(width<=0 || reference.Length%width!=0 || reference.Length!=current.Length)
            throw new ArgumentException("Expected equally sized rasters.");
        if(this==default) return current;
        var result=(int[])reference.Clone();
        int height=current.Length/width;
        for(int i=0;i<result.Length;i++)
        {
            int x=i%width+X,y=i/width+Y;
            if((uint)x>=width || (uint)y>=height) continue;
            int shifted=y*width+x;
            if(current[shifted]!=reference[shifted] &&
                (current[i]!=reference[i] || reference[i]==reference[shifted]))
                result[i]=current[shifted];
        }
        return result;
    }
}
