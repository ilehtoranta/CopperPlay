namespace CopperPlay;

// Advisory only. A compact, contrasting row of glyphs or an outlined rectangle
// is a candidate for exploration, never evidence that an action succeeded.
public static class ScreenTargets
{
    public static PixelPoint[] Find(int[] rgb, int width, int height)
    {
        if (width < 4 || height < 4 || (long)width * height != rgb.Length)
            throw new ArgumentException("Invalid viewport.");
        const int w = 96, h = 64;
        var edge = new bool[w*h];
        var seen = new bool[w*h];
        var data = new int[w*h];
        for (int y=0;y<h;y++)
        for (int x=0;x<w;x++)
            data[y*w+x] = rgb[(int)((2L*y+1)*height/(2*h))*width+(int)((2L*x+1)*width/(2*w))];

        static int Contrast(int a, int b) => Math.Max(Math.Abs((a&255)-(b&255)),
            Math.Max(Math.Abs((a>>8&255)-(b>>8&255)),Math.Abs((a>>16&255)-(b>>16&255))));
        for (int i=w+1;i<data.Length;i++)
            edge[i] = i%w != 0 && Math.Max(Contrast(data[i],data[i-1]),Contrast(data[i],data[i-w])) >= 60;

        var found = new List<(int X,int Y,double Score)>();
        var queue = new Queue<int>();
        for (int start=0;start<data.Length;start++)
        {
            if (seen[start] || !edge[start]) continue;
            int left=w,right=0,top=h,bottom=0,count=0;
            seen[start]=true;
            queue.Enqueue(start);
            while (queue.TryDequeue(out int i))
            {
                int x=i%w,y=i/w;
                left=Math.Min(left,x); right=Math.Max(right,x);
                top=Math.Min(top,y); bottom=Math.Max(bottom,y);
                count++;
                for (int yy=Math.Max(y-1,0);yy<=Math.Min(y+1,h-1);yy++)
                for (int xx=Math.Max(x-2,0);xx<=Math.Min(x+2,w-1);xx++)
                {
                    int j=yy*w+xx;
                    if (!edge[j] || seen[j]) continue;
                    seen[j]=true;
                    queue.Enqueue(j);
                }
            }
            int dx=right-left+1,dy=bottom-top+1;
            if (dx<5 || dx>54 || dy<2 || dy>16 || dx<dy || dx>10*dy || count<7) continue;
            int cx=(left+right)/2,cy=(top+bottom)/2;
            int border=0;
            for (int x=left;x<=right;x++)
                if (edge[top*w+x] && edge[bottom*w+x]) border++;
            double score=(double)border/dx + Math.Min(count,50)/60.0
                - Math.Abs(cx-48)/100.0 - Math.Abs(cy-32)/100.0;
            found.Add((cx,cy,score));
        }
        var result = new List<PixelPoint>();
        foreach (var t in found.OrderByDescending(x=>x.Score))
        {
            if (result.Any(p=>Math.Abs(p.X-t.X)<=3 && Math.Abs(p.Y-t.Y)<=2)) continue;
            result.Add(new(t.X,t.Y));
            if (result.Count==10) break;
        }
        return result.Select(p=>new PixelPoint((int)((2L*p.X+1)*width/(2*w)),
            (int)((2L*p.Y+1)*height/(2*h)))).ToArray();
    }
}

// Bounded per-session evidence of repeated inputs returning to similar pictures.
// Moving through distinct scenes must not penalize holding a productive direction.
public sealed class RepetitionGuard
{
    private readonly Queue<(string Input,byte[] Scene)> history = new();
    public int Interventions { get; private set; }

    private static byte[] Describe(int[] rgb)
    {
        if (rgb.Length!=96*64) throw new ArgumentException("Expected 96 x 64 RGB samples.");
        var features=new byte[24*16*3];
        for(int i=0;i<rgb.Length;i++)
        {
            int k=(i/384*24+i%96/4)*3;
            for(int c=0;c<3;c++) features[k+c]+=(byte)(rgb[i]>>(c*8+4)&15);
        }
        return features;
    }

    private static bool Similar(byte[] a,byte[] b)
    {
        int sum=0;
        for(int i=0;i<a.Length;i++) sum+=Math.Min(48,Math.Abs(a[i]-b[i]));
        return sum<=a.Length*7;
    }

    public void Observe(string input,int[] resultingRgb)
    {
        history.Enqueue((input,Describe(resultingRgb)));
        if(history.Count>24) history.Dequeue();
    }

    public string[] Candidates(int[] currentRgb, string[] allowed)
    {
        if (allowed.Length<2) return allowed;
        var scene=Describe(currentRgb);
        var counts=history.Where(x=>Similar(scene,x.Scene)).GroupBy(x=>x.Input)
            .ToDictionary(g=>g.Key,g=>g.Count());
        int Count(string key)=>counts.GetValueOrDefault(key);
        int limit=Math.Max(3,allowed.Min(Count)+1);
        var available=allowed.Where(s=>Count(s)<limit).ToArray();
        if (available.Length<allowed.Length) Interventions++;
        return available;
    }
}
