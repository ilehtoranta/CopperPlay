using System.IO.Compression;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using CopperPlay;
using CopperScreen;

if(args.Length!=4 || args[0] is not ("race" or "rail" or "city"))
    throw new ArgumentException("Expected race|rail|city, Kickstart 1.3, disk zip, start checkpoint or campaign directory or -.");

using var zip=ZipFile.OpenRead(args[2]);
var entry=zip.Entries.Single();
string disk=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+Path.GetExtension(entry.Name));
CopperScreenLightweightSession Open()
{
    try
    {
        entry.ExtractToFile(disk);
        var options=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",Path.GetFullPath(args[1]),disk],AppContext.BaseDirectory);
        if(options.Error!=null) throw new InvalidDataException(options.Error);
        return new(options);
    }
    finally { File.Delete(disk); }
}
using var host=Open();
var machine=host.Machine;
var (left,top,width,height)=args[0] switch
{
    "race" => (258,90,640,154),
    "rail" => (290,68,576,144),
    _ => (262,32,632,142)
};
int[] Scene(LightweightA500Machine m)
{
    if(m.FramebufferWidth!=908 || m.FramebufferHeight!=313)
        throw new InvalidDataException("Expected the original A500 video mode.");
    var pixels=new int[width*height];
    for(int y=0;y<height;y++)
        m.Framebuffer.Span.Slice((top+y)*m.FramebufferWidth+left,width).CopyTo(pixels.AsSpan(y*width));
    return pixels;
}
static void Tick(LightweightA500Machine m)
{
    m.ExecuteFrame();
    if(m.UnsupportedActiveFeature!=null) throw new InvalidDataException("Unsupported active feature.");
}

// No title, control names, expected mode, score or player coordinates enter
// the classifier. One observation per exact origin per sampling horizon.
Dictionary<int,AdaptiveExploration> policies=[];
Dictionary<(int Id,int Fields),ExplorationMode> selections=[];
void Probe(byte[] state,int id,byte stick,byte button=0,short x=0,short y=0)
{
    using var idle=machine.CreateStateCandidate(new MemoryStream(state,false));
    using var input=machine.CreateStateCandidate(new MemoryStream(state,false));
    string origin=GameMemoryScope.Fingerprint("origin",state);
    int[] before=Scene(idle);
    if(!Scene(input).SequenceEqual(before)) throw new InvalidDataException("Origin mismatch.");
    idle.SubmitInput(default);
    input.SubmitInput(new(0,stick,button,x,y,0));
    for(int f=1;f<=32;f++)
    {
        Tick(idle);
        Tick(input);
        if(f is not (8 or 32)) continue;
        if(!policies.TryGetValue(f,out var policy))
            policies[f]=policy=new(GameMemoryScope.Fingerprint($"paired/{f}/{width}/{height}",state),width,height);
        var mode=policy.Observe(policy.Scope,before,new(origin,f,Scene(idle)),new(origin,f,Scene(input)));
        selections.Add((id,f),mode);
        Console.WriteLine($"{id,5}  {f,2} fields  {policy.Save().Votes.Last().Mode,-10}  selected {mode}");
    }
}
void Capture(LightweightA500Machine m,int id,byte stick,byte button=0,short x=0,short y=0)
{
    using var snapshot=new MemoryStream();
    m.SaveState(snapshot);
    Probe(snapshot.ToArray(),id,stick,button,x,y);
}
switch(args[0])
{
    case "race":
        var start=GameLongplayCheckpoint.Read(args[3]);
        using(var m=machine.CreateStateCandidate(new MemoryStream(start.Origin,false)))
        for(int f=0;f<=800;f++)
        {
            if(f>=300 && f%100==0) Capture(m,f,(byte)(f%200==0 ? 20 : 24));
            m.SubmitInput(new(0,16,0,0,0,0));
            Tick(m);
        }
        break;
    case "rail":
        // CopperScreen's bounded disk-one gameplay input sequence.
        for(int f=0;f<=8400;f++)
        {
            if(f is 6000 or 8000) machine.SubmitInput(new(0,16,1,0,0,0));
            if(f is 6020 or 8020) machine.SubmitInput(default);
            if(f is 7800 or 8100 or 8400) Capture(machine,f,0,1,(short)(f==8100 ? 22 : -18),8);
            Tick(machine);
        }
        break;
    case "city":
        foreach(int id in Enumerable.Range(13926,22))
        {
            var cp=GameLongplayCheckpoint.Read(Path.Combine(args[3],"nodes",$"{id/1000:D4}",$"{id:D7}.game-longplay"));
            Probe(cp.Origin,id,8);
        }
        break;
}
foreach(var policy in policies.Values)
{
    var data=JsonSerializer.Deserialize<ExplorationArchive>(JsonSerializer.Serialize(policy.Save()))!;
    if(AdaptiveExploration.Restore(policy.Scope,data).Mode!=policy.Mode)
        throw new InvalidDataException("Selection changed after restore.");
}
// Check both acquisition and loss of evidence. A city checkpoint taken
// while the camera coasts may produce no extra displacement under input.
bool passed=args[0] switch
{
    "race"=>selections.All(s=>s.Value==(s.Key.Fields==32 && s.Key.Id>=500
        ? ExplorationMode.Course : ExplorationMode.Fallback)),
    "rail"=>selections.All(s=>s.Value==(s.Key.Id==8400
        ? ExplorationMode.Encounter : ExplorationMode.Fallback)),
    _=>selections.All(s=>s.Value is ExplorationMode.Spatial or ExplorationMode.Fallback) &&
        Enumerable.Range(13929,16).All(id=>selections[(id,32)]==ExplorationMode.Spatial) &&
        selections[(13947,32)]==ExplorationMode.Fallback
};
return passed ? 0 : 1;
