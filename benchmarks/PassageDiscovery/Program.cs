using System.IO.Compression;
using System.Text.Json;
using CopperPlay;
using CopperScreen;
using CopperMod.Amiga.Lightweight;

if(args.Length!=4)throw new ArgumentException("Expected Kickstart 1.3, Superfrog_35.zip, reference PNG and fresh output directory.");
const int width=332,height=244;
string output=Path.GetFullPath(args[3]);
if(Directory.Exists(output)) throw new IOException("Use a fresh output directory.");
Directory.CreateDirectory(output);
string scope=GameMemoryScope.Fingerprint("superfrog/discovery-v1",File.ReadAllBytes(args[1]));
using var archive=ZipFile.OpenRead(args[1]);
string disk=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".ipf");
CopperScreenLightweightSession Boot()
{
    try
    {
        archive.Entries.Single(e=>e.Name=="SuperFrog_DiskOne.ipf").ExtractToFile(disk);
        var options=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",Path.GetFullPath(args[0]),disk],AppContext.BaseDirectory);
        if(options.Error!=null) throw new InvalidDataException(options.Error);
        return new(options);
    }
    finally { File.Delete(disk); }
}
using var host=Boot();
void Advance(LightweightA500Machine machine,byte input,int fields,Action? field=null)
{
    machine.SubmitInput(new(0,input,0,0,0,0));
    for(int i=0;i<fields;i++)
    {
        machine.ExecuteFrame();
        if(machine.UnsupportedActiveFeature!=null) throw new InvalidDataException("Unsupported active hardware.");
        field?.Invoke();
    }
}
int[] Crop(LightweightA500Machine m)
{
    if(m.FramebufferWidth!=908 || m.FramebufferHeight!=313)
        throw new InvalidDataException("Expected PAL A500 video.");
    var p=new int[width*height];
    for(int y=0;y<height;y++)
    for(int x=0;x<width;x++)
        p[y*width+x]=m.Framebuffer.Span[(54+y)*908+242+x*2]&0xffffff;
    for(int y=208;y<235;y++) Array.Fill(p,AutoMapper.Masked,y*width+290,32);
    return p;
}

byte[] Save(LightweightA500Machine game)
{
    using var stream=new MemoryStream();
    game.SaveState(stream);
    return stream.ToArray();
}
LightweightA500Machine Restore(byte[] state)
{
    using var stream=new MemoryStream(state,false);
    return host.Machine.CreateStateCandidate(stream);
}

// Skip the intro. No gameplay inputs or target positions from the map benchmark.
Advance(host.Machine,0,5000);
using var start=Restore(Save(host.Machine));
foreach(var (control,duration) in new (byte,int)[]{(16,12),(0,200),(16,14),(0,350),(16,10),(0,2400)})
    Advance(start,control,duration);

var frames=new List<Frame>();
var focus=new PixelPoint(width/2,height/2);
var policy=new AdaptiveExploration(scope,width,height);
string[] controls=["left","right","up","down","fire"];
var study=new PassageDiscovery(scope,"woods",width,height,controls);
var checkpoints=new Dictionary<string,byte[]>();
var snapshots=new Dictionary<int,byte[]>();
var sites=new List<PassageSite>();
var sourceFields=new Dictionary<string,int>();
int restarts=0,phase=0;
var nav=new AutoMapper(scope,width,height);
var walker=Restore(Save(start));
try
{
    // Ordinary platform navigation. Repeat a run/jump cycle, and on
    // loss of tracking try the jump earlier from a saved moving view.
    while(frames.Count<=320)
    {
        int f=frames.Count*4;
        var pixels=Crop(walker);
        var position=nav.Capture(pixels);
        // A brief flash or a screenful of sky can lack reliable landmarks.
        // Continue sampling through it, without making a checkpoint there.
        if(position?.Area>0 || position==null && frames.TakeLast(3).All(t=>!t.Placed))
        {
            if(restarts>=3 || snapshots.Count<10)break;
            restarts++;
            int peak=snapshots.Keys.MaxBy(k=>frames[k/4].Camera.X);
            int resume=Math.Max(0,peak-40*restarts);
            Console.WriteLine($"Lost tracking at {f}. Retry at {resume}.");
            walker.Dispose();
            walker=Restore(snapshots[resume]);
            foreach(int k in snapshots.Keys.Where(k=>k>=resume).ToArray())snapshots.Remove(k);
            frames.RemoveRange(resume/4,frames.Count-resume/4);
            nav=new(scope,width,height);
            foreach(var frame in frames)nav.Capture(frame.Pixels);
            phase=44-resume;
            continue;
        }
        byte move=(f+phase)%80<44?(byte)8:(byte)9;
        frames.Add(new(f,pixels,position?.Camera??frames[^1].Camera,move,position!=null));
        if(f%8==0 && position!=null)snapshots.Add(f,Save(walker));
        Advance(walker,move,4);
    }
}
finally {walker.Dispose();}
Console.WriteLine($"Navigation retained {frames.Count} samples across {restarts} retries.");
foreach(var (f,state) in snapshots.OrderBy(p=>p.Key))
{
    var frame=frames[f/4];
    var origin=GameMemoryScope.Fingerprint("snapshot",state);
    if(policy.Mode!=ExplorationMode.Spatial && f<=160)
    {
        int[] After(byte control)
        {
            using var branch=Restore(state);
            Advance(branch,control,8);
            return Crop(branch);
        }
        policy.Observe(scope,frame.Pixels,new(origin,8,After(0)),new(origin,8,After(4)));
    }
    if(f<8 || !frames[f/4-2].Placed)continue;
    var c=frame.Camera;
    var prior=frames[f/4-2].Camera;
    var hints=study.Scan(policy.Mode,origin,c,frame.Pixels,focus,new(c.X-prior.X,c.Y-prior.Y));
    if(hints.Length==0)continue;
    checkpoints[origin]=state;
    sourceFields[origin]=f;
    sites.AddRange(hints);
    Console.WriteLine($"Field {f}  {hints[0].Clue}  {hints[0].Score:F3}");
}
Console.WriteLine($"Mode {policy.Mode}. Found {sites.Count} clues.");

var accepted=new List<(PassageTrial Trial,PassageTrace Trace)>();
PassageTrace? last=null,neutralTrace=null;
var evidence=new List<object>();
string Picture(PassageSample s)
{
    using var bitmap=MapFiles.Bitmap(new(0,0,width,height,
        s.Pixels.Select(p=>p==AutoMapper.Masked ? 0 : p|unchecked((int)0xff000000)).ToArray()));
    using var stream=new MemoryStream();
    bitmap.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
    return Convert.ToBase64String(stream.ToArray());
}
PassageTrace Simulate(string origin,InputSegment[] inputs)
{
    using var machine=Restore(checkpoints[origin]);
    int elapsed=0;
    var samples=new List<PassageSample>();
    void Sample()=>samples.Add(new(elapsed,Crop(machine),focus));
    Sample();
    foreach(var segment in inputs)
    {
        byte stick=0;
        foreach(var key in segment.Held)
            stick|=(byte)(key switch {"left"=>4,"right"=>8,"up"=>1,"down"=>2,"fire"=>16,_=>throw new ArgumentException()});
        Advance(machine,stick,segment.Fields,()=>{if(++elapsed%4==0)Sample();});
    }
    if(samples[^1].Field!=elapsed)Sample();
    bool visible=samples.All(s=>s.Pixels.Any(p=>p!=AutoMapper.Masked && p!=s.Pixels[0]));
    last=new(origin,visible,[..samples]);
    if(inputs.All(i=>i.Held.Length==0))neutralTrace=last;
    return last;
}
IEnumerable<InputSegment[]> Menu(PassageSite site)=>
    PassageDiscovery.PlatformMoves(site,"left","right","up",112,16,72,"down","fire");

// A bounded, dedicated research budget. A regular host can allocate
// study.Share(mode) of its own search budget instead.
const int budget=3200;
while(true)
{
    var probe=study.Rank(policy.Mode,sites,Menu)
        .FirstOrDefault(p=>study.Fields+4*p.Inputs.Sum(i=>i.Fields)<=budget);
    if(probe==null)break;
    var trial=study.Test(policy.Mode,probe,budget,Simulate)!;
    evidence.Add(new {
        field=sourceFields[probe.Site.Origin],clue=probe.Site.Clue.ToString(),
        outcome=trial.Outcome.ToString(),point=trial.Opening??probe.Site.Point,
        inputs=probe.Inputs,
        frames=neutralTrace!.Samples.Zip(last!.Samples,(a,b)=>new {field=a.Field,idle=Picture(a),action=Picture(b)}).ToArray()
    });
    Console.WriteLine($"{probe.Site.Clue} {probe.Site.Point} -> {trial.Outcome} {trial.Opening} ({study.Fields} fields)");
    if(trial.Outcome==PassageOutcome.Opened)accepted.Add((trial,last!));
}
File.WriteAllText(Path.Combine(output,"trials.json"),JsonSerializer.Serialize(study.Save()));
File.WriteAllLines(Path.Combine(output,"navigation.csv"),new[]{"field,stick,placed"}.Concat(
    frames.Select(f=>$"{f.Field},{f.Input},{f.Placed}")));

// Independent evaluation starts only after the discovery log is complete.
var comparison=new Comparison(args[2]);
var atlas=new AutoMapper(scope,width,height);
using var csv=new StreamWriter(Path.Combine(output,"positions.csv"));
csv.WriteLine("run,field,x,y,referenceX,referenceY,errorX,errorY");
(int X,int Y)? anchor=null;
int exact=0,bad=0,ambiguous=0;
void Check(string name,int f,int[] pixels,PixelPoint expected)
{
    var location=comparison.Locate(pixels,width,height);
    var actual=atlas.Capture(pixels);
    if(actual==null || actual.Area!=0 || actual.Camera!=expected)
        throw new InvalidDataException($"Could not rejoin atlas on {name} field {f}.");
    int? x=null,y=null;
    if(location is {} at)
    {
        anchor??=(at.X-expected.X,at.Y-expected.Y);
        x=expected.X+anchor.Value.X-at.X;
        y=expected.Y+anchor.Value.Y-at.Y;
        if(x==0 && y==0)exact++;else bad++;
    }
    else ambiguous++;
    csv.WriteLine($"{name},{f},{expected.X},{expected.Y},{location?.X},{location?.Y},{x},{y}");
}
foreach(var f in frames)
{
    if(f.Placed) Check("navigation",f.Field,f.Pixels,f.Camera);
    else
    {
        if(atlas.Capture(f.Pixels)!=null) throw new InvalidDataException("Divergent registration.");
        csv.WriteLine($"navigation,{f.Field},,,,,,");
    }
}
int number=0;
var points=new List<PixelPoint>();
foreach(var (trial,trace) in accepted)
{
    number++;
    var local=new AutoMapper(scope,width,height);
    var c=trial.Probe.Site.Camera;
    foreach(var sample in trace.Samples)
    {
        var offset=local.Capture(sample.Pixels)!.Camera;
        Check("probe"+number,sample.Field,sample.Pixels,new(c.X+offset.X,c.Y+offset.Y));
    }
    var point=trial.Opening!;
    atlas.Current!.Mark(point,$"Opening {number}");
    points.Add(new(point.X+anchor!.Value.X,point.Y+anchor.Value.Y));
}
MapFiles.Save(Path.Combine(output,"found.cmap"),atlas);
MapFiles.Export(Path.Combine(output,"found.svg"),atlas.Current!);
MapFiles.Export(Path.Combine(output,"found.png"),atlas.Current!);
bool lower=points.Any(p=>p.X is >=1480 and <=1550 && p.Y is >=790 and <=920);
bool cliff=points.Any(p=>p.X is >=2930 and <=3130 && p.Y is >=620 and <=710);
string summary=$"""
    Automatic exploration mode {policy.Mode}
    {frames.Count} navigation samples, {frames.Count(f=>!f.Placed)} unplaced, retries {restarts}
    {sites.Count} clues, {study.Trials.Count()} probes, {study.Fields} simulated probe fields including controls and replays
    {points.Count} repeatable openings at {string.Join(", ",points.Select(p=>$"({p.X}, {p.Y})"))}
    Lower tunnel {lower}, cliff passage {cliff}
    Exact positions {exact}, mismatches {bad}, ambiguous {ambiguous}
    """;
Console.WriteLine(summary);
File.WriteAllText(Path.Combine(output,"summary.txt"),summary);
var image=atlas.Current!.Render();
var data=new {evidence,exact,bad,ambiguous,unplaced=frames.Count(f=>!f.Placed),
    image.Left,image.Top,image.Width,image.Height,originX=anchor?.X,originY=anchor?.Y,
    map=Convert.ToBase64String(File.ReadAllBytes(Path.Combine(output,"found.png")))};
var html=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Report.html"));
File.WriteAllText(Path.Combine(output,"report.html"),html.Replace("@@DATA@@",JsonSerializer.Serialize(data)));
return lower && cliff && points.Count==2 && exact>=300 && bad==0 ? 0 : 1;

record Frame(int Field,int[] Pixels,PixelPoint Camera,byte Input,bool Placed);
