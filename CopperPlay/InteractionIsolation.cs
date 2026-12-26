namespace CopperPlay;

public static partial class ObjectAttribution
{
    internal const int MaxIsolationProbes=8;

    // Start from a measured simultaneous encounter. Move small pieces of
    // the bypass input or release ahead of it, preserving the exact field
    // counts. Adjacent identical holds are one schedule for deduplication.
    static IEnumerable<(int Bypass,InputSegment[] Plan)> IsolationPlans(PlaceEffect effect,
        ContactExperiment run,AttributionResult paired)
    {
        if(paired.Cause!=null || paired.ExperimentResult is not {} report ||
           report.Pairs.Length!=run.Probes.Length) yield break;
        if(!report.Pairs.Any(p=>p.Structure?.Relation==ContactRelation.SeparateMotion ||
            p.Structure?.Relation==ContactRelation.SharedObject && p.Unresolved.Length>0)) yield break;
        var plans=run.Plans.Concat(run.Refinements.SelectMany(r=>r.Plans)).ToArray();
        string Key(InputSegment[] plan)=>new(plan.SelectMany(s=>Enumerable.Repeat(
            s.Held.Length==0 ? '-' : DemonstrationPolicy.Same(s,effect.First) ? 'a' : 'b',s.Fields)).ToArray());
        var seen=plans.Concat(run.Probes.Select(p=>p.Plan)).Select(Key).ToHashSet();
        foreach(var group in run.Probes.Select((probe,i)=>(probe,i)).GroupBy(t=>t.probe.Bypass).Take(2))
        {
            var hit=group.Where(t=>report.Pairs[t.i].Approach?.FirstTouchField>0)
                .OrderByDescending(t=>report.Pairs[t.i].Structure!=null)
                .ThenBy(t=>Math.Abs(report.Pairs[t.i].Approach!.FirstTouchField-run.Field))
                .ThenByDescending(t=>Math.Abs(report.Pairs[t.i].Gain??0)).FirstOrDefault();
            if(hit.probe==null) continue;
            var schedule=Key(hit.probe.Plan);
            char alternate=Key(plans[group.Key]).FirstOrDefault(c=>c!=schedule[0] && c!='-');
            int count=0;
            foreach(int shift in new[]{1,2,Math.Max(3,run.Field/4),Math.Max(4,run.Field/2)})
            foreach(char move in new[]{alternate,'-'})
            {
                if(count>=4 || move==default || move==schedule[0]) continue;
                var rest=schedule.ToList();
                for(int n=0;n<shift;n++) if(!rest.Remove(move)) break;
                if(rest.Count+shift!=schedule.Length) continue;
                string key=new string(move,shift)+new string(rest.ToArray());
                if(!seen.Add(key)) continue;
                List<InputSegment> plan=[];
                for(int i=0;i<key.Length;)
                {
                    int end=i+1;
                    while(end<key.Length && key[end]==key[i] && end-i<InputMacro.MaxDuration) end++;
                    var input=key[i]=='a' ? effect.First : key[i]=='b' ? effect.Second : new InputSegment([],1,0,0);
                    plan.Add(input with {Fields=end-i});
                    i=end;
                }
                if(plan.Count>InputMacro.MaxSegments) continue;
                yield return (group.Key,plan.ToArray());
                if(++count==4) break;
            }
        }
    }
}