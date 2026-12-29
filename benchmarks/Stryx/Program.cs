using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using CopperPlay;
using CopperScreen;

if(args.Length is not (4 or 5) || args.Length==5 && args[4] is not ("--video" or "--map" or "--objects"))
    throw new ArgumentException("Expected campaign directory, Kickstart ROM, disk 2 zip, new output directory and optional --video, --map or --objects.");
string output=Path.GetFullPath(args[3]);
if(Directory.Exists(output)) throw new IOException("Use a fresh output directory.");
Directory.CreateDirectory(output);
string disk=Path.Combine(output,"disk.adf");
using var host=Open();
CopperScreenLightweightSession Open()
{
    using var zip=ZipFile.OpenRead(args[2]);
    var entry=zip.Entries.Single();
    if(entry.Length!=901120) throw new InvalidDataException("Expected an ADF.");
    entry.ExtractToFile(disk);
    try
    {
        var options=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",Path.GetFullPath(args[1]),disk],AppContext.BaseDirectory);
        if(options.Error!=null) throw new InvalidDataException(options.Error);
        return new CopperScreenLightweightSession(options);
    }
    finally { File.Delete(disk); }
}

static string Picture(LightweightA500Machine machine)
{
    using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    Span<int> size=stackalloc int[]{machine.FramebufferWidth,machine.FramebufferHeight};
    hash.AppendData(MemoryMarshal.AsBytes(size));
    hash.AppendData(MemoryMarshal.AsBytes(machine.Framebuffer.Span));
    return Convert.ToHexString(hash.GetHashAndReset());
}

// Only the inventory icons. No player coordinates, memory addresses,
// future action journals or scores are inputs to this classifier.
static int[] Icon(LightweightA500Machine m,int offset=0)
{
    List<int> pixels=[];
    for(int y=253;y<=265;y++)
    for(int x=265;x<=302;x++)
        pixels.Add(m.Framebuffer.Span[y*m.FramebufferHeight/400*m.FramebufferWidth+(x+offset)*m.FramebufferWidth/640]);
    return pixels.ToArray();
}

GameLongplayCheckpoint Snapshot(int id)=>GameLongplayCheckpoint.Read(Path.Combine(args[0],
    "nodes",$"{id/1000:D4}",$"{id:D7}.game-longplay"));

LightweightA500Machine Restore(GameLongplayCheckpoint cp)
{
    var m=host.Machine.CreateStateCandidate(new MemoryStream(cp.Origin,false));
    if(Picture(m)==cp.Journal.OriginPicture) return m;
    m.Dispose();
    throw new InvalidDataException("Restored picture mismatch.");
}

bool Run(int source,int reference,string name,int initial,bool stow=false,bool dome=false)
{
    var start=Snapshot(source);
    using var positive=Restore(Snapshot(reference));
    var icon=Icon(positive);
    using var original=Restore(start);
    if(Icon(original).SequenceEqual(icon)) throw new InvalidDataException("Icon present at start.");
    var scope=GameMemoryScope.Fingerprint($"stryx/selected-icon/v1/{name}/{Picture(positive)}",start.Origin);
    string[] controls=["joystick/right","joystick/left","key/F1","key/F3"];
    var stowedIcon=Icon(dome ? original : positive,-58);
    string[] requires=stow || dome ? ["stowed"] : [];
    var goals=new List<CheckpointGoal>();
    if(stow) goals.Add(new("store",null,["stowed"]));
    goals.Add(new(name,null,[..requires,name]));
    var search=new CheckpointPlanner(scope,controls,new("walkway",dome ? requires : []),start.Journal.OriginPicture,
        goals.ToArray(),10);
    CheckpointMove store=new("store",[],[new(["key/F3"],6,0,0),new([],35,0,0),
        new(["joystick/left"],120,0,0),new([],30,0,0),new([],10,0,0)]);
    CheckpointMove seed=new(name,requires,[new(["joystick/right"],initial,0,0),new(["key/F1"],6,0,0),
        new([],25,0,0),new([],10,0,0)]);
    IEnumerable<CheckpointMove> Menu(CheckpointNode n)
    {
        var choices=CheckpointTiming.Sweep(seed,0,30,dome ? 2 : 3);
        return stow && n.Id==0 ? choices.Append(store) : choices;
    }
    Dictionary<int,GameLongplayCheckpoint> checkpoints=new(){{0,start}};
    int restores=0;
    CheckpointTrace Simulate(int parent,InputSegment[] plan)
    {
        var cp=checkpoints[parent];
        using var machine=Restore(cp);
        restores++;
        string[] hashes=new string[plan.Length];
        CheckpointView? before=null;
        CheckpointView? Observe()
        {
            if((dome || stow) && !Icon(machine,-58).SequenceEqual(stowedIcon)) return null;
            if(Icon(machine).SequenceEqual(icon)) return new("walkway",[..requires,name]);
            return stow && parent==0 ? new("walkway",["stowed"]) : null;
        }
        for(int i=0;i<plan.Length;i++)
        {
            hashes[i]=Execute(machine,plan[i]);
            if(i==plan.Length-2) before=Observe();
        }
        int next=search.Count+1;
        if(stow && parent==0 && before!=null && Observe()!=null && !checkpoints.ContainsKey(next))
        {
            using var end=new CopperScreenGameLongplay(machine,"Store pistol",LongplayLimits.Default);
            string path=Path.Combine(output,"stowed.game-longplay");
            end.Save(path,false);
            checkpoints.Add(next,GameLongplayCheckpoint.Read(path));
        }
        return new(cp.Journal.OriginPicture,hashes,before,Observe());
    }
    EpisodeLimits limits=new(32,5000,32,2);
    while(search.Step(limits,Menu,Simulate)) {}
    var archive=search.Save();
    string json=JsonSerializer.Serialize(archive);
    File.WriteAllText(Path.Combine(output,name+".json"),json);
    var resumed=CheckpointPlanner.Restore(scope,controls,start.Journal.OriginPicture,
        JsonSerializer.Deserialize<CheckpointArchive>(json)!);
    if(resumed.Step(limits,Menu,Simulate) || restores!=search.Simulations)
        throw new InvalidDataException("Unexpected repeat after restore.");
    if(resumed.Solution is not int node)
    {
        Console.WriteLine($"{name} failed after {restores} simulations");
        return false;
    }
    var route=resumed.Route(node);
    int winner=archive.Attempts[node-1].Move.Inputs[0].Fields;
    using var check=Restore(start);
    foreach(var step in route)
        if(Execute(check,step.Input)!=step.Picture) throw new InvalidDataException("Continuous replay diverged.");
    using var preview=new CopperScreenGameLongplay(check,"Verify route",LongplayLimits.Default);
    File.WriteAllBytes(Path.Combine(output,name+".png"),preview.Preview());
    if(dome) VerifyFromCity(source,route);
    Console.WriteLine($"{name} from {source}: initial={initial}, first hit={winner}, trials={resumed.Count}, simulations={restores}, fields={resumed.Fields}");
    return winner!=initial && archive.Attempts[stow ? 1 : 0].Replay==null;
}

static GameLongplayAction Action(InputSegment part)=>new("hold",string.Join("+",part.Held),part.Fields);

static string Execute(LightweightA500Machine machine,InputSegment part)
{
    GameLongplayAction.Apply(machine,Action(part),()=>
    {
        machine.ExecuteFrame();
        if(machine.UnsupportedActiveFeature!=null) throw new InvalidDataException("Unsupported feature.");
    });
    return Picture(machine);
}

// This short branch has a recorded prefix all the way to the city.
// Read the prefix only after search and recheck every picture in one run.
void VerifyFromCity(int id,ColdStep<InputSegment>[] route)
{
    Stack<GameLongplayStep[]> prefix=new();
    while(id!=0)
    {
        using var data=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(args[0],
            "nodes",$"{id/1000:D4}",$"{id:D7}.json")));
        int parent=data.RootElement.GetProperty("Parent").GetInt32();
        if(parent<0 || parent>=id) throw new InvalidDataException("Invalid prefix.");
        prefix.Push(data.RootElement.GetProperty("Steps").Deserialize<GameLongplayStep[]>()!);
        id=parent;
    }
    var city=Snapshot(0);
    var steps=prefix.SelectMany(x=>x).Concat(route.Select(s=>new GameLongplayStep(Action(s.Input),s.Picture))).ToArray();
    var journal=city.Journal with {Goal="Collect dome",Steps=steps,Direct=[],GuideStart=0,VideoStart=0};
    using var game=host.CreateGameLongplay("",null,LongplayLimits.Default,city with {Journal=journal});
    game.RestoreJournal(steps,default);
    GameLongplayCheckpoint.Write(Path.Combine(output,"city-to-dome.game-longplay"),city.Origin,journal,city.Swaps,false);
    if(args.Length==5) Console.WriteLine(game.Export(output,default));
    Console.WriteLine($"Verified city to dome in {steps.Sum(s=>s.Action.Duration)} fields.");
}

if(args.Length==5 && args[4]=="--map")
    return MapBenchmark.Run(args[0],output,Snapshot(0),Restore,Picture);
if(args.Length==5 && args[4]=="--objects")
    return ObjectBenchmark.Run(output,Snapshot,Restore,Picture,Execute,m=>Icon(m));

bool pickup=Run(3291,3292,"red-blue",60);
bool pistol=Run(0,50,"pistol",25);
bool chain=Run(3290,3292,"two-stage",60,true);
bool dome=Run(4437,8893,"dome",12,dome:true);
return pickup && pistol && chain && dome ? 0 : 1;
