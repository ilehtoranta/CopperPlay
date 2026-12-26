namespace CopperPlay;

// Ordinary detections and optional recovery-only measurements are each
// ordered by component area, before any track assignment.
// A capture contains two single holds, two short orders and optionally two
// long orders, followed by four paths per targeted round when present.
// Contact probes follow all rounds. Their bypass arms reuse earlier paths.
// Each path restarts from the same observation at the fork.
public sealed record DetectionReplay(VisualMemory View,int Interval,ObjectTrack[][][] Detections)
{
    public AttributionTrial Reobserve(AttributionTrial trial)
    {
        bool extended=trial.ShortComparison!=null;
        int offset=extended ? 6 : 4;
        var rounds=trial.FollowUp?.Refinements??[];
        var probes=trial.FollowUp?.Probes??[];
        int probeOffset=offset+(trial.FollowUp==null ? 0 : 4*(1+rounds.Length));
        var isolation=trial.FollowUp?.Isolation??[];
        int bypassOffset=probeOffset+probes.Length+isolation.Length;
        if(trial.Bypasses.Length>ObjectAttribution.MaxBypassAttempts ||
           isolation.Length>ObjectAttribution.MaxIsolationProbes ||
           probes.Length>ObjectAttribution.MaxContactProbes ||
           rounds.Length>ObjectAttribution.MaxRefinements || rounds.Any(r=>r.Paths.Length!=4) ||
           Detections.Length!=bypassOffset+trial.Bypasses.Length ||
           trial.FollowUp is {Paths.Length:not 4} || trial.Paths.Length!=4 ||
           !View.Objects.SequenceEqual(trial.Origin))
            throw new InvalidDataException("Mismatched detection capture.");
        EncounterSample[] Trace(int index,EncounterSample[] source)
        {
            var frames=Detections[index];
            if(frames.Length!=source.Length || frames.Length!=trial.Times.Length)
                throw new InvalidDataException("Mismatched detection deadlines.");
            var samples=new EncounterSample[frames.Length];
            var view=View;
            int previous=Interval,elapsed=0;
            for(int i=0;i<frames.Length;i++)
            {
                int duration=trial.Times[i]-elapsed;
                var parts=frames[i];
                int ordinary=Array.FindIndex(parts,o=>o.RecoveryOnly);
                if(ordinary<0) ordinary=parts.Length;
                if(duration<=0 || ordinary>192 || parts.Length-ordinary>64 ||
                    parts.Count(o=>o.Detached)>16 || parts.Count(o=>o.RecoveryOnly && !o.Detached)>48 ||
                    parts.Any(o=>o.Detached && !o.RecoveryOnly) ||
                    parts.Skip(ordinary).Any(o=>!o.RecoveryOnly) || parts.Any(o=>o.Id!=0 || o.Missing!=0 ||
                    o.Samples!=1 || o.Width<=0 || o.Height<=0 || o.Area<=0 ||
                    o.Regions is {} regions && (o.RecoveryOnly || regions.Length>64 ||
                        regions.DistinctBy(r=>r.Color).Count()!=regions.Length ||
                        regions.Any(r=>r.Color==o.Color || r.Distance is <1 or >RegionDistance.Radius ||
                            r.Edges<0 || r.Edges>4L*o.Area || r.Edges>0 && r.Distance!=1))))
                    throw new InvalidDataException("Invalid detection.");
                view=view.AtInterval(previous,duration).AssociateFrame([],parts.Select(o=>o.WithoutRegions()).ToList(),default);
                previous=duration;
                elapsed=trial.Times[i];
                samples[i]=source[i] with {Objects=view.Objects,Additional=view.MeasuredReserve(),Groups=view.Groups};
            }
            TrackContinuity.Extend(samples,frames,trial.Times);
            return samples;
        }
        int order=extended ? 4 : 2;
        return trial with
        {
            OriginGroups=View.Groups,
            Bypasses=trial.Bypasses.Select((p,i)=>p with {Path=Trace(bypassOffset+i,p.Path)}).ToArray(),
            FollowUp=trial.FollowUp is {} follow ? follow with
            {
                Isolation=isolation.Select((p,i)=>p with {Path=Trace(probeOffset+probes.Length+i,p.Path)}).ToArray(),
                Probes=probes.Select((p,i)=>p with {Path=Trace(probeOffset+i,p.Path)}).ToArray(),
                Paths=follow.Paths.Select((path,i)=>Trace(offset+i,path)).ToArray(),
                Refinements=rounds.Select((r,j)=>r with
                {Paths=r.Paths.Select((path,i)=>Trace(offset+4*(j+1)+i,path)).ToArray()}).ToArray()
            } : null,
            Paths=[Trace(0,trial.Paths[0]),Trace(1,trial.Paths[1]),
                   Trace(order,trial.Paths[2]),Trace(order+1,trial.Paths[3])],
            ShortComparison=trial.ShortComparison is {} pair ? [Trace(2,pair[0]),Trace(3,pair[1])] : null
        };
    }
}
