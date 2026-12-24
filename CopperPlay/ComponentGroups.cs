namespace CopperPlay;

// Id is the founding component's ID. Parts retain individual observations.
// Missing parts are historical, never measurements of occupied space.
public sealed record ObjectGroup(int Id,ObjectTrack[] Parts,int Samples,int Missing=0)
{
    // Anchor offsets bound cumulative drift even when per-frame slip is small.
    public int[] Offsets {get;init;}=[];
    public ObjectTrack? SplitFrom {get;init;}
}

public sealed record ComponentLink(int A,int B,int Evidence);

internal static class ComponentGroups
{
    static int Left(ObjectTrack a)=>a.X-(a.Width-1)/2;
    static int Top(ObjectTrack a)=>a.Y-(a.Height-1)/2;

    static bool Close(ObjectTrack a,ObjectTrack b)=>
        Math.Abs(a.X-b.X)*2<=a.Width+b.Width+4 &&
        Math.Abs(a.Y-b.Y)*2<=a.Height+b.Height+4;

    static bool Changed(ObjectTrack a,ObjectTrack b)=>a.Color!=b.Color ||
        a.Width!=b.Width || a.Height!=b.Height || Math.Abs(a.Area-b.Area)>b.Area/10;

    public static VisualMemory Update(VisualMemory before,VisualMemory after,
        List<ObjectTrack> detections,CameraMotion camera)
    {
        var prior=before.Objects.Concat(before.Reserve).Where(a=>a.Missing==0).ToDictionary(a=>a.Id);
        var now=after.Objects.Concat(after.Reserve).Where(a=>a.Missing==0).ToDictionary(a=>a.Id);
        List<ObjectGroup> groups=[];
        HashSet<int> used=[];
        void Add(ObjectGroup group)
        {
            groups.Add(group);
            foreach(var part in group.Parts)
                if(part.Id>0) used.Add(part.Id);
            used.Add(group.Id);
        }

        // A split may leave neither child with an ID. Search the raw detections
        // before discarding ambiguous assignments. Reject competing parents.
        var splits=FindSplits(before,prior,now,detections,camera);
        foreach(var split in splits)
        {
            if(splits.Any(other=>other!=split && other.Parts.Intersect(split.Parts).Any())) continue;
            Add(split);
        }

        foreach(var group in before.Groups.Where(g=>g.SplitFrom==null))
        {
            if(group.Parts.Any(p=>used.Contains(p.Id))) continue;
            var parts=group.Parts.Select(p=>now.GetValueOrDefault(p.Id) ??
                (p with {Missing=p.Missing+1})).ToArray();
            var visible=parts.Where(p=>p.Missing==0).ToArray();
            if(visible.Length<parts.Length)
            {
                if(group.Missing<2 && Compatible(visible,prior))
                    Add(group with {Parts=parts,Missing=group.Missing+1});
                continue;
            }
            if(Compatible(visible,prior) && Aligned(group,parts))
                Add(group with {Parts=parts,Samples=group.Samples+1,Missing=0});
        }

        // Evidence is local to a pair. Screen-wide translation and stationary
        // neighbours alone do not distinguish a rigid object from scenery.
        var active=now.Values.Where(o=>prior.ContainsKey(o.Id) && !used.Contains(o.Id))
            .OrderBy(o=>o.Id).ToArray();
        var moving=now.Values.Where(o=>o.Samples>=2).ToLookup(o=>(o.Dx,o.Dy));
        var previous=before.Links.ToDictionary(l=>(l.A,l.B),l=>l.Evidence);
        List<ComponentLink> links=[];
        for(int i=0;i<active.Length;i++)
        for(int j=i+1;j<active.Length;j++)
        {
            var a=active[i];var b=active[j];
            var x=prior[a.Id];var y=prior[b.Id];
            bool animation=Changed(a,x) && Changed(b,y);
            if(!Close(x,y) || !Together(a,b,animation ? 2 : 1)) continue;
            int score=previous.GetValueOrDefault((a.Id,b.Id));
            bool local=(a.Dx!=0 || a.Dy!=0) && a.Dx==b.Dx && a.Dy==b.Dy &&
                moving[(a.Dx,a.Dy)].All(t=>Close(a,t) || Close(b,t));
            if(local || animation) score++;
            if(score>0) links.Add(new(a.Id,b.Id,Math.Min(2,score)));
        }

        // Require complete agreement. A chain A-B-C must not bind A to C.
        var neighbours=new Dictionary<int,HashSet<int>>();
        HashSet<int> Members(int id)
        {
            if(!neighbours.TryGetValue(id,out var set)) neighbours[id]=set=[id];
            return set;
        }
        foreach(var link in links.Where(l=>l.Evidence>=2))
        {
            Members(link.A).Add(link.B);
            Members(link.B).Add(link.A);
        }
        foreach(var a in active)
        {
            if(used.Contains(a.Id) || !neighbours.TryGetValue(a.Id,out var ids) ||
                ids.Count>6 || !ids.All(id=>neighbours[id].SetEquals(ids))) continue;
            var cluster=active.Where(b=>ids.Contains(b.Id)).ToArray();
            Add(new(a.Id,cluster,1){Offsets=Offsets(cluster)});
        }
        return after with {Groups=groups.ToArray(),Links=links.Where(l=>!used.Contains(l.A) &&
            !used.Contains(l.B)).Take(128).ToArray()};
    }

    static int[] Offsets(ObjectTrack[] parts)=>parts.SelectMany(p=>
        new[]{p.X-parts[0].X,p.Y-parts[0].Y}).ToArray();

    static bool Aligned(ObjectGroup group,ObjectTrack[] parts)=>group.Offsets.Length==0 ||
        Offsets(parts).Zip(group.Offsets).All(pair=>Math.Abs(pair.First-pair.Second)<=2);

    static bool Together(ObjectTrack a,ObjectTrack b,int tolerance)=>Close(a,b) &&
        Math.Abs(a.Dx-b.Dx)<=tolerance && Math.Abs(a.Dy-b.Dy)<=tolerance;

    static bool Compatible(ObjectTrack[] parts,Dictionary<int,ObjectTrack> prior)
    {
        bool Animated(ObjectTrack p)=>prior.TryGetValue(p.Id,out var old) && Changed(p,old);
        return parts.All(a=>parts.All(b=>Together(a,b,Animated(a) && Animated(b) ? 2 : 1)));
    }

    static List<ObjectGroup> FindSplits(VisualMemory before,Dictionary<int,ObjectTrack> prior,
        Dictionary<int,ObjectTrack> now,List<ObjectTrack> detections,CameraMotion camera)
    {
        List<ObjectGroup> result=[];
        var previous=before.Groups.Where(g=>g.SplitFrom!=null).ToDictionary(g=>g.Id);
        var occupied=before.Groups.SelectMany(g=>g.Parts.Select(p=>p.Id).Append(g.Id)).ToHashSet();
        var parents=prior.Values.Where(o=>o.Samples>=2 && o.Area>=24 && !occupied.Contains(o.Id))
            .Concat(previous.Values.Select(g=>g.SplitFrom!));
        foreach(var a in parents)
        {
            if(now.TryGetValue(a.Id,out var current) && current.Area>=a.Area*.85) continue;
            int x=a.X+a.Dx+camera.X,y=a.Y+a.Dy+camera.Y;
            bool Near(ObjectTrack b)=>Math.Abs(x-b.X)<=Math.Clamp(a.Width/5,2,8) &&
                Math.Abs(y-b.Y)<=Math.Clamp(a.Height/5,2,8);
            var nearby=detections.Where(b=>b.Color==a.Color &&
                Math.Abs(x-b.X)<=a.Width/2+5 && Math.Abs(y-b.Y)<=a.Height/2+5).ToArray();
            if(nearby.Length is <2 or >10 || nearby.Any(b=>Near(b) && b.Area>=a.Area*.85)) continue;
            previous.TryGetValue(a.Id,out var old);
            ObjectGroup? candidate=null;
            bool ambiguous=false;
            for(int i=0;i<nearby.Length;i++)
            for(int j=i+1;j<nearby.Length;j++)
            {
                var b=nearby[i];var c=nearby[j];
                if(Math.Max(b.Area,c.Area)>=a.Area*.85 ||
                    Math.Abs(b.Area+c.Area-a.Area)>a.Area/4) continue;
                int left=Math.Min(Left(b),Left(c)),top=Math.Min(Top(b),Top(c));
                int w=Math.Max(Left(b)+b.Width,Left(c)+c.Width)-left;
                int h=Math.Max(Top(b)+b.Height,Top(c)+c.Height)-top;
                if(Math.Abs(a.Width-w)>Math.Max(1,a.Width/6) ||
                    Math.Abs(a.Height-h)>Math.Max(1,a.Height/6)) continue;
                int cx=left+(w-1)/2,cy=top+(h-1)/2;
                var union=a with {X=cx,Y=cy,Dx=cx-a.X-camera.X,Dy=cy-a.Y-camera.Y};
                if(!Near(union)) continue;
                // Permit a wider cut only when the two outer ends and
                // both long edges still coincide with the previous outline.
                if(!Close(b,c))
                {
                    bool aligned=b.Height==a.Height && c.Height==a.Height && b.Y==c.Y &&
                        w-b.Width-c.Width<=a.Width/5 ||
                        b.Width==a.Width && c.Width==a.Width && b.X==c.X &&
                        h-b.Height-c.Height<=a.Height/5;
                    if(!aligned || Math.Abs(cx-x)>1 || Math.Abs(cy-y)>1 ||
                        Math.Abs(w-a.Width)>1 || Math.Abs(h-a.Height)>1) continue;
                }
                ObjectTrack Resolve(ObjectTrack part)=>now.Values.FirstOrDefault(o=>Same(o,part))??part;
                ObjectTrack[] parts=[Resolve(b),Resolve(c)];
                if(current!=null && !parts.Contains(current) ||
                    parts.Any(p=>p.Id!=0 && p.Id!=a.Id && p.Samples>1 &&
                        old?.Parts.Any(q=>q.Id==p.Id)!=true)) continue;
                if(candidate!=null) ambiguous=true;
                // Order by position, since area rank can flip between frames.
                if(b.X>c.X || b.X==c.X && b.Y>c.Y) Array.Reverse(parts);
                bool stable=old!=null && Aligned(old,parts);
                candidate=new(a.Id,parts,stable ? old!.Samples+1 : 1)
                    {SplitFrom=union,Offsets=stable ? old!.Offsets : Offsets(parts)};
            }
            if(candidate!=null && !ambiguous) result.Add(candidate);
        }
        return result;
    }

    static bool Same(ObjectTrack a,ObjectTrack b)=>a.Color==b.Color && a.X==b.X &&
        a.Y==b.Y && a.Width==b.Width && a.Height==b.Height && a.Area==b.Area;

    // Use the centre of the observed pieces after two observations
    // confirm a split. The single child may have a misleading displacement.
    public static IEnumerable<ObjectTrack> ForMotion(this VisualMemory view)
    {
        if(!view.Groups.Any(g=>g.SplitFrom!=null && g.Samples>=2)) return view.Objects;
        var splits=view.Groups.Where(g=>g.SplitFrom!=null && g.Samples>=2).ToArray();
        var children=splits.SelectMany(g=>g.Parts.Select(p=>p.Id).Append(g.Id)).ToHashSet();
        return splits.Select(g=>g.SplitFrom!).Concat(view.Objects.Where(o=>!children.Contains(o.Id)));
    }

    // Collapse only confirmed, fully observed groups shared by both branches.
    public static IEnumerable<TrackDelta> DistinctMotion(ObjectGroup[] origin,VisualMemory actual,
        VisualMemory idle,IEnumerable<TrackDelta> motion)
    {
        var deltas=motion.ToDictionary(d=>d.Id);
        foreach(var group in origin.Where(g=>g.Missing==0 && g.SplitFrom==null))
        {
            bool Complete(VisualMemory view)=>view.Groups.Any(g=>g.Id==group.Id && g.Missing==0 &&
                g.SplitFrom==null && g.Parts.Select(p=>p.Id).SequenceEqual(group.Parts.Select(p=>p.Id)));
            if(!Complete(actual) || !Complete(idle) || !deltas.TryGetValue(group.Id,out var first)) continue;
            if(group.Parts.All(p=>deltas.TryGetValue(p.Id,out var d) && d.Dx==first.Dx && d.Dy==first.Dy))
                foreach(var p in group.Parts)
                    if(p.Id!=group.Id) deltas.Remove(p.Id);
        }
        return deltas.Values;
    }
}
