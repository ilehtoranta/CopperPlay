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
    readonly SceneRegistration registration;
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
        registration=new(width,height);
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
            var motion=registration.Match(previous,next);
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
