namespace CopperPlay;

public sealed record MapPin(PixelPoint Position,string Label);
public sealed record MapTile(int X,int Y,int[] Pixels,byte[] Support);
public sealed record MapFrame(int Area,PixelPoint Camera,PixelPoint? Player,bool Reacquired);
public sealed record AreaArchive(CoverageArchive Coverage,MapTile[] Tiles,MapPin[] Pins,
    PixelPoint[] Trail,int[] Last,CollectionArchive? Collection=null);
public sealed record AutoMapArchive(int Version,string Scope,int Current,AreaArchive[] Areas,bool Collect=false);
public sealed record MapImage(int Left,int Top,int Width,int Height,int[] Argb);

/// <summary>One continuous coordinate system. Pixels outside observed
/// viewports are transparent. All public positions use scene pixels.</summary>
public sealed class MapArea
{
    const int Size=32;
    readonly Dictionary<(int,int),MapTile> tiles=new();
    readonly List<MapPin> pins=[];
    readonly List<PixelPoint> trail=[];
    readonly List<PixelPoint> landmarks=[];
    readonly WorldCoverage coverage;
    internal int[] Last { get; private set; }=[];
    internal IEnumerable<PixelPoint> Landmarks=>landmarks;
    public PixelPoint Camera { get; private set; }=new(0,0);
    public IReadOnlyList<MapPin> Pins=>pins.AsReadOnly();
    public IReadOnlyList<PixelPoint> Trail=>trail.AsReadOnly();
    public IEnumerable<CoverageCell> Cells=>coverage.Cells;
    public long SeenPixels { get; private set; }
    public int Width=>coverage.Width;
    public int Height=>coverage.Height;
    public int Observations=>coverage.Anchors.Count();
    public CollectionBook Items { get; private set; }=new();
    public IEnumerable<CoverageFrontier> Frontiers()=>coverage.Frontiers();
    internal int CellSize=>coverage.CellSize;
    public void AddItem(PixelPoint position,string kind)
    {
        if(!Contains(position)) throw new ArgumentException("Unknown item location.");
        Items.Add(position,kind);
    }

    internal MapArea(WorldCoverage world)=>coverage=world;

    public void Mark(PixelPoint position,string label)
    {
        if(string.IsNullOrWhiteSpace(label) || label.Length>100 || !Contains(position))
            throw new ArgumentException("Expected a visible location and short label.");
        pins.Add(new(position,label.Trim()));
    }
    public void RemovePin(int index)=>pins.RemoveAt(index);

    // Let the player give a repeated landmark its meaning. Search only
    // observed pixels and refuse flat templates and ubiquitous textures.
    public PixelPoint[] FindSimilar(PixelPoint position)
    {
        var image=Render();
        int w=image.Width,h=image.Height;
        int x0=position.X-image.Left,y0=position.Y-image.Top;
        const int radius=5;
        if(x0<radius || y0<radius || x0>=w-radius || y0>=h-radius) return [];
        int index=x0+w*y0;
        int[] pixels=image.Argb;
        var pattern=new List<(int Delta,int Value)>();
        for(int y=-radius;y<=radius;y++)
        for(int x=-radius;x<=radius;x++)
        {
            int delta=y*w+x,value=pixels[index+delta];
            if(value==0) return [];
            pattern.Add((delta,value));
        }
        var colors=pattern.GroupBy(p=>p.Value).OrderBy(g=>g.Count()).ToArray();
        if(colors.Length<3 || colors[^1].Count()>pattern.Count*.9) return [];
        var test=colors.SelectMany(g=>g).ToArray();
        var matches=new List<PixelPoint>();
        for(int y=radius;y<h-radius;y++)
        for(int x=radius;x<w-radius;x++)
        {
            int i=y*w+x;
            if(i==index || pixels[i+test[0].Delta]!=test[0].Value) continue;
            int errors=0;
            foreach(var p in test)
            {
                int candidate=pixels[i+p.Delta];
                if(candidate==0) {errors=5;break;}
                if(candidate!=p.Value && ++errors>4) break;
            }
            if(errors>4) continue;
            var point=new PixelPoint(x+image.Left,y+image.Top);
            bool Near(PixelPoint p)=>Math.Abs(p.X-point.X)<=radius && Math.Abs(p.Y-point.Y)<=radius;
            if(Near(position) || matches.Any(Near) || pins.Any(pin=>Near(pin.Position))) continue;
            matches.Add(point);
            if(matches.Count>64) return [];
        }
        return [..matches];
    }

    public bool Contains(PixelPoint p)=>tiles.TryGetValue((p.X>>5,p.Y>>5),out var t) &&
        t.Support[(p.Y&31)*Size+(p.X&31)]>0;

    // Process contiguous strips so each tile needs one lookup per scanline.
    internal void Update(int[] pixels,PixelPoint origin,PixelPoint? player,PixelPoint? verified)
    {
        int id=Observations;
        if(id==0 || Camera!=origin || verified!=null)
        {
            coverage.Observe(coverage.Scope,id,id==0 ? null : id-1,id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                new(coverage.Map,origin,[]),verified);
            Remember(origin);
        }
        if(player!=null && (trail.Count==0 || trail[^1]!=player)) trail.Add(player);
        for(int y=0;y<Height;y++)
        for(int x=0;x<Width;)
        {
            int wx=origin.X+x,wy=origin.Y+y;
            var key=(wx>>5,wy>>5);
            if(!tiles.TryGetValue(key,out var t))
                tiles[key]=t=new(key.Item1,key.Item2,new int[Size*Size],new byte[Size*Size]);
            int k=(wy&31)*Size+(wx&31),end=x+Math.Min(Size-(wx&31),Width-x);
            // A bounded majority vote lets transient sprites wash out and
            // allows persistent changes (e.g. opened doors) to replace them.
            for(;x<end;x++,k++)
            {
                if(pixels[y*Width+x]==AutoMapper.Masked) continue;
                int rgb=pixels[y*Width+x]&0xffffff;
                if(t.Support[k]==0) { SeenPixels++; t.Pixels[k]=rgb; t.Support[k]=1; }
                else if(t.Pixels[k]==rgb) { if(t.Support[k]<7) t.Support[k]++; }
                else if(t.Support[k]>1) t.Support[k]--;
                else t.Pixels[k]=rgb;
            }
        }
        Camera=origin;
        Last=(int[])pixels.Clone();
    }

    void Remember(PixelPoint origin)
    {
        if(!landmarks.Any(p=>Math.Abs((long)p.X-origin.X)<Width/3 &&
            Math.Abs((long)p.Y-origin.Y)<Height/3)) landmarks.Add(origin);
        Camera=origin;
    }

    internal int[] Crop(PixelPoint p)
    {
        int[] pixels=new int[Width*Height];
        for(int y=0;y<Height;y++)
        for(int x=0;x<Width;)
        {
            int wx=p.X+x,wy=p.Y+y,n=Math.Min(Width-x,Size-(wx&31));
            var t=tiles[(wx>>5,wy>>5)];
            Array.Copy(t.Pixels,(wy&31)*Size+(wx&31),pixels,y*Width+x,n);
            x+=n;
        }
        return pixels;
    }

    public MapImage Render(int maxPixels=32_000_000)
    {
        int left=coverage.Anchors.Min(a=>a.Offset.X),top=coverage.Anchors.Min(a=>a.Offset.Y);
        int width=checked(coverage.Anchors.Max(a=>a.Offset.X)-left+Width);
        int height=checked(coverage.Anchors.Max(a=>a.Offset.Y)-top+Height);
        if((long)width*height>maxPixels) throw new InvalidOperationException("Map exceeds render limit.");
        var pixels=new int[width*height];
        foreach(var tile in tiles.Values)
        for(int k=0;k<Size*Size;k++)
        {
            if(tile.Support[k]==0) continue;
            int x=tile.X*Size+k%Size-left,y=tile.Y*Size+k/Size-top;
            if((uint)x>=width || (uint)y>=height) throw new InvalidDataException("Tile outside area.");
            pixels[y*width+x]=tile.Pixels[k]|unchecked((int)0xff000000);
        }
        return new(left,top,width,height,pixels);
    }

    static MapTile Copy(MapTile tile)=>new(tile.X,tile.Y,[..tile.Pixels],[..tile.Support]);
    internal AreaArchive Save()=>new(coverage.Save(),tiles.Values.Select(Copy).ToArray(),
        [..pins],[..trail],[..Last],Items.Save());
    internal static MapArea Restore(string scope,string name,AreaArchive data)
    {
        var area=new MapArea(WorldCoverage.Restore(scope,name,data.Coverage));
        if(area.Observations==0 || data.Last.Length!=area.Width*area.Height)
            throw new InvalidDataException("Invalid area.");
        foreach(var tile in data.Tiles)
        {
            if(tile.Pixels.Length!=Size*Size || tile.Support.Length!=Size*Size ||
                tile.Support.Any(n=>n>7) || !area.tiles.TryAdd((tile.X,tile.Y),Copy(tile)))
                throw new InvalidDataException("Invalid map tile.");
            area.SeenPixels+=tile.Support.Count(n=>n>0);
        }
        foreach(var a in area.coverage.Anchors) area.Remember(a.Offset);
        foreach(var pin in data.Pins) area.Mark(pin.Position,pin.Label);
        area.trail.AddRange(data.Trail);
        area.Last=[..data.Last];
        if(data.Collection!=null) area.Items=CollectionBook.Restore(data.Collection,area.Contains);
        return area;
    }
}

/// <summary>Single-owner, read-only capture of a fixed-scale 2D viewport.
/// No simulator inputs, file access or reference map are required.</summary>
public sealed class AutoMapper
{
    public const int Masked=int.MinValue;
    readonly List<MapArea> areas=[];
    readonly ScrollMatcher matcher;
    readonly string scope;
    readonly int cellSize;
    int[]? pending;
    int current=-1;
    PixelPoint? track;
    public int Width { get; }
    public int Height { get; }
    public IReadOnlyList<MapArea> Areas=>areas.AsReadOnly();
    public MapArea? Current=>current<0 ? null : areas[current];
    public MapFrame? Position { get; private set; }
    public bool Collect { get; set; }

    // Keep discoveries across attempts, but never combine pickup credit.
    public void StartRun()
    {
        foreach(var area in areas) area.Items.StartRun();
        Position=null;
        pending=null;
        track=null;
    }

    public AutoMapper(string scope,int width,int height,int cellSize=32)
    {
        if(width<32 || height<32 || (long)width*height>8_000_000)
            throw new ArgumentException("Invalid viewport size.");
        _=new WorldCoverage(scope,"0",width,height,cellSize);
        (this.scope,Width,Height,this.cellSize)=(scope,width,height,cellSize);
        matcher=new(width,height);
    }

    static string Name(int index)=>index.ToString(System.Globalization.CultureInfo.InvariantCulture);
    void Start()
    {
        current=areas.Count;
        areas.Add(new(new(scope,Name(current),Width,Height,cellSize)));
        track=null;
    }

    // Supply packed 0xRRGGBB pixels, using Masked for fixed overlays.
    // A failed match never moves the camera. A new area needs two mutually
    // aligned, moving views after a cut.
    public MapFrame? Capture(int[] pixels,PixelPoint? verifiedPlayer=null,bool newArea=false,
        PickupScan? pickups=null)
    {
        if(pixels.Length!=Width*Height || verifiedPlayer is {} p && ((uint)p.X>=Width || (uint)p.Y>=Height))
            throw new ArgumentException("Invalid scene or player position.");
        if(Collect) pickups?.Validate(Width,Height);
        int first=Array.FindIndex(pixels,c=>c!=Masked);
        if(first<0 || !pixels.Any(c=>c!=Masked && c!=pixels[first]))
        {
            pending=null; Position=null; track=null;
            return null;
        }
        bool recovered=false;
        if(current<0 || newArea) Start();
        var area=areas[current];
        PixelPoint? delta=area.Last.Length==0 ? new(0,0) : matcher.Shift(area.Last,pixels);
        PixelPoint camera=area.Camera;
        if(delta==null)
        {
            track=null;
            // Revisit a known view before treating a discontinuity as a cut.
            foreach(var candidate in areas.AsEnumerable().Reverse())
            {
                foreach(var origin in candidate.Landmarks.TakeLast(48).Reverse())
                {
                    if(matcher.Shift(candidate.Crop(origin),pixels) is not {} d) continue;
                    camera=origin;
                    area=candidate;
                    current=areas.IndexOf(area);
                    delta=d;
                    recovered=true;
                    break;
                }
                if(delta!=null) break;
            }
            if(delta==null)
            {
                if(pending==null || matcher.Shift(pending,pixels) is not {} step || step==new PixelPoint(0,0))
                {
                    pending=(int[])pixels.Clone();
                    return Position=null;
                }
                Start();
                area=areas[current];
                area.Update(pending,new(0,0),null,null);
                camera=area.Camera;
                delta=step;
            }
        }
        pending=null;
        camera=new(checked(camera.X+delta.X),checked(camera.Y+delta.Y));
        if(verifiedPlayer!=null) track=verifiedPlayer;
        else if(area.Last.Length!=0 && !recovered)
            track=Locate(area.Last,pixels,delta);
        PixelPoint? player=track==null ? null : new(camera.X+track.X,camera.Y+track.Y);
        if(Collect)
        {
            bool continuous=!recovered && Position?.Area==current;
            var scan=pickups??PickupScan.Discover(pixels,continuous ? area.Last : [],Width,delta);
            area.Items.Observe(camera,pixels,Width,scan,continuous);
        }
        else area.Items.Interrupt();
        area.Update(pixels,camera,player,verifiedPlayer);
        return Position=new(current,camera,player,recovered);
    }

    // Motion remaining after subtracting camera translation is a possible
    // actor. Prefer compact moving detail near the previous track. Never
    // credit an estimated position as a confirmed visit.
    PixelPoint? Locate(int[] prior,int[] now,PixelPoint shift)
    {
        int size=Math.Max(8,Math.Min(Width,Height)/8);
        var focus=track??new(Width/2,Height/2);
        bool moving=shift.X!=0 || shift.Y!=0;
        double best=.04;
        PixelPoint? actor=null;
        for(int y=0;y<Height;y+=size/2)
        for(int x=0;x<Width;x+=size/2)
        {
            int count=0,sx=0,sy=0;
            for(int v=y;v<Math.Min(y+size,Height-1);v+=2)
            for(int u=x;u<Math.Min(x+size,Width-1);u+=2)
            {
                int a=u+shift.X,b=v+shift.Y,i=v*Width+u;
                if((uint)a>=Width || (uint)b>=Height || now[i]==Masked || prior[b*Width+a]==Masked ||
                    now[i]==prior[b*Width+a] ||
                    now[i]==now[i+1] && now[i]==now[i+Width]) continue;
                count++;sx+=u;sy+=v;
            }
            if(count<5) continue;
            double distance=Math.Abs(sx/count-focus.X)/(double)Width+Math.Abs(sy/count-focus.Y)/(double)Height;
            double central=Math.Abs(sx/count/(double)Width-.5)+Math.Abs(sy/count/(double)Height-.5);
            if(!moving && (track==null ? central>.22 : distance>.18)) continue;
            double score=4.0*count/(size*size)/(1+distance*5+central*(moving ? 6 : 1));
            if(score>best) { best=score;actor=new(sx/count,sy/count); }
        }
        return actor;
    }

    public AutoMapArchive Save()=>new(1,scope,current,areas.Select(a=>a.Save()).ToArray(),Collect);
    public static AutoMapper Restore(string scope,AutoMapArchive data)
    {
        if(data is not {Version:1,Areas.Length:>0} || data.Scope!=scope || (uint)data.Current>=data.Areas.Length)
            throw new InvalidDataException("Invalid atlas or scope.");
        var first=data.Areas[0].Coverage;
        var mapper=new AutoMapper(scope,first.Width,first.Height,first.CellSize);
        foreach(var area in data.Areas)
        {
            var c=area.Coverage;
            if(c.Width!=mapper.Width || c.Height!=mapper.Height || c.CellSize!=mapper.cellSize)
                throw new InvalidDataException("Mismatched viewport.");
            mapper.areas.Add(MapArea.Restore(scope,Name(mapper.areas.Count),area));
        }
        mapper.current=data.Current;
        mapper.Collect=data.Collect;
        return mapper;
    }
}
