using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using CopperPlay;
using CopperScreen;

internal static class MapBenchmark
{
    // Clip the fixed border and instrument panel. Coordinates supplied here
    // are local observations of Stryx's feet, never camera or world offsets.
    const int Left=262,Top=32,Width=632,Height=142;
    internal static int[] Scene(LightweightA500Machine m)
    {
        int[] pixels=new int[Width*Height];
        for(int y=0;y<Height;y++)
            m.Framebuffer.Span.Slice((y+Top)*m.FramebufferWidth+Left,Width).CopyTo(pixels.AsSpan(y*Width));
        return pixels;
    }

    static IEnumerable<(int Id,GameLongplayStep[] Steps)> PathTo(string directory,int id)
    {
        Stack<(int,GameLongplayStep[])> path=new();
        while(id!=0)
        {
            using var json=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory,
                "nodes",$"{id/1000:D4}",$"{id:D7}.json")));
            var data=json.RootElement;
            int parent=data.GetProperty("Parent").GetInt32();
            if(parent<0 || parent>=id) throw new InvalidDataException("Invalid route.");
            path.Push((id,data.GetProperty("Steps").Deserialize<GameLongplayStep[]>()!));
            id=parent;
        }
        return path;
    }

    public static int Run(string directory,string output,GameLongplayCheckpoint start,
        Func<GameLongplayCheckpoint,LightweightA500Machine> restore,Func<LightweightA500Machine,string> picture)
    {
        var scope=GameMemoryScope.Fingerprint("stryx/city-map/v1",start.Origin);
        var map=new WorldCoverage(scope,"city",Width,Height,36);
        using var root=restore(start);
        if(root.FramebufferWidth!=908 || root.FramebufferHeight!=313)
            throw new InvalidDataException("This benchmark requires the original 908 x 313 raster.");
        var origin=Scene(root);
        PixelPoint Feet(int x,int y)=>new(x*root.FramebufferWidth/640-Left,y*root.FramebufferHeight/400-Top);
        Dictionary<int,PixelPoint> arrivals=new()
        {
            [4437]=Feet(430,181),[13174]=Feet(432,181),[13432]=Feet(424,140),
            [3291]=Feet(346,180),[3292]=Feet(439,180),[13947]=Feet(466,171)
        };
        map.Start(scope,0,picture(root),origin,Feet(291,160));
        Dictionary<int,int[]> scenes=new(){{0,origin}};
        Console.WriteLine($"Framebuffer {root.FramebufferWidth} x {root.FramebufferHeight}");
        // Regression baselines from continuous replays, checked only after tracking.
        Dictionary<int,PixelPoint> endpoints=new()
        {
            [13432]=new(166,96),[13947]=new(2784,152),[3292]=new(320,176)
        };
        bool passed=true;
        foreach(var (destination,expected) in endpoints)
        {
            using var m=restore(start);
            int parent=0;
            foreach(var (id,steps) in PathTo(directory,destination))
            {
                var samples=new List<int[]>{scenes[parent]};
                int fields=0;
                foreach(var step in steps)
                {
                    GameLongplayAction.Apply(m,step.Action,()=>
                    {
                        m.ExecuteFrame();
                        if(m.UnsupportedActiveFeature!=null) throw new InvalidDataException("Unsupported feature.");
                        if(++fields%12==0) samples.Add(Scene(m));
                    });
                    if(picture(m)!=step.Picture) throw new InvalidDataException($"Replay diverged at {id}.");
                }
                if(!scenes.ContainsKey(id))
                {
                    if(fields%12!=0) samples.Add(Scene(m));
                    if(!map.Track(scope,parent,id,picture(m),samples,arrivals.GetValueOrDefault(id)))
                    {
                        Console.WriteLine($"Uncertain registration {parent} -> {id}");
                        break;
                    }
                    scenes[id]=samples[^1];
                }
                parent=id;
            }
            var actual=map.ViewAt(parent).Offset;
            Console.WriteLine($"Route to {destination} reached {parent}, offset {actual}");
            passed &= parent==destination && actual==expected;
        }
        var json=JsonSerializer.Serialize(map.Save());
        File.WriteAllText(Path.Combine(output,"map.json"),json);
        var resumed=WorldCoverage.Restore(scope,map.Map,JsonSerializer.Deserialize<CoverageArchive>(json)!);
        if(!resumed.Cells.SequenceEqual(map.Cells) || !resumed.Frontiers().SequenceEqual(map.Frontiers()))
            throw new InvalidDataException("Map changed across restore.");
        File.WriteAllText(Path.Combine(output,"coverage.json"),
            JsonSerializer.Serialize(new{map.Cells,Frontiers=map.Frontiers()}));
        Draw(map,scenes,Path.Combine(output,"map.svg"));
        Console.WriteLine($"{scenes.Count} checkpoints, {map.Cells.Count()} visible cells, " +
            $"{map.Cells.Count(c=>c.Visits>0)} visited, {map.Frontiers().Count()} frontier edges");
        return passed && arrivals.Keys.All(scenes.ContainsKey) && scenes.Count==79 &&
            map.Cells.Count()==631 && map.Cells.Count(c=>c.Visits>0)==6 ? 0 : 1;
    }

    // A survey of checkpoint views. Prefer the sample closest to the middle
    // of its own viewport. Sprites and other moving elements may repeat.
    static void Draw(WorldCoverage map,Dictionary<int,int[]> scenes,string file)
    {
        int size=map.CellSize;
        var cells=map.Cells.ToArray();
        int left=cells.Min(c=>c.Cell.X)*size,top=cells.Min(c=>c.Cell.Y)*size;
        int w=(cells.Max(c=>c.Cell.X)+1)*size-left,h=(cells.Max(c=>c.Cell.Y)+1)*size-top;
        int[] pixels=Enumerable.Repeat(0x101724,checked(w*h)).ToArray(),weight=new int[pixels.Length];
        foreach(var anchor in map.Anchors)
        {
            var scene=scenes[anchor.Id];
            for(int y=0;y<Height;y++)
            for(int x=0;x<Width;x++)
            {
                int i=(anchor.Offset.Y+y-top)*w+anchor.Offset.X+x-left;
                int score=Math.Min(x+1,Width-x)*Math.Min(y+1,Height-y);
                if(score<=weight[i]) continue;
                pixels[i]=scene[y*Width+x];
                weight[i]=score;
            }
        }
        using var png=new MemoryStream();
        CopperScreenPng.Encode(png,pixels,w,h);
        using var svg=new StreamWriter(file);
        svg.WriteLine($"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {2*h+96}">""");
        svg.WriteLine("""<rect width="100%" height="100%" fill="#101724"/>""");
        svg.WriteLine($"""
            <text x="20" y="58" font-family="sans-serif" font-size="35" fill="white">
            Stryx · City  /  {scenes.Count} checkpoints  ·  {cells.Length} cells in view
            <tspan dx="50" fill="#68ffca"> {cells.Count(c=>c.Visits>0)} cells with observed arrivals</tspan>
            <tspan dx="50" fill="#ffd063">Dashed cells lack confirmed arrivals</tspan></text>
            <g transform="translate(0 96) scale(1 2)">
            <image width="{w}" height="{h}" href="data:image/png;base64,{Convert.ToBase64String(png.ToArray())}"/>
            """);
        var neighbors=map.Frontiers().Select(f=>f.Toward).ToHashSet();
        foreach(var cell in cells)
        {
            var p=cell.Cell;
            string style=cell.Visits>0 ? """fill="#68ffca" fill-opacity=".26" stroke="#68ffca" stroke-width="3" """
                : neighbors.Contains(p) ? """fill="none" stroke="#ffd063" stroke-dasharray="4 3" stroke-width="2" """
                : """fill="none" stroke="white" stroke-opacity=".14" """;
            svg.WriteLine($"""
                <rect x="{p.X*size-left}" y="{p.Y*size-top}" width="{size}" height="{size}" {style}>
                <title>Cell ({p.X}, {p.Y}) · {cell.Views} views · {cell.Visits} arrivals</title></rect>
                """);
        }
        foreach(var a in map.Anchors)
            if(a.Arrival is {} p)
                svg.WriteLine($"""
                    <ellipse cx="{a.Offset.X+p.X-left}" cy="{a.Offset.Y+p.Y-top}" rx="7" ry="3.5"
                        fill="#68ffca" stroke="#101724"><title>Checkpoint {a.Id}</title></ellipse>
                    """);
        svg.WriteLine("</g></svg>");
    }
}
