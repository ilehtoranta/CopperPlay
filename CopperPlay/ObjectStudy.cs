namespace CopperPlay;

public sealed record ObjectOrigin(int Id,string Picture,string[] Facts,PixelPoint Offset,
    string Raster,ObjectPatch[] Patches);
public sealed record ObjectSite(ObjectPatch World,int Sightings,int Attempts,int Links);
public sealed record ObjectProbe(CheckpointMove Move,int Segment);
public sealed record ObjectTrace(CheckpointTrace Trace,int[] BeforeTail,int[] AfterTail);
public enum ObjectEffect { Uncertain, Unchanged, LocalChange, InventoryChange, Linked }
public sealed record ObjectTrial(int Origin,ObjectPatch Target,ObjectProbe Probe,ObjectEffect Effect,
    ObjectPatch? Affected,string[] Added,string[] Removed);
public sealed record ObjectArchive(int Version,string Scope,string Map,int Width,int Height,int Tail,
    ObjectOrigin[] Origins,ObjectTrial[] Trials);

/// <summary>Optional local experiments with a single omitted input segment.
/// A link is a reproducible association, never authority to accept a goal.</summary>
public sealed class ObjectStudy
{
    readonly Dictionary<int,ObjectOrigin> origins=[];
    readonly List<ObjectTrial> trials=[];
    readonly HashSet<(int,string,string)> tried=[];
    readonly HashSet<string> controls;
    readonly SceneRegistration registration;
    readonly int tail;
    public string Scope { get; }
    public string Map { get; }
    public int Width { get; }
    public int Height { get; }
    public int Count=>trials.Count;
    public int Simulations=>4*Count;
    public int Fields { get; private set; }
    public IEnumerable<ObjectTrial> Trials=>trials.Select(Copy);

    public ObjectStudy(string scope,string map,int width,int height,IEnumerable<string> controls,int tail)
    {
        this.controls=new(controls,StringComparer.Ordinal);
        if(!GameMemoryScope.Valid(scope) || string.IsNullOrWhiteSpace(map) || width<32 || height<32 ||
            (long)width*height>int.MaxValue || tail is <1 or >InputMacro.MaxDuration ||
            this.controls.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Invalid object study.");
        (Scope,Map,Width,Height,this.tail)=(scope,map,width,height,tail);
        registration=new(width,height);
    }

    static bool Valid(string[]? facts)=>facts!=null && !facts.Any(string.IsNullOrWhiteSpace) &&
        facts.Distinct(StringComparer.Ordinal).Count()==facts.Length;
    static ObjectProbe Copy(ObjectProbe p)=>new(p.Move with
        {Requires=[..p.Move.Requires],Inputs=TransitionPlans.Copy(p.Move.Inputs)},p.Segment);
    static ObjectTrial Copy(ObjectTrial t)=>t with {Probe=Copy(t.Probe),Added=[..t.Added],Removed=[..t.Removed]};
    static ObjectPatch World(ObjectOrigin o,ObjectPatch p)=>p with
        {Position=new(checked(o.Offset.X+p.Position.X),checked(o.Offset.Y+p.Position.Y))};

    // Local patches are kept at exact checkpoint IDs. World positions
    // combine sightings across branches without sharing simulator state.
    public IEnumerable<ObjectSite> Sites
    {
        get
        {
            var attempts=trials.ToLookup(t=>World(origins[t.Origin],t.Target));
            var linked=trials.Where(t=>t.Effect==ObjectEffect.Linked)
                .ToLookup(t=>World(origins[t.Origin],t.Affected!));
            return origins.Values.SelectMany(o=>o.Patches.Select(p=>World(o,p)))
                .GroupBy(p=>p).Select(g=>new ObjectSite(g.Key,g.Count(),attempts[g.Key].Count(),linked[g.Key].Count()));
        }
    }

    public ObjectPatch[] Observe(string scope,CheckpointNode node,View view,int[] scene,int[] later)
    {
        if(scope!=Scope || view.Map!=Map || scene.Length!=Width*Height || !Valid(node.View.Facts))
            throw new ArgumentException("Mismatched object observation.");
        var patches=ObjectDiscovery.Find(scene,later,Width);
        Add(new(node.Id,node.Picture,node.View.Facts.Order(StringComparer.Ordinal).ToArray(),
            view.Offset,ObjectDiscovery.Digest(scene,Width),patches));
        return [..patches];
    }

    void Add(ObjectOrigin o)
    {
        if(o==null || o.Id<0 || origins.ContainsKey(o.Id) || string.IsNullOrWhiteSpace(o.Picture) ||
            !GameMemoryScope.Valid(o.Raster) || !Valid(o.Facts) || o.Offset==null ||
            o.Offset.X>int.MaxValue-Width || o.Offset.Y>int.MaxValue-Height ||
            o.Patches is not {Length:<=32} || o.Patches.Distinct().Count()!=o.Patches.Length ||
            o.Patches.Any(p=>p?.Position==null || !GameMemoryScope.Valid(p.Shape) ||
                p.Width<2 || p.Width>Width/4 || p.Height<2 || p.Height>Height/4 ||
                p.Position.X<(p.Width-1)/2 || p.Position.X>=Width-p.Width/2 ||
                p.Position.Y<(p.Height-1)/2 || p.Position.Y>=Height-p.Height/2))
            throw new InvalidDataException("Invalid object origin.");
        origins.Add(o.Id,o with {Patches=[..o.Patches],Facts=[..o.Facts]});
    }

    static InputSegment[] Omit(ObjectProbe p)
    {
        var plan=TransitionPlans.Copy(p.Move.Inputs);
        plan[p.Segment]=new([],plan[p.Segment].Fields,0,0);
        return plan;
    }
    static (int,string,string) Key(int id,ObjectProbe p)=>
        (id,CheckpointPlanner.Key(p.Move.Inputs),CheckpointPlanner.Key(Omit(p)));

    bool Legal(ObjectOrigin o,ObjectProbe p)=>p?.Move!=null && !string.IsNullOrWhiteSpace(p.Move.Target) &&
        Valid(p.Move.Requires) && !p.Move.Requires.Except(o.Facts).Any() &&
        InputMacro.Valid(p.Move.Inputs,controls,InputMacro.MaxSegments,int.MaxValue) &&
        p.Segment>=0 && p.Segment<p.Move.Inputs.Length-1 &&
        p.Move.Inputs[p.Segment] is not {Held.Length:0,X:0,Y:0} &&
        p.Move.Inputs[^1] is {Held.Length:0,X:0,Y:0} && p.Move.Inputs[^1].Fields>=tail;

    // Only the exact source may reuse a complete route. Elsewhere transfer
    // the interaction preference, leaving approach and timing to the host.
    public IEnumerable<CheckpointMove> Suggestions(string scope,CheckpointNode node)
    {
        if(scope!=Scope) throw new ArgumentException("Wrong object scope.");
        if(!origins.TryGetValue(node.Id,out var o)) return [];
        if(o.Picture!=node.Picture || !o.Facts.SequenceEqual(node.View.Facts.Order(StringComparer.Ordinal)))
            throw new InvalidDataException("Stale object checkpoint.");
        return trials.Where(t=>t.Origin==node.Id && t.Effect==ObjectEffect.Linked).Select(t=>Copy(t.Probe).Move);
    }

    static string Trigger(ObjectProbe p)=>CheckpointPlanner.Key([p.Move.Inputs[p.Segment]]);

    public bool Step(string scope,int id,int[] scene,EpisodeLimits limits,
        Func<ObjectPatch,IEnumerable<ObjectProbe>> propose,
        Func<int,InputSegment[],ObjectTrace> simulate,CancellationToken cancel=default)
    {
        cancel.ThrowIfCancellationRequested();
        if(scope!=Scope || !origins.TryGetValue(id,out var o) || scene.Length!=Width*Height ||
            ObjectDiscovery.Digest(scene,Width)!=o.Raster) throw new InvalidDataException("Wrong object source.");
        if(limits.Depth<1 || Count+1>=limits.Nodes || (long)limits.Transitions-Simulations<4 ||
            limits.Fields<=Fields) return false;
        int[] source=[..scene];
        var known=trials.Where(t=>t.Effect==ObjectEffect.Linked && origins[t.Origin].Facts.SequenceEqual(o.Facts))
            .Select(t=>(t.Affected!.Shape,Trigger(t.Probe))).ToHashSet();
        var here=trials.Where(t=>t.Origin==id).ToLookup(t=>(t.Target,Trigger(t.Probe)));
        var option=o.Patches.SelectMany(p=>propose(p).Where(q=>
        {
            cancel.ThrowIfCancellationRequested();
            return Legal(o,q) && q.Move.Inputs.Sum(i=>i.Fields)<=(limits.Fields-Fields)/4 &&
                !tried.Contains(Key(id,q));
        }).Select(q=>(Patch:p,Probe:Copy(q))))
            .OrderBy(t=>here[(t.Patch,Trigger(t.Probe))].Count())
            .ThenByDescending(t=>known.Contains((t.Patch.Shape,Trigger(t.Probe)))).FirstOrDefault();
        if(option.Probe==null) return false;
        var probe=option.Probe;
        Evidence Run(InputSegment[] plan)
        {
            cancel.ThrowIfCancellationRequested();
            var inputs=TransitionPlans.Copy(plan);
            var result=simulate(id,inputs);
            cancel.ThrowIfCancellationRequested();
            if(!TransitionPlans.Unchanged(plan,inputs) || result?.Trace is not {} trace ||
                trace.Origin!=o.Picture || trace.Pictures?.Length!=plan.Length ||
                trace.Pictures.Any(string.IsNullOrWhiteSpace) ||
                result.BeforeTail?.Length!=source.Length || result.AfterTail?.Length!=source.Length)
                throw new InvalidDataException("Invalid object trial.");
            return new([..trace.Pictures],Read(o,source,result.BeforeTail,trace.BeforeTail),
                Read(o,source,result.AfterTail,trace.AfterTail));
        }
        var omitted=Omit(probe);
        var active=Run(probe.Move.Inputs);
        var passive=Run(omitted);
        if(!active.Pictures.Take(probe.Segment).SequenceEqual(passive.Pictures.Take(probe.Segment)) ||
            !active.Matches(Run(probe.Move.Inputs)) || !passive.Matches(Run(omitted)))
            throw new InvalidDataException("Object trial diverged on a common prefix or replay.");
        cancel.ThrowIfCancellationRequested();
        var trial=Compare(o,option.Patch,probe,active,passive);
        Record(trial);
        return true;
    }

    sealed record Reading(string Raster,string? Place,string[]? Facts,string?[] Patches)
    {
        internal bool Matches(Reading r)=>Raster==r.Raster && Place==r.Place &&
            (Facts==null ? r.Facts==null : r.Facts!=null && Facts.SequenceEqual(r.Facts));
    }
    sealed record Evidence(string[] Pictures,Reading Early,Reading Late)
    {
        internal bool Matches(Evidence e)=>Pictures.SequenceEqual(e.Pictures) &&
            Early.Matches(e.Early) && Late.Matches(e.Late);
        internal bool Stable=>Early.Place==Late.Place && Early.Facts!=null && Late.Facts!=null &&
            Early.Facts.SequenceEqual(Late.Facts);
    }

    Reading Read(ObjectOrigin o,int[] source,int[] pixels,CheckpointView? view)
    {
        if(view!=null && (!Valid(view.Facts) || string.IsNullOrWhiteSpace(view.Place)))
            throw new InvalidDataException("Invalid inventory.");
        var shift=registration.Match(source,pixels);
        var patches=o.Patches.Select(p=>shift is {} d ? ObjectDiscovery.Patch(pixels,Width,
            new(p.Position.X+d.X,p.Position.Y+d.Y),p.Width,p.Height) : null).ToArray();
        return new(ObjectDiscovery.Digest(pixels,Width),view?.Place,
            view?.Facts.Order(StringComparer.Ordinal).ToArray(),patches);
    }

    static ObjectTrial Compare(ObjectOrigin o,ObjectPatch target,ObjectProbe probe,Evidence action,Evidence idle)
    {
        if(!action.Stable || !idle.Stable || !o.Facts.SequenceEqual(idle.Late.Facts!))
            return new(o.Id,target,probe,ObjectEffect.Uncertain,null,[],[]);
        var added=action.Late.Facts!.Except(o.Facts).ToArray();
        var removed=o.Facts.Except(action.Late.Facts!).ToArray();
        bool inventory=added.Length+removed.Length>0;
        if(inventory && action.Pictures.TakeLast(2).Intersect(idle.Pictures.TakeLast(2).Append(o.Picture)).Any())
            throw new InvalidDataException("Identical pictures disagree on inventory.");
        var affected=o.Patches.Where((p,i)=>idle.Early.Patches[i]==p.Shape && idle.Late.Patches[i]==p.Shape &&
            action.Early.Patches[i] is {} shape && shape!=p.Shape && action.Late.Patches[i]==shape).ToArray();
        var single=affected.Length==1 ? affected[0] : null;
        int k=Array.IndexOf(o.Patches,target);
        bool unchanged=idle.Early.Patches[k]==target.Shape && idle.Late.Patches[k]==target.Shape &&
            action.Early.Patches[k]==target.Shape && action.Late.Patches[k]==target.Shape;
        var effect=inventory ? single!=target ? ObjectEffect.InventoryChange : ObjectEffect.Linked :
            affected.Length>0 ? ObjectEffect.LocalChange : unchanged ? ObjectEffect.Unchanged : ObjectEffect.Uncertain;
        return new(o.Id,target,probe,effect,single,added,removed);
    }

    void Record(ObjectTrial t)
    {
        if(t==null || !origins.TryGetValue(t.Origin,out var o) || !o.Patches.Contains(t.Target) ||
            !Legal(o,t.Probe) || !Enum.IsDefined(t.Effect) || !Valid(t.Added) || !Valid(t.Removed) ||
            t.Added.Intersect(o.Facts).Any() || t.Removed.Except(o.Facts).Any() ||
            t.Affected!=null && !o.Patches.Contains(t.Affected) ||
            (t.Effect==ObjectEffect.Linked && t.Affected!=t.Target) ||
            (t.Effect is ObjectEffect.InventoryChange or ObjectEffect.Linked)!=(t.Added.Length+t.Removed.Length>0) ||
            !tried.Add(Key(t.Origin,t.Probe))) throw new InvalidDataException("Invalid object trial.");
        Fields=checked(Fields+4*t.Probe.Move.Inputs.Sum(i=>i.Fields));
        trials.Add(Copy(t));
    }

    public ObjectArchive Save()=>new(1,Scope,Map,Width,Height,tail,
        origins.Values.Select(o=>o with {Patches=[..o.Patches],Facts=[..o.Facts]}).ToArray(),[..Trials]);
    public static ObjectStudy Restore(string scope,string map,IEnumerable<string> controls,ObjectArchive archive)
    {
        if(archive is not {Version:1,Origins:not null,Trials:not null} || archive.Scope!=scope || archive.Map!=map)
            throw new InvalidDataException("Object archive mismatch.");
        var result=new ObjectStudy(scope,map,archive.Width,archive.Height,controls,archive.Tail);
        foreach(var o in archive.Origins) result.Add(o);
        foreach(var t in archive.Trials) result.Record(t);
        return result;
    }
}
