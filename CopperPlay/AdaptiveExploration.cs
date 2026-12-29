namespace CopperPlay;

public enum ExplorationMode { Fallback, Spatial, Course, Encounter, State }

// Two already measured branches from the same exact prefix. Stable facts
// must survive a neutral tail. Omit them when there is no reliable reader.
public sealed record ExplorationSample(string Origin,int Fields,int[] Scene,CheckpointView? Stable=null);
public sealed record ExplorationVote(string Origin,ExplorationMode Mode,PixelPoint? Response=null);
public sealed record ExplorationResult(ExplorationMode Mode,string Target,bool Novel);
public sealed record ExplorationArchive(int Version,string Scope,int Width,int Height,
    ExplorationVote[] Votes,ExplorationResult[] Results);

/// <summary>One per continuous area and observation configuration. Uses
/// matched interventions to choose a search bias, never to accept a move.</summary>
public sealed class AdaptiveExploration
{
    const int Window=6,History=12;
    readonly Queue<ExplorationVote> votes=new();
    readonly Queue<ExplorationResult> results=new();
    readonly SceneRegistration registration;
    public string Scope { get; }
    public int Width { get; }
    public int Height { get; }

    public AdaptiveExploration(string scope,int width,int height)
    {
        if(!GameMemoryScope.Valid(scope) || width<32 || height<32 || (long)width*height>int.MaxValue)
            throw new ArgumentException("Expected a scoped scene of at least 32 x 32 pixels.");
        (Scope,Width,Height)=(scope,width,height);
        registration=new(width,height);
    }

    public ExplorationMode Mode
    {
        get
        {
            var groups=votes.Where(v=>v.Mode!=ExplorationMode.Fallback).GroupBy(v=>v.Mode)
                .OrderByDescending(g=>g.Count()).ToArray();
            if(groups.Length==0 || groups[0].Count()<3 ||
                groups.Length>1 && groups[0].Count()-groups[1].Count()<2)
                return ExplorationMode.Fallback;
            var best=groups[0].Key;
            if(!votes.TakeLast(2).Any(v=>v.Mode==best)) return ExplorationMode.Fallback;
            if(best==ExplorationMode.Encounter)
            {
                // Animation of one fixed avatar or HUD element can be local
                // too. Look for responses separated by a tenth of the view.
                var points=groups[0].Select(v=>v.Response!).ToArray();
                if(points.Max(p=>p.X)-points.Min(p=>p.X)<Width*.1 &&
                    points.Max(p=>p.Y)-points.Min(p=>p.Y)<Height*.1) return ExplorationMode.Fallback;
            }
            // Three misses buy two ordinary search attempts before retrying.
            var recent=results.Reverse().SkipWhile(r=>r.Mode==ExplorationMode.Fallback);
            if(results.TakeLast(2).Any(r=>r.Mode==best) &&
                recent.TakeWhile(r=>r.Mode==best && !r.Novel).Take(3).Count()==3)
                return ExplorationMode.Fallback;
            return best;
        }
    }

    public ExplorationMode Observe(string scope,int[] before,ExplorationSample idle,ExplorationSample action)
    {
        int size=Width*Height;
        if(scope!=Scope || idle==null || action==null || string.IsNullOrWhiteSpace(idle.Origin) ||
            idle.Origin!=action.Origin || idle.Fields<=0 || idle.Fields!=action.Fields ||
            before?.Length!=size || idle.Scene?.Length!=size || action.Scene?.Length!=size)
            throw new ArgumentException("Expected equal-duration samples from one origin and scope.");
        // A sweep of timings at a single prefix is one source of evidence.
        if(votes.Any(v=>v.Origin==idle.Origin)) return Mode;
        var vote=Classify(before,idle,action,out var response);
        if(votes.Count==Window) votes.Dequeue();
        votes.Enqueue(new(idle.Origin,vote,response));
        return Mode;
    }

    ExplorationMode Classify(int[] before,ExplorationSample idle,ExplorationSample action,out PixelPoint? center)
    {
        center=null;
        var a=action.Scene;
        var b=idle.Scene;
        if(action.Stable is {} next && idle.Stable is {} prior &&
            !new HashSet<string>(prior.Facts,StringComparer.Ordinal).SetEquals(next.Facts))
            return ExplorationMode.State;
        if(a.AsSpan().SequenceEqual(b)) return ExplorationMode.Fallback;

        // A camera may coast after the input ends. Require the displacement
        // between branches to independently explain the difference between
        // their two source-relative shifts. Equal scrolling earns no credit.
        var passive=registration.Match(before,b);
        if(passive is {} drift && registration.Match(before,a) is {} shift && shift!=default &&
            shift!=drift && registration.Match(b,a)==new CameraMotion(shift.X-drift.X,shift.Y-drift.Y))
            return ExplorationMode.Spatial;

        // Compare the footprint of input with the footprint of autonomous
        // animation. A small local response and a steering response can both
        // occur over a road, but only steering should shift the corridor.
        const int cols=12,rows=8;
        long sx=0,sy=0;
        int[] response=new int[cols*rows],motion=new int[cols*rows];
        for(int y=0;y<Height;y++)
        for(int x=0;x<Width;x++)
        {
            int i=y*Width+x;
            int cell=(int)((long)y*rows/Height)*cols+(int)((long)x*cols/Width);
            if(a[i]!=b[i]) { response[cell]++; sx+=x; sy+=y; }
            if(b[i]!=before[i]) motion[cell]++;
        }
        int threshold=Math.Max(2,a.Length/(cols*rows*100));
        int changed=response.Count(c=>c>=threshold),moving=motion.Count(c=>c>=threshold);
        if(moving<8 || changed==0) return ExplorationMode.Fallback;
        int pixels=response.Sum();
        if(changed<=12 && moving>=changed*2 && pixels<=a.Length/20 &&
            response.Zip(motion).Any(p=>p.First>=threshold && p.Second>=threshold))
        {
            center=new((int)(sx/pixels),(int)(sy/pixels));
            return ExplorationMode.Encounter;
        }
        if(changed>=24 && pixels<a.Length*.65 && passive==null)
        {
            var course=new CourseTracking();
            course.See(CourseFrame.Sample(before,Width,Height),null);
            if(course.Current==null) return ExplorationMode.Fallback;
            course.See(CourseFrame.Sample(b,Width,Height),null);
            var coast=course.Current;
            course.See(CourseFrame.Sample(a,Width,Height),null);
            if(coast is {Coverage:>=.6} && course.Current is {Coverage:>=.6} drive &&
                Math.Abs(drive.Offset-coast.Offset)>=.025) return ExplorationMode.Course;
        }
        return ExplorationMode.Fallback;
    }

    internal void Record(ExplorationMode mode,string target,bool novel)
    {
        if(results.Count==History) results.Dequeue();
        results.Enqueue(new(mode,target,novel));
    }

    // Targets identify a maneuver, encounter or interaction in the host's
    // menu. Preserve proposal order on ties and periodically explore afresh.
    internal int Cost(ExplorationMode mode,string target)
    {
        var prior=results.Where(r=>r.Mode==mode && r.Target==target);
        return mode switch
        {
            ExplorationMode.Course => prior.Sum(r=>r.Novel ? -1 : 1),
            ExplorationMode.Encounter or ExplorationMode.State => prior.Count(),
            _ => 0
        };
    }

    public ExplorationArchive Save()=>new(1,Scope,Width,Height,[..votes],[..results]);

    public static AdaptiveExploration Restore(string scope,ExplorationArchive archive)
    {
        if(archive is not {Version:1,Votes:not null,Results:not null} || archive.Scope!=scope ||
            archive.Votes.Length>Window || archive.Results.Length>History ||
            archive.Votes.Any(v=>v==null || string.IsNullOrWhiteSpace(v.Origin) || !Enum.IsDefined(v.Mode) ||
                (v.Mode==ExplorationMode.Encounter)!=(v.Response!=null) ||
                v.Response is {} p && ((uint)p.X>=archive.Width || (uint)p.Y>=archive.Height)) ||
            archive.Votes.DistinctBy(v=>v.Origin).Count()!=archive.Votes.Length ||
            archive.Results.Any(r=>r==null || string.IsNullOrWhiteSpace(r.Target) || !Enum.IsDefined(r.Mode)))
            throw new InvalidDataException("Invalid exploration archive.");
        var policy=new AdaptiveExploration(scope,archive.Width,archive.Height);
        foreach(var vote in archive.Votes) policy.votes.Enqueue(vote);
        foreach(var result in archive.Results) policy.results.Enqueue(result);
        return policy;
    }
}
