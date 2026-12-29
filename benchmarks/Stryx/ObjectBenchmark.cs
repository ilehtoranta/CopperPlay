using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using CopperPlay;
using CopperScreen;

internal static class ObjectBenchmark
{
    const int Width=632,Height=142;

    public static int Run(string output,Func<int,GameLongplayCheckpoint> snapshot,
        Func<GameLongplayCheckpoint,LightweightA500Machine> restore,Func<LightweightA500Machine,string> picture,
        Func<LightweightA500Machine,InputSegment,string> execute,Func<LightweightA500Machine,int[]> icon)
    {
        string[] controls=["joystick/right","key/F1","joystick/down"];
        string Slot(LightweightA500Machine m)=>ObjectDiscovery.Slot(icon(m),38);
        static int[] Scene(LightweightA500Machine m)=>MapBenchmark.Scene(m);
        int[] Later(LightweightA500Machine m)
        {
            execute(m,new([],8,0,0));
            return Scene(m);
        }
        bool Test(int id,int feet,int initial,int stride,int reference)
        {
            var start=snapshot(id);
            using var source=restore(start);
            var origin=picture(source);
            var scene=Scene(source);
            var slot=Slot(source);
            var scope=GameMemoryScope.Fingerprint("stryx/objects/v1",start.Origin);
            var study=new ObjectStudy(scope,"city",Width,Height,controls,10);
            CheckpointNode root=new(0,origin,new("city",[slot]),0,0);
            var candidates=study.Observe(scope,root,new("city",new(0,0),[]),scene,Later(source));
            // Same-floor candidates in front of the observed player. Neither
            // the target's location nor the result icon drives the search.
            var target=candidates.Where(p=>p.Position.X>feet+12 && Math.Abs(p.Position.Y-108)<=6)
                .MinBy(p=>p.Position.X) ?? throw new InvalidDataException("No candidate ahead.");
            Console.WriteLine($"{id}: {candidates.Length} candidates, selected {target.Position}");
            IEnumerable<ObjectProbe> Menu(ObjectPatch patch)
            {
                if(patch!=target) yield break;
                foreach(string button in new[]{"joystick/down","key/F1"})
                {
                    CheckpointMove seed=new(button,[],[new(["joystick/right"],initial,0,0),
                        new([button],6,0,0),new([],25,0,0),new([],10,0,0)]);
                    foreach(var move in CheckpointTiming.Sweep(seed,0,12,stride))
                        yield return new(move,1);
                }
            }
            int calls=0;
            ObjectTrace Simulate(int node,InputSegment[] plan)
            {
                using var m=restore(start);
                calls++;
                var hashes=plan[..^1].Select(s=>execute(m,s)).ToList();
                var early=Scene(m);
                CheckpointView Read()=>new("city",[Slot(m)]);
                var before=Read();
                hashes.Add(execute(m,plan[^1]));
                return new(new(origin,[..hashes],before,Read()),early,Scene(m));
            }
            EpisodeLimits limits=new(80,10000,21,1);
            while(!study.Suggestions(scope,root).Any() && study.Step(scope,0,scene,limits,Menu,Simulate))
            {
                var t=study.Trials.Last();
                Console.WriteLine($"{t.Probe.Move.Target} after {t.Probe.Move.Inputs[0].Fields}: {t.Effect}");
            }
            var json=JsonSerializer.Serialize(study.Save());
            File.WriteAllText(Path.Combine(output,$"objects-{id}.json"),json);
            var resumed=ObjectStudy.Restore(scope,"city",controls,JsonSerializer.Deserialize<ObjectArchive>(json)!);
            if(calls!=resumed.Simulations || !resumed.Suggestions(scope,root).Any())
                return false;
            var lesson=resumed.Trials.Last();
            var planner=new CheckpointPlanner(scope,controls,root.View,origin,
                [new("recover observed icon",null,lesson.Added)],10);
            if(!planner.Step(limits,n=>resumed.Suggestions(scope,n),(id,plan)=>Simulate(id,plan).Trace) ||
                planner.Solution!=1) return false;
            // Only now compare with the separately recorded pickup.
            using var expected=restore(snapshot(reference));
            Console.WriteLine($"{id}: {resumed.Count} pairs with replay, {resumed.Fields} fields");
            return lesson.Affected==target && lesson.Added.SequenceEqual([Slot(expected)]) &&
                lesson.Removed.SequenceEqual([slot]);
        }
        bool first=Test(3291,228,60,3,3292);
        bool second=Test(4437,348,32,2,8893);
        using var upper=restore(snapshot(14412));
        var patches=ObjectDiscovery.Find(Scene(upper),Later(upper),Width);
        File.WriteAllText(Path.Combine(output,"upper.json"),JsonSerializer.Serialize(patches));
        int index=Array.FindIndex(patches,p=>Math.Abs(p.Position.X-262)<=6 && Math.Abs(p.Position.Y-16)<=5);
        Console.WriteLine($"14412: upper candidate rank {index+1} of {patches.Length}, effect unknown");
        return first && second && index>=0 ? 0 : 1;
    }
}
