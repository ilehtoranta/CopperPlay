namespace CopperPlay;

// A group must be established before the intervention can affect a path.
// Local IDs for arrivals after that point are not interchangeable.
internal sealed record ContactBody(ObjectTrack Root,int Start,ObjectTrack[] Members)
{
    internal static ContactBody[] Bind(AttributionTrial trial,AttributionTracks tracks,int start)
    {
        var anchors=start==0 ? trial.OriginGroups : trial.Paths[0][start-1].Groups;
        var bound=tracks.Bindings.Where(b=>b.Start==start).ToDictionary(b=>b.Track.Id);
        List<ContactBody> result=[];
        HashSet<int> assigned=[];
        foreach(var g in anchors)
        {
            if(g.SplitFrom!=null || g.Missing!=0 || g.Samples<1 || g.Parts.Length is <2 or >6 ||
                !g.Parts.Any(p=>p.Id==g.Id) || g.Parts.DistinctBy(p=>p.Id).Count()!=g.Parts.Length ||
                g.Parts.Any(p=>!bound.TryGetValue(p.Id,out var b) || b.Track!=p ||
                    anchors.Count(other=>other.Parts.Any(t=>t.Id==p.Id))!=1)) continue;
            if(start>0 && trial.Paths.Skip(1).Any(path=>!path[start-1].Groups.Any(other=>
                other.Id==g.Id && other.Missing==0 && other.SplitFrom==null &&
                other.Samples==g.Samples && other.Parts.SequenceEqual(g.Parts)))) continue;
            result.Add(new(bound[g.Id].Track,start,g.Parts));
            foreach(var p in g.Parts) assigned.Add(p.Id);
        }
        foreach(var b in tracks.Bindings)
            if(!assigned.Contains(b.Track.Id)) result.Add(new(b.Track,b.Start,[b.Track]));
        return result.ToArray();
    }

    // Even an incomplete object can disprove a clear gap. These measurements
    // are a veto only and never establish contact or safe avoidance.
    internal ObjectTrack[] Visible(EncounterSample frame)=>frame.Objects.Concat(frame.Additional)
        .Where(o=>Members.Any(m=>o.Continues(m))).ToArray();

    // Resolve the original IDs in anchor order even if the group detector
    // has stopped reporting them together. Never substitute new neighbours.
    internal ObjectTrack[]? Measurements(EncounterSample frame,bool initial=false)
    {
        var parts=new ObjectTrack[Members.Length];
        for(int i=0;i<Members.Length;i++)
        {
            var member=Members[i];
            var part=frame.Objects.FirstOrDefault(o=>o.Continues(member)) ??
                (initial ? null : frame.Additional.FirstOrDefault(o=>o.Continues(member)));
            if(part==null) return null;
            parts[i]=part;
        }
        return parts;
    }

    // For exclusion only, widen a measured component around its own centre
    // to cover every piece of a possible split. An unassigned piece can
    // enlarge the exclusion zone, but cannot stand in for the original ID.
    internal ObjectTrack[]? Clearance(EncounterSample frame)
    {
        var parts=Measurements(frame);
        if(parts==null) return null;
        foreach(var split in frame.Groups)
        {
            if(split.SplitFrom==null) continue;
            int index=Array.FindIndex(parts,p=>p.Id==split.Id);
            if(index<0) continue;
            var measured=parts[index];
            if(split.Missing!=0 || !split.Parts.Contains(measured) ||
               split.Parts.Any(p=>p.Missing!=0)) return null;
            parts[index]=measured with
            {
                Width=split.Parts.Max(p=>p.Width+2*Math.Abs(p.X-measured.X)),
                Height=split.Parts.Max(p=>p.Height+2*Math.Abs(p.Y-measured.Y))
            };
        }
        return parts;
    }

    internal ObjectTrack[]? Read(EncounterSample frame,bool initial=false)
    {
        var parts=Measurements(frame,initial);
        if(parts==null || Members.Length==1) return parts;
        var group=frame.Groups.FirstOrDefault(g=>g.Id==Root.Id);
        return group is {SplitFrom:null,Missing:0} && parts.SequenceEqual(group.Parts) ? parts : null;
    }
}
