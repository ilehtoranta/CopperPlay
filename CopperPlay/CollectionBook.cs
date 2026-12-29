namespace CopperPlay;

public enum PickupState { Unidentified, Discovered, Collected, Missed, Unreachable, Ignored }
public enum PickupProof { None, Manual, Counter }

public sealed record PickupSite(PixelPoint Position,string Shape,string? Kind,PickupState State,
    int Sightings,int Attempts,PickupProof Proof);
public sealed record CollectionArchive(PickupSite[] Sites,Dictionary<string,string> Labels);

// Positions in a scan are viewport-local. A signal is a measured, positive
// change for one item family near a known contact, never a generic score.
public sealed record PickupView(PixelPoint Center,string Shape,string? Kind=null);
public sealed record PickupSignal(string Kind,int Count,PixelPoint Contact,int Radius);
public sealed record PickupScan(PickupView[] Views,PickupSignal? Signal=null)
{
    internal void Validate(int width,int height)
    {
        bool Inside(PixelPoint p)=>p!=null && (uint)p.X<width && (uint)p.Y<height;
        if(Views==null || Views.Any(v=>v==null || !Inside(v.Center) || !CollectionBook.Text(v.Shape) ||
            v.Kind!=null && !CollectionBook.Text(v.Kind)) ||
            Signal is {} s && (!Inside(s.Contact) || s.Count<1 || !CollectionBook.Text(s.Kind) ||
                s.Radius<0 || s.Radius>Math.Max(width,height)))
            throw new ArgumentException("Invalid pickup evidence.");
    }

    // Require a stationary patch in two camera-aligned captures. A host
    // handling animated objects can supply its own typed observations.
    internal static PickupScan Discover(int[] pixels,int[] prior,int width,PixelPoint delta)
    {
        if(prior.Length==0) return new([]);
        int height=pixels.Length/width;
        int left=Math.Max(0,-delta.X),right=Math.Min(width,width-delta.X);
        var aligned=new int[pixels.Length];
        Array.Fill(aligned,AutoMapper.Masked);
        for(int y=Math.Max(0,-delta.Y);y<Math.Min(height,height-delta.Y);y++)
            Array.Copy(prior,(y+delta.Y)*width+left+delta.X,aligned,y*width+left,right-left);
        return new(ObjectDiscovery.Find(pixels,aligned,width)
            .Select(p=>new PickupView(p.Position,p.Shape)).ToArray());
    }
}

/// <summary>One area's persistent catalog and current attempt. Presence
/// alone cannot identify collectibles or prove a successful pickup.</summary>
public sealed class CollectionBook
{
    readonly Dictionary<PixelPoint,PickupSite> sites=[];
    readonly Dictionary<string,string> labels=[];
    readonly Dictionary<PixelPoint,int> recent=[];
    readonly HashSet<PixelPoint> pending=[];
    int expected;
    public IEnumerable<PickupSite> Sites=>sites.Values;
    internal static bool Text(string? s)=>!string.IsNullOrWhiteSpace(s) && s.Length<=100;

    public void Identify(PixelPoint position,string kind,bool sameShape=true)
    {
        if(!Text(kind)) throw new ArgumentException("Expected a short item name.");
        var site=sites[position];
        if(sameShape) labels[site.Shape]=kind;
        foreach(var item in sites.Values.Where(s=>s.Position==position ||
            sameShape && s.Shape==site.Shape && s.Kind==null).ToArray())
        {
            if(item.Kind!=kind || item.State==PickupState.Ignored && item.Position==position)
                sites[item.Position]=item with { Kind=kind,State=PickupState.Discovered,Proof=PickupProof.None };
        }
        Interrupt();
    }

    internal void Add(PixelPoint position,string kind)
    {
        if(!Text(kind)) throw new ArgumentException("Expected a short item name.");
        if(sites.ContainsKey(position)) Identify(position,kind,false);
        else sites.Add(position,new(position,$"manual/{position.X}/{position.Y}",kind,
            PickupState.Discovered,1,0,PickupProof.None));
    }

    public void Mark(PixelPoint position,PickupState state)
    {
        var item=sites[position];
        if(!Enum.IsDefined(state) || state==PickupState.Unidentified ||
            item.Kind==null && state!=PickupState.Ignored)
            throw new ArgumentException("Identify this item before recording progress.");
        sites[position]=item with { State=state,
            Attempts=item.Attempts+(state is PickupState.Missed or PickupState.Unreachable ? 1 : 0),
            Proof=state==PickupState.Collected ? PickupProof.Manual : PickupProof.None };
        pending.Remove(position);
    }

    internal void Interrupt() { recent.Clear();pending.Clear();expected=0; }
    internal void StartRun()
    {
        Interrupt();
        foreach(var s in sites.Values.ToArray())
            if(s.State!=PickupState.Ignored)
                sites[s.Position]=s with { State=s.Kind==null ? PickupState.Unidentified : PickupState.Discovered,
                    Attempts=0,Proof=PickupProof.None };
    }

    static long Distance(PixelPoint a,PixelPoint b)=>Math.Abs((long)a.X-b.X)+Math.Abs((long)a.Y-b.Y);

    // Replan after each interaction. This is a geometric ordering, not a
    // claim that straight-line travel is possible through the scenery.
    public IEnumerable<PickupSite> Route(PixelPoint from,string? kind=null)
    {
        var todo=sites.Values.Where(s=>(s.State is PickupState.Discovered or PickupState.Missed) &&
            (kind==null || s.Kind==kind)).ToList();
        while(todo.Count>0)
        {
            var next=todo.OrderBy(s=>s.Attempts).ThenBy(s=>Distance(from,s.Position))
                .ThenBy(s=>s.Position.X).ThenBy(s=>s.Position.Y).First();
            yield return next;
            from=next.Position;
            todo.Remove(next);
        }
    }

    internal void Observe(PixelPoint camera,int[] pixels,int width,PickupScan scan,bool continuous)
    {
        if(!continuous) Interrupt();
        PixelPoint World(PixelPoint p)=>new(camera.X+p.X,camera.Y+p.Y);
        bool Visible(PixelPoint p)
        {
            int x=p.X-camera.X,y=p.Y-camera.Y;
            return (uint)x<width && (uint)y<pixels.Length/width && pixels[y*width+x]!=AutoMapper.Masked;
        }
        var seen=new HashSet<PixelPoint>();
        foreach(var view in scan.Views)
        {
            var at=World(view.Center);
            if(!Visible(at)) continue;
            var kind=view.Kind??labels.GetValueOrDefault(view.Shape);
            if(!sites.TryGetValue(at,out var site))
            {
                site=sites.Values.Where(s=>s.Shape==view.Shape && Distance(s.Position,at)<=3)
                    .MinBy(s=>Distance(s.Position,at));
                site??=new(at,view.Shape,kind,kind==null ? PickupState.Unidentified : PickupState.Discovered,
                    0,0,PickupProof.None);
            }
            if(!seen.Add(site.Position)) continue;
            if(site.State==PickupState.Unidentified && kind!=null)
                site=site with { Kind=kind,State=PickupState.Discovered };
            sites[site.Position]=site with { Sightings=site.Sightings+1 };
        }

        // Resolve an entire signal together. Ignore temporarily missing
        // sprites that reappear, and reject partial or obscured groups.
        if(expected>0 && pending.All(Visible))
        {
            pending.ExceptWith(seen);
            if(pending.Count==expected)
                foreach(var p in pending)
                    sites[p]=sites[p] with { State=PickupState.Collected,Proof=PickupProof.Counter };
        }
        pending.Clear();
        expected=0;
        foreach(var p in recent.Keys.ToArray())
            if(!Visible(p) || ++recent[p]>3) recent.Remove(p);
        if(continuous && scan.Signal is {} signal)
        {
            var contact=World(signal.Contact);
            var missing=recent.Keys.Where(p=>!seen.Contains(p) && sites[p].Kind==signal.Kind &&
                sites[p].State is PickupState.Discovered or PickupState.Missed &&
                Math.Abs((long)p.X-contact.X)<=signal.Radius && Math.Abs((long)p.Y-contact.Y)<=signal.Radius).ToArray();
            if(missing.Length>=signal.Count)
            {
                pending.UnionWith(missing);
                expected=signal.Count;
            }
        }
        foreach(var p in seen) recent[p]=0;
    }

    internal CollectionArchive? Save()=>sites.Count==0 ? null : new([..sites.Values],new(labels));
    internal static CollectionBook Restore(CollectionArchive data,Func<PixelPoint,bool> visible)
    {
        var book=new CollectionBook();
        foreach(var (shape,kind) in data.Labels??throw new InvalidDataException("Missing labels."))
        {
            if(!Text(shape) || !Text(kind)) throw new InvalidDataException("Invalid item label.");
            book.labels.Add(shape,kind);
        }
        foreach(var site in data.Sites??throw new InvalidDataException("Missing items."))
        {
            if(site?.Position==null || !visible(site.Position) || !Text(site.Shape) || site.Sightings<1 ||
                site.Attempts<0 || !Enum.IsDefined(site.State) || !Enum.IsDefined(site.Proof) ||
                (site.State==PickupState.Collected)!=(site.Proof!=PickupProof.None) ||
                (site.Kind==null ? site.State is not (PickupState.Unidentified or PickupState.Ignored) :
                    !Text(site.Kind) || site.State==PickupState.Unidentified) ||
                !book.sites.TryAdd(site.Position,site))
                throw new InvalidDataException("Invalid collection site.");
        }
        return book;
    }
}
