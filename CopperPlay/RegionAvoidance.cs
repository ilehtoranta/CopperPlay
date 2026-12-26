namespace CopperPlay;

// All pixels of the specified colour are treated as a region. This is
// evidence about visible boundaries only. No identity, role or causal
// effect is assigned to a changing piece of the surrounding scene.
public sealed record RegionAvoidance(int SubjectId,int[] Members,int Color,int ContactPath,
    int FromField,int ContactField,int SharedEdges,int ReorderedPath,int ThroughField,int MinimumClearance);

public static partial class ObjectAttribution
{
    static RegionAvoidance[] RegionChecks(AttributionTrial trial,PlaceEffect effect,int start,ContactBody[] bodies)
    {
        var times=trial.Times;
        var paths=trial.Paths;
        if(start==0 || start+3>=times.Length || paths.Any(path=>path[start-1].ClearanceDetections==null) ||
           !(Journey.Error(paths[0][^1].Scene,paths[1][^1].Scene)<=.065))
            return [];
        var plans=ComparisonPlans(effect,times[^1],trial.ShortComparison!=null);
        List<RegionAvoidance> verified=[];
        foreach(var body in bodies)
        {
            if(body.Start!=start) continue;
            var traces=paths.Select(p=>RegionTrace(p,start,body)).ToArray();
            if(traces.Any(t=>t==null)) continue;
            for(int hit=0;hit<2;hit++)
            {
                var contact=traces[hit]!;
                foreach(var (color,anchor) in contact[0])
                {
                    if(anchor.Distance<3 || anchor.Edges!=0) continue;
                    int k=Array.FindIndex(contact,f=>!f.TryGetValue(color,out var r) || r.Edges!=0);
                    if(k<3 || k+1>=contact.Length ||
                       !contact[k].TryGetValue(color,out var touch) || touch.Edges<3 ||
                       !contact[k+1].TryGetValue(color,out var next) || next.Edges<3) continue;
                    int peak=anchor.Distance,closing=0;
                    for(int i=1;i<k;i++)
                    {
                        int distance=contact[i][color].Distance;
                        if(distance<contact[i-1][color].Distance) closing++;
                        peak=Math.Max(peak,distance);
                    }
                    if(closing<2 || peak<6 || contact[k-1][color].Distance>2) continue;
                    int field=times[start-1+k];
                    var clear=traces[1-hit]!;
                    bool Clear(Dictionary<int,RegionDistance>[] trace)=>trace.All(frame=>
                        frame.TryGetValue(color,out var r) && r.Distance>=3 && r.Edges==0);
                    if(!Clear(clear) || clear[0][color]!=anchor) continue;
                    for(int repeat=2;repeat<4;repeat++)
                    {
                        var other=traces[repeat]!;
                        if(!Clear(other) || other[0][color]!=anchor ||
                           !(Journey.Error(paths[1-hit][^1].Scene,paths[repeat][^1].Scene)<=.065)) continue;
                        int prefix=CommonFields(plans[1-hit],plans[repeat]);
                        int sameHit=CommonFields(plans[hit],plans[repeat]);
                        if(Math.Max(prefix,sameHit)>=field) continue;
                        int changes=0,previous=int.MinValue;
                        bool valid=true;
                        for(int i=1;i<k;i++)
                        {
                            int frame=start-1+i,t=times[frame];
                            var observed=other[i][color];
                            bool SameSample(int arm)
                            {
                                var a=paths[arm][frame];var b=paths[repeat][frame];
                                return a.Pace==b.Pace && a.Objects.SequenceEqual(b.Objects) &&
                                    a.Scene.SequenceEqual(b.Scene);
                            }
                            if(t<=prefix && (observed!=clear[i][color] || !SameSample(1-hit)) ||
                               t<=sameHit && (observed!=contact[i][color] || !SameSample(hit)))
                            {valid=false;break;}
                            int delta=observed.Distance-clear[i][color].Distance;
                            if(t>prefix && Math.Abs(delta)>=2 && delta!=previous) changes++;
                            previous=delta;
                        }
                        if(!valid || changes<2) continue;
                        int minimum=Math.Min(clear.Min(f=>f[color].Distance),other.Min(f=>f[color].Distance));
                        verified.Add(new(body.Root.Id,body.Members.Select(o=>o.Id).ToArray(),color,hit,
                            times[start-1],field,touch.Edges,repeat,times[^1],minimum));
                        break;
                    }
                }
            }
        }
        return verified.ToArray();
    }

    // Match raw measurements back to every member of an established body.
    // Missing colour samples, group changes and truncated captures abstain.
    static Dictionary<int,RegionDistance>[]? RegionTrace(EncounterSample[] path,int start,ContactBody body)
    {
        var trace=new Dictionary<int,RegionDistance>[path.Length-start+1];
        var previous=body.Members;
        for(int i=start-1;i<path.Length;i++)
        {
            if(path[i].ClearanceDetections is not {} raw || body.Read(path[i]) is not {} members) return null;
            var frame=new Dictionary<int,RegionDistance>();
            for(int j=0;j<members.Length;j++)
            {
                var part=members[j];
                var anchor=body.Members[j];
                if(part.Color!=anchor.Color || Gap(previous[j],part)>1 ||
                   (double)part.Width/anchor.Width is <.7 or >1.4 ||
                   (double)part.Height/anchor.Height is <.7 or >1.4 ||
                   (double)part.Area/anchor.Area is <.5 or >2) return null;
                var matches=raw.Where(o=>SamePart(o,part) && !o.Detached).Take(2).ToArray();
                if(matches.Length!=1 || matches[0].Regions is not {} measurements) return null;
                foreach(var sample in measurements)
                {
                    if(body.Members.Any(m=>m.Color==sample.Color)) continue;
                    if(frame.TryGetValue(sample.Color,out var prior))
                        frame[sample.Color]=new(sample.Color,Math.Min(prior.Distance,sample.Distance),
                            prior.Edges+sample.Edges);
                    else frame[sample.Color]=sample;
                }
            }
            trace[i-start+1]=frame;
            previous=members;
        }
        return trace;
    }
}
