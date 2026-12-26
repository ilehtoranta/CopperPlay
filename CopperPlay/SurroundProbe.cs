namespace CopperPlay;

// A field of colour entering a neighbourhood is evidence about the local
// scene. Even a persistent screen anchor can be a HUD element.
public sealed record SurroundChange(int Anchor,string Side,int Colour,int Start,int Last,int ExclusiveThrough)
{
    internal bool Valid(int gap,int through)=>Anchor>0 && Side is "left" or "right" or "above" or "below" &&
        Colour is >=0 and <=0xffffff && Start>=2 && Start<=gap && Last>=gap && Last<=through && Last-Start>=2 &&
        ExclusiveThrough>=Start+1 && ExclusiveThrough<=Last;
}

internal sealed class SurroundProbe
{
    readonly ObjectTrack? anchor;
    internal ObjectTrack? Anchor=>anchor;
    internal int[]? Broad(int index)=>samples[index].Length==0 ? null : samples[index];
    readonly int width;
    readonly List<int[]> samples=[];
    public SurroundProbe(ObjectTrack[] objects,int width)
    {
        if(width<=0) throw new ArgumentOutOfRangeException(nameof(width));
        this.width=width;
        // Fix a single reference before seeing outcomes. Do not select the
        // anchor by searching for the largest difference between branches.
        anchor=objects.Where(o=>o.Missing==0 && o.Samples>=6 && !o.Detached &&
                o.Width>=6 && o.Height>=6 && o.Width<=width/3 &&
                Math.Abs((long)o.Dx)*8<=o.Width && Math.Abs((long)o.Dy)*8<=o.Height)
            .OrderByDescending(o=>o.Samples).ThenByDescending(o=>o.Area).ThenBy(o=>o.Id).FirstOrDefault();
    }

    public void Add(int[] pixels)
    {
        if(anchor is not {} a) return;
        int h=pixels.Length/width;
        if(a.Height>h/3 || a.X<a.Width || a.X>=width-a.Width || a.Y<a.Height || a.Y>=h-a.Height)
        {
            samples.Add([]);
            return;
        }
        // Check the reference is still visible. No extrapolation across gaps.
        int support=0;
        for(int y=a.Y-a.Height/2;y<a.Y+(a.Height+1)/2;y++)
        for(int x=a.X-a.Width/2;x<a.X+(a.Width+1)/2;x++)
            if(pixels[y*width+x]==a.Color) support++;
        if(support<Math.Max(4,a.Area/4)) {samples.Add([]);return;}
        var colours=new int[8];
        Span<int> bins=stackalloc int[512];
        // Sample a second strip further out. A small passing component
        // can fill the near strip without extending across both.
        for(int side=0;side<8;side++)
        {
            bool horizontal=side%4<2;
            int offset=side<4 ? 17 : 24;
            int sign=side%2==0 ? -1 : 1;
            bins.Clear();
            int winner=0;
            for(int j=0;j<8;j++)
            for(int i=0;i<8;i++)
            {
                int x=a.X+(horizontal ? sign*(offset+i)*a.Width/32 : (2*j-7)*a.Width/16);
                int y=a.Y+(horizontal ? (2*j-7)*a.Height/16 : sign*(offset+i)*a.Height/32);
                int c=pixels[y*width+x];
                int bin=((c>>21&7)<<6)|((c>>13&7)<<3)|(c>>5&7);
                if(++bins[bin]>bins[winner]) winner=bin;
            }
            colours[side]=bins[winner]>=36 ? winner : -1;
        }
        samples.Add(colours);
    }

    public static SurroundChange? Compare(SurroundProbe[] probes,int gap,int through)
    {
        if(probes[0].anchor is not {Id:>0} a || probes.Any(p=>p.anchor!=a || p.width!=probes[0].width)) return null;
        string[] names=["left","right","above","below"];
        SurroundChange? best=null;
        for(int side=0;side<4;side++)
        {
            int At(int arm,int i)=>probes[arm].samples[i] is {Length:8} colours ? colours[side] : -2;
            int colour=At(2,gap-1);
            if(colour<0 || probes.Any(p=>p.samples[0].Length==0 || p.samples[0][side]==colour)) continue;
            bool Present(int i)=>At(2,i)==colour && At(3,i)==colour;
            bool Exclusive(int i)=>At(0,i)!=-2 && At(1,i)!=-2 && At(0,i)!=colour && At(1,i)!=colour;
            if(!Present(gap-1)) continue;
            int first=gap,last=gap;
            while(first>1 && Present(first-2)) first--;
            while(last<through && Present(last)) last++;
            // Require a common baseline, then an earlier change in both
            // lower arms. A higher arm may subsequently enter the same patch.
            if(first<2 || !Exclusive(first-2) || At(2,first-2)==-2 ||
                At(3,first-2)==-2 || At(2,first-2)==colour || At(3,first-2)==colour) continue;
            int exclusive=first-1;
            while(exclusive<last && Exclusive(exclusive)) exclusive++;
            if(exclusive<first+1 || last-first<2 || best!=null && last-first<=best.Last-best.Start) continue;
            int rgb=((colour>>6)<<21)|((colour>>3&7)<<13)|((colour&7)<<5);
            best=new(a.Id,names[side],rgb,first,last,exclusive);
        }
        return best;
    }
}
