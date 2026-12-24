namespace CopperPlay;

public enum Mechanic { Unknown, Aim, Build, Economy, Plan, Steer, Survive, Gather }
public enum PlayPolicy { Start, Explore, Aim, Build, Plan, Steer, Recover }

/// <summary>One instance per game. Changes the candidate set, never synthesizes inputs.
/// Scene change and local novelty are weak cues, not measurements of reward.</summary>
public sealed class StrategySelector
{
    private readonly PlayPolicy primary;
    private readonly int[] opening;
    private readonly double threshold;
    private readonly bool clickStart;
    private readonly string? startKey;
    private readonly Queue<(string Action,int[] Scene)> recent = new();
    private int[] previous;
    private int still, recovery, visits;
    private bool departed;
    public PlayPolicy Policy { get; private set; } = PlayPolicy.Explore;
    public string Reason { get; private set; } = "unknown";
    public int Switches { get; private set; }

    public StrategySelector(OpeningReport report, int[] first, string controls)
    {
        if (first.Length != 6144) throw new ArgumentException("Expected 96 x 64 viewport.");
        opening = previous = (int[])first.Clone();
        threshold = Math.Clamp(report.ChangedPercent / 100 * 2, .002, .05);
        var modes = report.Hypotheses.Select(x=>x.Kind).ToHashSet();
        primary = modes.Contains(Mechanic.Plan) ? PlayPolicy.Plan :
            modes.Contains(Mechanic.Build) || modes.Contains(Mechanic.Economy) ? PlayPolicy.Build :
            modes.Contains(Mechanic.Steer) ? PlayPolicy.Steer :
            modes.Contains(Mechanic.Aim) ? PlayPolicy.Aim : PlayPolicy.Explore;
        var options = System.Text.RegularExpressions.RegexOptions.IgnoreCase |
            System.Text.RegularExpressions.RegexOptions.CultureInvariant;
        clickStart = System.Text.RegularExpressions.Regex.IsMatch(controls,
            @"\bclick\s+(?:on\s+)?(?:start|play|begin)\b", options);
        var key = System.Text.RegularExpressions.Regex.Match(controls,
            @"\bpress\s+(space|enter|any key|[a-z])\s+to\s+(?:start|begin|play)\b", options);
        startKey = key.Success ? key.Groups[1].Value : null;
    }

    private static bool Different(int a,int b) =>
        Math.Abs((a&255)-(b&255))+Math.Abs((a>>8&255)-(b>>8&255))+
        Math.Abs((a>>16&255)-(b>>16&255)) >= 90;

    private static double Delta(int[] a,int[] b)
    {
        int count=0;
        for(int i=0;i<a.Length;i++) if(Different(a[i],b[i])) count++;
        return (double)count/a.Length;
    }

    private static bool Arrow(string key) => key is "ArrowUp" or "ArrowDown" or "ArrowLeft" or "ArrowRight";
    private static string Reverse(string key) => key switch
    {
        "ArrowUp"=>"ArrowDown", "ArrowDown"=>"ArrowUp", "ArrowLeft"=>"ArrowRight",
        "ArrowRight"=>"ArrowLeft", _=>""
    };

    // The host supplies only currently valid targets, in 96 x 64 coordinates.
    public string[] Select(int[] screen,string[] allowed,IReadOnlyDictionary<string,PixelPoint> targets,
        string? confirmed)
    {
        if(screen.Length!=6144) throw new ArgumentException("Expected 96 x 64 viewport.");
        if(allowed.Length==0) return [];
        double movement=Delta(previous,screen);
        if(confirmed!=null)
        {
            bool loop=recent.Any(r=>r.Action==confirmed && Delta(screen,r.Scene)<threshold);
            still=movement<threshold || loop ? still+1 : 0;
            recent.Enqueue((confirmed,(int[])screen.Clone()));
            if(recent.Count>16) recent.Dequeue();
            if(recovery>0) recovery--;
            else if(still>=5) { recovery=4; still=0; }
        }
        double fromStart=Delta(opening,screen);
        if(fromStart>Math.Max(.035,3*threshold)) departed=true;
        bool atMenu=fromStart<=threshold && (clickStart || startKey!=null);
        bool tryStart=atMenu && (departed || visits<10 || visits%12<2);
        if(atMenu) visits++;
        else visits=0;
        if(tryStart) departed=false;
        var next=tryStart ? PlayPolicy.Start : recovery>0 ? PlayPolicy.Recover : primary;
        if(next!=Policy) Switches++;
        Policy=next;
        Reason=tryStart ? "opening-match" : recovery>0 ? "stalled-or-revisited" :
            primary==PlayPolicy.Explore ? "unknown" : "brief";
        int Uses(string s)=>recent.Count(x=>x.Action==s);
        var clicks=allowed.Where(targets.ContainsKey).ToArray();
        var arrows=allowed.Where(Arrow).ToArray();
        var keys=allowed.Where(s=>s.Length==1).ToArray();
        var last=recent.LastOrDefault().Action ?? "";
        var selected=allowed;
        int Motion(string key)
        {
            var p=targets[key];
            int hits=0;
            for(int y=Math.Max(0,p.Y-3);y<=Math.Min(63,p.Y+3);y++)
            for(int x=Math.Max(0,p.X-3);x<=Math.Min(95,p.X+3);x++)
                if(Different(previous[y*96+x],screen[y*96+x])) hits++;
            return hits;
        }
        switch(next)
        {
            case PlayPolicy.Start:
                if(clickStart && clicks.Length>0) selected=[clicks.MinBy(Uses)!];
                else if(startKey!=null)
                    selected=allowed.Where(s=>s.Equals(startKey,StringComparison.OrdinalIgnoreCase) ||
                        startKey.Equals("any key",StringComparison.OrdinalIgnoreCase) && Arrow(s)).ToArray();
                break;
            case PlayPolicy.Recover:
                var least=allowed.Min(Uses);
                selected=allowed.Where(s=>Uses(s)==least).ToArray();
                break;
            case PlayPolicy.Aim:
                if(clicks.Length>0 && (movement>threshold || arrows.Length==0) && !targets.ContainsKey(last))
                    selected=[clicks.MaxBy(s=>Motion(s)-Uses(s)*3)!];
                else if(arrows.Length>0) selected=arrows;
                break;
            case PlayPolicy.Build:
                if(targets.ContainsKey(last) && keys.Length>0) selected=[keys.MinBy(Uses)!];
                else if(clicks.Length>0 && clicks.Min(Uses)<2) selected=[clicks.MinBy(Uses)!];
                break;
            case PlayPolicy.Plan:
                // Prefer a new direction over immediately retracing a successful step.
                if(arrows.Length>0)
                {
                    var forward=arrows.Where(s=>s!=Reverse(last) || still>0).ToArray();
                    if(forward.Length>0) selected=forward.Where(s=>Uses(s)<=forward.Min(Uses)+1).ToArray();
                }
                break;
            case PlayPolicy.Steer:
                if(arrows.Length>0)
                {
                    if(still==0 && movement>=threshold && arrows.Contains(last) &&
                        recent.Reverse().TakeWhile(r=>r.Action==last).Count()<3)
                        selected=[last];
                    else selected=arrows.Where(s=>s!=last && s!=Reverse(last)).ToArray();
                }
                break;
        }
        previous=(int[])screen.Clone();
        return selected.Length==0 ? allowed : selected;
    }
}
