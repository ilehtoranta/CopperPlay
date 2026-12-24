namespace CopperPlay;

// A branch-local map. Motion must differ from the passive timeline and still
// be visible at follow-up. Appearance alone never establishes displacement.
public sealed record PlaceSample(int X,int Y,byte[] Descriptor)
{
    // Keep passive displacement for localization only. It can reveal a setback.
    public CameraMotion Passive { get; init; }
    public byte[] BeforeLandmarks { get; init; } = [];
    public byte[] Landmarks { get; init; } = [];

    private static byte[] LandmarksOf(int[] pixels,int width,int height)
    {
        var features=new byte[48*32];
        for(int y=0;y<32;y++)
        for(int x=0;x<48;x++)
        {
            int i=y*(height-3)/32*width+x*(width-3)/48;
            if(pixels[i]==pixels[i+2] && pixels[i]==pixels[i+2*width]) continue;
            uint hash=unchecked((uint)pixels[i]*16777619^(uint)pixels[i+2]*31^(uint)pixels[i+2*width]);
            features[y*48+x]=(byte)(1+hash%255);
        }
        return features;
    }

    // Repeated scenery can leave too few globally unique features. Vote with
    // larger textured patches, requiring agreement across a broad part of the view.
    internal static CameraMotion Translation(int[] before,int[] end,int width,int height)
    {
        var detected=CameraMotion.Detect(before,end,width,height);
        if(detected!=default || width<32 || height<32) return detected;
        const int radius=4;
        uint Shape(int[] image,int i)
        {
            uint h=2166136261;
            for(int y=-radius;y<=radius;y+=radius)
            for(int x=-radius;x<=radius;x+=radius)
                h=unchecked((h^(uint)image[i+x+y*width])*16777619);
            return h;
        }
        bool Flat(int[] image,int i) => image[i]==image[i+radius] && image[i]==image[i+radius*width];
        var anchors=new Dictionary<uint,List<int>>();
        int stride=Math.Max(4,Math.Min(width,height)/64), count=0;
        for(int y=radius;y<height-radius;y+=stride)
        for(int x=radius;x<width-radius;x+=stride)
        {
            int i=y*width+x;
            if(before[i]==end[i] || Flat(before,i)) continue;
            uint h=Shape(before,i);
            if(!anchors.TryGetValue(h,out var group)) anchors[h]=group=[];
            group.Add(i);
            count++;
        }
        if(count<12) return default;
        var votes=new Dictionary<CameraMotion,List<int>>();
        for(int y=radius;y<height-radius;y++)
        for(int x=radius;x<width-radius;x++)
        {
            int i=y*width+x;
            if(Flat(end,i) || !anchors.TryGetValue(Shape(end,i),out var group) || group.Count>8) continue;
            foreach(int origin in group)
            {
                var shift=new CameraMotion(x-origin%width,y-origin/width);
                if(!votes.TryGetValue(shift,out var points)) votes[shift]=points=[];
                points.Add(origin);
            }
        }
        var best=votes.OrderByDescending(v=>v.Value.Count).Take(2).ToArray();
        if(best.Length==0) return default;
        var hits=best[0].Value;
        if(hits.Count<12 || hits.Count*5<count || best.Length>1 && hits.Count*4<best[1].Value.Count*5 ||
            hits.Max(i=>i%width)-hits.Min(i=>i%width)<width/5 ||
            hits.Max(i=>i/width)-hits.Min(i=>i/width)<height/6) return default;
        return best[0].Key;
    }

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
        var shift=Translation(before,end,width,height);
        long Projection(CameraMotion m) => (long)m.X*shift.X+(long)m.Y*shift.Y;
        bool confirmed=shift!=default && controls.Count>0 &&
            Projection(Translation(before,later,width,height))*2>=Projection(shift) &&
            controls.All(c=>Projection(Translation(before,c,width,height))<=0);
        int dx=(int)Math.Round(1000.0*shift.X/width),dy=(int)Math.Round(1000.0*shift.Y/height);
        return new(confirmed?dx:0,confirmed?dy:0,descriptor)
        {
            Passive=confirmed ? default : new(dx,dy),
            BeforeLandmarks=LandmarksOf(before,width,height),
            Landmarks=LandmarksOf(end,width,height)
        };
    }
}

internal sealed record ColdPlace(int X,int Y,byte[] View,ColdPlace? Parent,int Covered)
{
    public int Retained { get; init; }
    public int Frontier { get; init; }
    private byte[] Landmarks { get; init; } = [];
    private byte[] Origin { get; init; } = [];
    private int Radius => Math.Max(Math.Abs(X),Math.Abs(Y));

    private static bool SameView(byte[] a,byte[] b)
    {
        if(a.Length==0 || a.Length!=b.Length) return false;
        int common=0,visible=0;
        for(int i=0;i<a.Length;i++)
        {
            if(a[i]==0 && b[i]==0) continue;
            visible++;
            if(a[i]==b[i]) common++;
        }
        return common>=24 && common*4>=visible*3;
    }

    private static double Difference(byte[] a,byte[] b)
    {
        int total=0;
        for(int i=0;i<a.Length;i++) total+=Math.Min(64,Math.Abs(a[i]-b[i]));
        return (double)total/a.Length;
    }

    internal static ColdPlace Advance(ColdPlace? previous,PlaceSample sample)
    {
        if(sample.Descriptor.Length!=216) throw new ArgumentException("Expected 12 by 6 RGB tiles.");
        int x=checked((previous?.X??0)+sample.X+sample.Passive.X);
        int y=checked((previous?.Y??0)+sample.Y+sample.Passive.Y);
        var origin=previous?.Origin??sample.BeforeLandmarks.ToArray();
        bool moved=sample.X!=0 || sample.Y!=0;
        // Close loops against this ancestry only. Reacquiring a view corrects
        // missed motion without awarding the intervening distance.
        int ceiling=int.MaxValue;
        if(SameView(sample.Landmarks,origin)) x=y=0;
        else for(var old=previous;old!=null;old=old.Parent)
            if(SameView(sample.Landmarks,old.Landmarks))
            {
                x=old.X;
                y=old.Y;
                ceiling=old.Retained;
                break;
            }
        int radius=Math.Max(Math.Abs(x),Math.Abs(y));
        int change=radius-(previous?.Radius??0);
        int limit=Math.Max(Math.Abs(sample.X),Math.Abs(sample.Y));
        // A passive excursion and return should leave the earned distance intact.
        int retained=Math.Min(Math.Min(radius,ceiling),(previous?.Retained??0)+Math.Clamp(change,0,limit));
        var current=new ColdPlace(x,y,sample.Descriptor.ToArray(),previous,previous?.Covered??0)
        {
            Origin=origin,Landmarks=sample.Landmarks.ToArray(),Retained=retained,
            Frontier=Math.Max(previous?.Frontier??0,retained)
        };
        if(!moved || retained==0) return current;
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
