namespace CopperPlay;

/// <summary>An unsuccessful probe at the current decision point.</summary>
public sealed record StrategyAttempt(string Method, PixelPoint Target);
public sealed record ObjectiveCandidate(string Evidence, PixelPoint Position, PixelPoint Approach, int GridSteps);

/// <summary>Compare strategies by method and target region, independently of input sequences.</summary>
public static class Exploration
{
    public static bool Nearby(PixelPoint a, PixelPoint b, int radius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        return Math.Abs((long)a.X-b.X)<=radius && Math.Abs((long)a.Y-b.Y)<=radius;
    }

    /// <summary>Return the most recent repeated strategy. Supply only failures from one state.</summary>
    public static StrategyAttempt? Stalled(IReadOnlyList<StrategyAttempt> attempts, int radius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        for (int i=attempts.Count-1;i>0;i--)
        for (int j=i-1;j>=0;j--)
            if (attempts[i].Method==attempts[j].Method && Nearby(attempts[i].Target,attempts[j].Target,radius))
                return attempts[i];
        return null;
    }
}

public sealed partial class RouteMap
{
    /// <summary>Propose distinct places to investigate. Grid connectivity describes
    /// free image space only. The host must establish each landmark's role.</summary>
    public ObjectiveCandidate[] Discover(PixelPoint origin,IReadOnlyList<StrategyAttempt> attempts,int radius,
        Predicate<PixelPoint>? exclude=null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(radius);
        var route=Plan(origin);
        if (route==null) return [];
        var open=OpenCells(origin)!;
        int start=Cell(route.Origin);
        var distance=new int[open.Length];
        Array.Fill(distance,-1);
        var queue=new Queue<int>();
        IEnumerable<int> Neighbors(int i)
        {
            if (i%Columns>0) yield return i-1;
            if (i%Columns<Columns-1) yield return i+1;
            if (i>=Columns) yield return i-Columns;
            if (i<open.Length-Columns) yield return i+Columns;
        }

        // Explore open space once and retain the distance to each approach cell.
        queue.Enqueue(start);
        distance[start]=0;
        while (queue.TryDequeue(out int at))
            foreach (int next in Neighbors(at))
                if (open[next] && distance[next]<0)
                {
                    distance[next]=distance[at]+1;
                    queue.Enqueue(next);
                }

        var stalled=Exploration.Stalled(attempts,radius);
        var candidates=new List<ObjectiveCandidate>();
        void Offer(string evidence,PixelPoint position,int approach)
        {
            if (distance[approach]<0 || exclude?.Invoke(position)==true || Exploration.Nearby(position,origin,radius/2) ||
                stalled!=null && Exploration.Nearby(position,stalled.Target,radius)) return;
            candidates.Add(new(evidence,position,Centre(approach),distance[approach]));
        }
        if (route.Surface is { } surface)
            foreach (var end in new[] { surface.Left[0],surface.Right[0] })
                Offer(end.Limit,end.At,Cell(end.At));

        // Compact enclosed components adjoining the connected region are
        // possible objects. Ignore boundary-connected scenery and isolated noise.
        var seen=new bool[open.Length];
        for (int i=0;i<open.Length;i++)
        {
            if (open[i])
            {
                if (distance[i]>0 && Neighbors(i).All(n => distance[n]<=distance[i]))
                    Offer("exploration frontier",Centre(i),i);
                continue;
            }
            if (seen[i]) continue;
            int left=Columns,right=0,top=Rows,bottom=0,count=0,nearest=-1;
            seen[i]=true;
            queue.Enqueue(i);
            while (queue.TryDequeue(out int cell))
            {
                count++;
                left=Math.Min(left,cell%Columns);
                right=Math.Max(right,cell%Columns);
                top=Math.Min(top,cell/Columns);
                bottom=Math.Max(bottom,cell/Columns);
                foreach (int n in Neighbors(cell))
                {
                    if (open[n])
                    {
                        if (distance[n]>=0 && (nearest<0 || distance[n]<distance[nearest])) nearest=n;
                    }
                    else if (!seen[n]) { seen[n]=true; queue.Enqueue(n); }
                }
            }
            if (nearest>=0 && count>=4 && left>0 && top>0 && right<Columns-1 && bottom<Rows-1 &&
                right-left<Columns/4 && bottom-top<Rows/4 && count*4L>=(right-left+1L)*(bottom-top+1))
                Offer("isolated feature",new((left+right+1)*Tile/2,(top+bottom+1)*Tile/2),nearest);
        }

        // Prefer new regions, then diversify directions before repeating a bearing.
        int Sector(PixelPoint p) => (int)Math.Round(Math.Atan2(p.Y-origin.Y,p.X-origin.X)*4/Math.PI)&7;
        var used=attempts.Select(a => Sector(a.Target)).ToHashSet();
        var ordered=candidates.OrderBy(c => attempts.Any(a => Exploration.Nearby(c.Position,a.Target,radius)))
            .ThenBy(c => used.Contains(Sector(c.Position)))
            .ThenBy(c => c.Evidence=="exploration frontier").ThenBy(c => c.GridSteps).ToArray();
        var result=new List<ObjectiveCandidate>();
        foreach (var item in ordered.DistinctBy(c => Sector(c.Position)).Concat(ordered))
        {
            if (result.Any(c => Exploration.Nearby(c.Position,item.Position,radius))) continue;
            result.Add(item);
            if (result.Count==5) break;
        }
        return result.ToArray();
    }
}
