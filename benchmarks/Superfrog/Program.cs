using System.IO.Compression;
using CopperPlay;
using CopperScreen;
using CopperMod.Amiga.Lightweight;

bool collect=args is [_,_,_,_,"--collect"];
if(args.Length!=4 && !collect) throw new ArgumentException("Expected Kickstart 1.3, Superfrog_35.zip, reference PNG and fresh output directory, optionally --collect.");
const int width=332,height=244;
string output=Path.GetFullPath(args[3]);
if(Directory.Exists(output)) throw new IOException("Use a fresh output directory.");
Directory.CreateDirectory(output);
string scope=GameMemoryScope.Fingerprint("superfrog/1-1/crop-v1",File.ReadAllBytes(args[1]));
var atlas=new AutoMapper(scope,width,height){Collect=collect};
var reader=new Pickups();
string? session=null;
var items=new List<string>();
var counters=new List<int>();
var totals=new List<string>();
void FinishRun()
{
    if(!collect || session==null) return;
    var sites=atlas.Current!.Items.Sites.ToArray();
    foreach(var s in sites)
        items.Add($"{session},{s.Position.X},{s.Position.Y},{s.Kind},{s.Proof},{s.Sightings}");
    totals.Add($"{session}    {sites.Length} catalogued sites, {sites.Count(s=>s.Proof==PickupProof.Counter)} linked to pickups, HUD remaining {reader.Remaining}");
}
var comparison=new Comparison(args[2]);
using var report=new StreamWriter(Path.Combine(output,"coordinates.csv"));
report.WriteLine("run,field,area,camera_x,camera_y,reference_x,reference_y,landmarks,error_x,error_y");
(int X,int Y)? anchor=null;
int good=0,bad=0,ambiguous=0,lost=0;
void Sample(string run,int field,int[] pixels)
{
    if(collect && run!=session)
    {
        FinishRun();
        atlas.StartRun();
        session=run;
        reader=new();
    }
    var scan=collect ? reader.Read(pixels) : null;
    if(collect) counters.Add(reader.Remaining??-1);
    // Mask the fixed coin count in the lower right.
    for(int y=208;y<235;y++) Array.Fill(pixels,AutoMapper.Masked,y*width+290,32);
    var result=atlas.Capture(pixels,pickups:scan);
    var reference=comparison.Locate(pixels,width,height);
    if(result==null) lost++;
    if(reference==null) ambiguous++;
    int? dx=null,dy=null;
    if(reference is {} actual && result!=null)
    {
        anchor??=(actual.X-result.Camera.X,actual.Y-result.Camera.Y);
        dx=result.Camera.X+anchor.Value.X-actual.X;
        dy=result.Camera.Y+anchor.Value.Y-actual.Y;
        if(dx==0 && dy==0 && result.Area==0) good++;
        else bad++;
    }
    report.WriteLine($"{run},{field},{result?.Area},{result?.Camera.X},{result?.Camera.Y},{reference?.X},{reference?.Y},{reference?.Hits},{dx},{dy}");
}
void Resume()
{
    string path=Path.Combine(output,"magic-woods.cmap");
    MapFiles.Save(path,atlas);
    var resumed=MapFiles.Open(path);
    if(!resumed.Current!.Render().Argb.SequenceEqual(atlas.Current!.Render().Argb))
        throw new InvalidDataException("Mosaic changed on restore.");
    atlas=resumed;
}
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
    return p;
}
var demo=host.Machine;
Advance(demo,0,5000);
using var state=new MemoryStream();
demo.SaveState(state);
Advance(demo,0,2212);
for(int f=7212;f<=8840;f+=4)
{
    Sample("demo",f,Crop(demo));
    Advance(demo,0,4);
}
Resume();
Console.WriteLine($"Demonstration complete, {good} matches and {bad} errors.");
state.Position=0;
using var play=demo.CreateStateCandidate(state);
foreach(var (control,duration) in new (byte,int)[]{(16,12),(0,200),(16,14),(0,350),(16,10),(0,2400)})
    Advance(play,control,duration);
if(collect) TestOpening(play);
void Replay(string name,LightweightA500Machine machine,(byte Stick,int Fields)[] moves)
{
    int elapsed=0;
    Sample(name,0,Crop(machine));
    foreach(var move in moves)
        Advance(machine,move.Stick,move.Fields,()=>
        {
            if(++elapsed%4==0) Sample(name,elapsed,Crop(machine));
        });
}
// Both joystick routes start in the same state and share the first 296 fields.
(byte Stick,int Fields)[] approach=[
    (8,46),(9,6),(8,18),(0,40),(9,6),(8,54),(8,42),(9,40),(8,18),(8,26),
];
// Drop beside the platform, jump left over the spikes, fall through the
// concealed floor, then run back to the spring under the starting logs.
using(var start=new MemoryStream())
{
    play.SaveState(start);
    start.Position=0;
    using var tunnel=play.CreateStateCandidate(start);
    Replay("tunnel",tunnel,[..approach,(9,8),(8,8),(0,78),(5,12),(4,224),(0,70)]);
}
Console.WriteLine($"Tunnel complete, {good} cumulative matches and {bad} errors.");
// Continue with the route through the other passage to the locked exit.
Replay("play",play,[..approach,
    (9,20),(8,50),(9,32),(8,65),(9,45),(8,50),(9,50),(8,50),(9,55),
    (8,8),(0,16),(1,27),(0,40),(1,27),(0,40),(1,27),(0,40),(1,27),
    (0,40),(9,40),(8,100),(8,68),(0,30),(1,35),(8,50),(9,35),(8,5),
    (0,34),(1,15),(9,50),(8,160),(8,66)]);
FinishRun();
if(collect)
    File.WriteAllLines(Path.Combine(output,"items.csv"),new[]{"run,x,y,kind,proof,sightings"}.Concat(items));
Resume();
var area=atlas.Current!;
var image=area.Render();
// Evaluate visibility separately from placement accuracy. These reference
// coordinates are never used by the mapper to position or fill pixels.
bool Seen(int x,int y)=>anchor is {} origin && area.Contains(new(x-origin.X,y-origin.Y));
bool lower=Enumerable.Range(270,1251).All(x=>Seen(x,1030)) &&
    Enumerable.Range(700,331).All(y=>Seen(270,y)) &&
    Enumerable.Range(820,211).All(y=>Seen(1515,y));
bool upper=Enumerable.Range(2960,371).All(x=>Seen(x,675)) &&
    Enumerable.Range(675,95).All(y=>Seen(3328,y));
MapFiles.Export(Path.Combine(output,"magic-woods.png"),area);
MapFiles.Export(Path.Combine(output,"magic-woods.svg"),area);
string stats=$"""
    Exact matches {good}, mismatches {bad}, ambiguous reference {ambiguous}, tracking losses {lost}
    Areas {atlas.Areas.Count}, reference origin {anchor}, extent {image.Width} x {image.Height}
    Seen pixels {area.SeenPixels} of {comparison.Width} x {comparison.Height}
    Passage coverage checks    Lower tunnel {lower}    Cliff passage {upper}
    """;
if(collect) stats+=Environment.NewLine+string.Join(Environment.NewLine,totals);
Console.WriteLine(stats);
File.WriteAllText(Path.Combine(output,"summary.txt"),stats);
report.Close();
var survey=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Survey.html"))
    .Replace("@@IMAGE@@",Convert.ToBase64String(File.ReadAllBytes(Path.Combine(output,"magic-woods.png"))))
    .Replace("@@CSV@@",File.ReadAllText(Path.Combine(output,"coordinates.csv")).Trim())
    .Replace("@@ITEMS@@",string.Join("\n",items))
    .Replace("@@COUNTERS@@",string.Join(",",counters))
    .Replace("@@MATCHES@@",good.ToString()).Replace("@@ERRORS@@",bad.ToString())
    .Replace("@@LEFT@@",image.Left.ToString()).Replace("@@TOP@@",image.Top.ToString())
    .Replace("@@COVERAGE@@",(area.SeenPixels*100.0/comparison.Width/comparison.Height)
        .ToString("F1",System.Globalization.CultureInfo.InvariantCulture));
File.WriteAllText(Path.Combine(output,"survey.html"),survey);
return good>=900 && bad==0 && lost==0 && atlas.Areas.Count==1 && lower && upper &&
    (!collect || area.Items.Sites.Any(s=>s.Proof==PickupProof.Counter)) ? 0 : 1;

void TestOpening(LightweightA500Machine start)
{
    using var checkpoint=new MemoryStream();
    start.SaveState(checkpoint);
    string origin=GameMemoryScope.Fingerprint("opening",checkpoint.ToArray());
    var opening=Crop(start);
    int initial=Pickups.Counter(opening)??throw new InvalidDataException("Unreadable opening counter.");
    var local=new AutoMapper(scope,width,height){Collect=true};
    local.Capture(opening,pickups:new Pickups().Read(opening));
    var player=new PixelPoint(160,120);
    var target=local.Current!.Items.Route(player,"Coin").First();
    string direction=target.Position.X<player.X ? "left" : "right";
    CollectionTrial Simulate(InputSegment[] plan)
    {
        checkpoint.Position=0;
        using var candidate=start.CreateStateCandidate(checkpoint);
        using var trace=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach(var part in plan)
        {
            byte control=0;
            if(part.Held.Contains("left")) control|=4;
            if(part.Held.Contains("right")) control|=8;
            if(part.Held.Contains("jump")) control|=1;
            Advance(candidate,control,part.Fields,()=>
                trace.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(candidate.Framebuffer.Span)));
        }
        int? left=Pickups.Counter(Crop(candidate));
        string digest=Convert.ToHexString(trace.GetHashAndReset());
        return new(origin,digest,left<=initial ? StrategicRisk.Safe : StrategicRisk.Unknown,
            Math.Max(0,initial-left.GetValueOrDefault(initial)),[],0);
    }
    // The opening ledge is clear to the left. Vary jump timing within
    // that short safe interval. No credit from these runs enters the atlas.
    IEnumerable<InputSegment[]> Moves()
    {
        yield return [new([direction],36,0,0)];
        foreach(int delay in new[]{0,4,8,12,16})
        {
            var moves=new List<InputSegment>();
            if(delay>0) moves.Add(new([direction],delay,0,0));
            moves.Add(new([direction,"jump"],12,0,0));
            moves.Add(new([],24-delay,0,0));
            yield return [..moves];
        }
    }
    var best=CollectionPlanner.Search(origin,new HashSet<string>{"left","right","jump"},Moves(),7,36,Simulate)
        ??throw new InvalidDataException("No verified opening pickup.");
    if(best.Replay.Pickups!=4) throw new InvalidDataException("Opening coin route regressed.");
    totals.Add($"Opening search    {best.Replay.Pickups} coins in {best.Simulations} simulations including exact replay");
    File.WriteAllText(Path.Combine(output,"opening.json"),System.Text.Json.JsonSerializer.Serialize(best));
}
