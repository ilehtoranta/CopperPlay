using System.Runtime.InteropServices;

namespace CopperPlay;

// Coordinates are in cropped scene pixels. A null Arrival records a camera
// observation only. The host must independently verify a safe player position.
public sealed record CoverageAnchor(int Id,int? Parent,string Picture,PixelPoint Offset,
    PixelPoint? Arrival,string? Raster);
public sealed record CoverageArchive(int Version,string Scope,string Map,int Width,int Height,
    int CellSize,CoverageAnchor[] Anchors);
public sealed record CoverageCell(PixelPoint Cell,int Views,int Visits);
public sealed record CoverageFrontier(PixelPoint From,PixelPoint Toward,bool Visible);

/// <summary>Optional shared spatial evidence for one continuous 2D coordinate
/// system. Never use a cell, picture or offset as a simulator identity.</summary>
public sealed class WorldCoverage
{
    readonly Dictionary<int,CoverageAnchor> anchors=[];
    readonly Dictionary<PixelPoint,CoverageCell> cells=[];
    public string Scope { get; }
    public string Map { get; }
    public int Width { get; }
    public int Height { get; }
    public int CellSize { get; }
    public IEnumerable<CoverageCell> Cells=>cells.Values;
    public IEnumerable<CoverageAnchor> Anchors=>anchors.Values;

    public WorldCoverage(string scope,string map,int width,int height,int cellSize)
    {
        if(!GameMemoryScope.Valid(scope) || string.IsNullOrWhiteSpace(map) ||
            width<1 || height<1 || (long)width*height>int.MaxValue ||
            cellSize<1 || cellSize>Math.Min(width,height) ||
            (1L+width/cellSize)*(1L+height/cellSize)>65536)
            throw new ArgumentException("Expected a scoped scene and a bounded grid.");
        (Scope,Map,Width,Height,CellSize)=(scope,map,width,height,cellSize);
    }

    void Check(string scope)
    {
        if(scope!=Scope) throw new ArgumentException("Wrong world scope.");
    }

    string Digest(int[] pixels)
    {
        if(pixels.Length!=Width*Height) throw new ArgumentException("Wrong scene dimensions.");
        return GameMemoryScope.Fingerprint("world/raster/v1",MemoryMarshal.AsBytes(pixels.AsSpan()));
    }

    // Hosts that already align landmarks can share their View directly. A
    // fresh map after a cut must have its own coverage instance.
    public void Observe(string scope,int id,int? parent,string picture,View view,PixelPoint? arrival)
    {
        Check(scope);
        if(view.Map!=Map) throw new ArgumentException("Unrelated view.");
        Add(new(id,parent,picture,view.Offset,arrival,null));
    }

    public void Start(string scope,int id,string picture,int[] pixels,PixelPoint? arrival)
    {
        Check(scope);
        Add(new(id,null,picture,new(0,0),arrival,Digest(pixels)));
    }

    // The first sample is the parent's scene. Intermediate frames can bridge
    // long actions. Publish nothing if even one link is uncertain.
    public bool Track(string scope,int parent,int id,string picture,IEnumerable<int[]> samples,
        PixelPoint? arrival,CancellationToken cancel=default)
    {
        Check(scope);
        cancel.ThrowIfCancellationRequested();
        var source=anchors[parent];
        using var frames=samples.GetEnumerator();
        if(!frames.MoveNext() || source.Raster==null || Digest(frames.Current)!=source.Raster)
            throw new InvalidDataException("Missing or mismatched parent raster.");
        var previous=(int[])frames.Current.Clone();
        var offset=source.Offset;
        bool advanced=false;
        while(frames.MoveNext())
        {
            cancel.ThrowIfCancellationRequested();
            var next=frames.Current;
            if(next.Length!=previous.Length) throw new ArgumentException("Wrong scene dimensions.");
            var motion=Match(previous,next);
            if(motion==null) return false;
            offset=new(checked(offset.X-motion.Value.X),checked(offset.Y-motion.Value.Y));
            next.CopyTo(previous,0);
            advanced=true;
        }
        cancel.ThrowIfCancellationRequested();
        if(!advanced) return false;
        Add(new(id,parent,picture,offset,arrival,Digest(previous)));
        return true;
    }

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

    CameraMotion? Match(int[] a,int[] b)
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

    // Floor division also for areas left of and above the starting view.
    int Index(long p)=>checked((int)(p>=0 ? p/CellSize : (p+1)/CellSize-1));
    PixelPoint Cell(PixelPoint offset,PixelPoint local)=>
        new(Index((long)offset.X+local.X),Index((long)offset.Y+local.Y));

    void Add(CoverageAnchor a)
    {
        if(a==null || a.Id<0 || anchors.ContainsKey(a.Id) || string.IsNullOrWhiteSpace(a.Picture) ||
            (a.Parent is int parent ? !anchors.ContainsKey(parent) : anchors.Count!=0) ||
            a.Raster!=null && !GameMemoryScope.Valid(a.Raster) ||
            a.Arrival is {} p && ((uint)p.X>=Width || (uint)p.Y>=Height) ||
            a.Offset==null || a.Offset.X<=int.MinValue+CellSize || a.Offset.Y<=int.MinValue+CellSize ||
            a.Offset.X>=int.MaxValue-Width || a.Offset.Y>=int.MaxValue-Height)
            throw new ArgumentException("Invalid coverage anchor.");
        anchors.Add(a.Id,a);
        var reached=a.Arrival==null ? null : Cell(a.Offset,a.Arrival);
        int x0=Index(a.Offset.X),x1=Index((long)a.Offset.X+Width-1);
        int y0=Index(a.Offset.Y),y1=Index((long)a.Offset.Y+Height-1);
        for(int y=y0;y<=y1;y++)
        for(int x=x0;x<=x1;x++)
        {
            PixelPoint key=new(x,y);
            cells.TryGetValue(key,out var old);
            cells[key]=new(key,(old?.Views??0)+1,(old?.Visits??0)+(key==reached ? 1 : 0));
        }
    }

    public View ViewAt(int id)=>new(Map,anchors[id].Offset,[]);

    // Break restart ties using camera observations alone, even when the
    // player is unknown. Sample nine evenly spaced points to bound work
    // independently of cell size and avoid rewarding slivers at the edges.
    internal long Exposure(int id)
    {
        if(!anchors.TryGetValue(id,out var a)) return 9;
        long views=0;
        for(int y=1;y<6;y+=2)
        for(int x=1;x<6;x+=2)
        {
            PixelPoint local=new((int)((long)x*Width/6),(int)((long)y*Height/6));
            views+=cells[Cell(a.Offset,local)].Views;
        }
        return views;
    }

    internal int? VisitCount(CheckpointNode node)
    {
        if(!anchors.TryGetValue(node.Id,out var a)) return null;
        if(a.Picture!=node.Picture) throw new InvalidDataException("Stale coverage anchor.");
        return a.Arrival==null ? null : At(a.Id,a.Arrival).Visits;
    }

    // Targets may lie outside the current viewport. They are hypotheses, not
    // claims of connectivity. An unseen cell has zero views and zero visits.
    public CoverageCell At(int id,PixelPoint local)
    {
        var cell=Cell(anchors[id].Offset,local);
        return cells.TryGetValue(cell,out var value) ? value : new(cell,0,0);
    }

    public IEnumerable<CoverageFrontier> Frontiers()
    {
        foreach(var cell in cells.Values.Where(c=>c.Visits>0))
        {
            var (x,y)=cell.Cell;
            foreach(var next in new PixelPoint[]{new(x-1,y),new(x+1,y),new(x,y-1),new(x,y+1)})
            {
                if(!cells.TryGetValue(next,out var other) || other.Visits==0)
                    yield return new(cell.Cell,next,other!=null);
            }
        }
    }

    public CoverageArchive Save()=>new(1,Scope,Map,Width,Height,CellSize,[..anchors.Values]);
    public static WorldCoverage Restore(string scope,string map,CoverageArchive archive)
    {
        if(archive is not {Version:1,Anchors:not null} || archive.Scope!=scope || archive.Map!=map)
            throw new InvalidDataException("Coverage archive mismatch.");
        var result=new WorldCoverage(scope,map,archive.Width,archive.Height,archive.CellSize);
        foreach(var anchor in archive.Anchors) result.Add(anchor);
        return result;
    }
}
