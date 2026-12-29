namespace CopperPlay;

internal sealed class SceneRegistration(int Width,int Height)
{
    const string Map="local";

    // Coarsely sampled patches can alias on doubled or tiled pixels. Include
    // adjacent pixels as well as a wider ring, keeping only unambiguous matches.
    CameraMotion? Landmarks(int[] a,int[] b)
    {
        uint Shape(int[] image,int i)
        {
            uint hash=2166136261;
            for(int y=-5;y<=5;y+=5)
            for(int x=-5;x<=5;x+=5)
            {
                int j=i+y*Width+x;
                hash=unchecked((hash^(uint)image[j])*16777619);
                hash=unchecked((hash^(uint)image[j+1])*16777619);
            }
            return hash;
        }
        var source=new Dictionary<uint,int>();
        int stride=Math.Max(4,Math.Min(Width,Height)/32);
        for(int y=5;y<Height-5;y+=stride)
        for(int x=5;x<Width-6;x+=stride)
        {
            int i=y*Width+x;
            if(a[i]==a[i+1] && a[i]==a[i+Width]) continue;
            uint key=Shape(a,i);
            if(!source.TryAdd(key,i)) source[key]=-1;
        }
        var hits=new Dictionary<uint,int>();
        for(int y=5;y<Height-5;y++)
        for(int x=5;x<Width-6;x++)
        {
            int i=y*Width+x;
            if(b[i]==b[i+1] && b[i]==b[i+Width]) continue;
            uint key=Shape(b,i);
            if(source.TryGetValue(key,out int at) && at>=0 && !hits.TryAdd(key,i)) hits[key]=-1;
        }
        var common=hits.Where(h=>h.Value>=0).ToArray();
        Landmark Point(uint k,int i)=>new(k.ToString("X8"),new(i%Width,i/Width));
        View first=new(Map,new(0,0),common.Select(h=>Point(h.Key,source[h.Key])).ToArray());
        var aligned=View.Align(first,common.Select(h=>Point(h.Key,h.Value)).ToArray(),"");
        return aligned.Map==Map ? new(-aligned.Offset.X,-aligned.Offset.Y) : null;
    }

    public CameraMotion? Match(int[] a,int[] b)
    {
        if(Width<32 || Height<32) return null;
        CameraMotion motion=PlaceSample.Translation(a,b,Width,Height);
        if(motion!=default && Reliable(a,b,motion) &&
            PlaceSample.Translation(b,a,Width,Height)==new CameraMotion(-motion.X,-motion.Y)) return motion;
        var candidate=Landmarks(a,b);
        if(candidate is not {} shift || !Reliable(a,b,shift) ||
            Landmarks(b,a)!=new CameraMotion(-shift.X,-shift.Y)) return null;
        return shift;
    }

    // A few moving sprites can win a translation vote on a static screen.
    // Require broad, textured support, sufficient overlap and a reverse match.
    // The detector's zero also means "unknown", so check stationary views too.
    bool Reliable(int[] a,int[] b,CameraMotion motion)
    {
        int dx=motion.X,dy=motion.Y;
        if(Math.Abs(dx)>Width/2 || Math.Abs(dy)>Height/2) return false;
        int left=Math.Max(0,-dx),right=Math.Min(Width,Width-dx);
        int top=Math.Max(0,-dy),bottom=Math.Min(Height,Height-dy);
        int total=0,same=0,edges=0,aligned=0;
        int[] votes=new int[4];
        var texture=new HashSet<(int,int,int,int)>();
        for(int y=top;y<bottom-1;y++)
        for(int x=left;x<right-1;x++)
        {
            int i=y*Width+x,j=i+dy*Width+dx;
            total++;
            if(a[i]==b[j]) same++;
            if(a[i]==a[i+1] && a[i]==a[i+Width] && b[j]==b[j+1] && b[j]==b[j+Width]) continue;
            edges++;
            if(a[i]!=b[j] || a[i+1]!=b[j+1] || a[i+Width]!=b[j+Width]) continue;
            aligned++;
            votes[(x<(left+right)/2 ? 0 : 1)+(y<(top+bottom)/2 ? 0 : 2)]++;
            if(texture.Count<12) texture.Add((a[i],a[i+1],a[i+Width],a[i+Width+1]));
        }
        return same>=total*(motion==default ? .90 : .75) && aligned>=edges*.65 &&
            votes.Count(v=>v>=8)>=3 && texture.Count>=12;
    }
}
