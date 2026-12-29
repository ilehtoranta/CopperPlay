namespace CopperPlay;

public enum PassageClue { Gap, Wall, Frontier, Object }
public enum PassageOutcome { Inconclusive, NoOpening, Opened }

// Origin identifies an exact restorable checkpoint, including inventory.
// Point and Camera are in world pixels. Focus is relative to the viewport.
public sealed record PassageSite(string Origin,PixelPoint Camera,PixelPoint Point,PassageClue Clue,
    int Direction,string Pattern,double Score);
public sealed record PassageProbe(PassageSite Site,InputSegment[] Inputs);
public sealed record PassageSample(int Field,int[] Pixels,PixelPoint? Focus);
public sealed record PassageTrace(string Origin,bool Safe,PassageSample[] Samples);
public sealed record PassageTrial(PassageProbe Probe,PassageOutcome Outcome,PixelPoint? Opening);
public sealed record PassageArchive(int Version,string Scope,string Map,int Width,int Height,PassageTrial[] Trials);

/// <summary>Optional local experiments in a registered, fixed-scale area.
/// The host supplies private simulations and owns checkpoint acceptance.</summary>
public sealed class PassageDiscovery
{
    readonly List<PassageTrial> trials=[];
    readonly HashSet<(string,string)> tried=[];
    readonly HashSet<string> controls;
    readonly string scope,map;
    readonly int width,height;
    public long Fields { get; private set; }
    public IEnumerable<PassageTrial> Trials=>trials.Select(Copy);

    public PassageDiscovery(string scope,string map,int width,int height,IEnumerable<string> controls)
    {
        if(!GameMemoryScope.Valid(scope) || string.IsNullOrWhiteSpace(map) ||
            width<64 || height<64 || (long)width*height>8_000_000)
            throw new ArgumentException("Expected a scoped 2D viewport.");
        this.controls=new(controls,StringComparer.Ordinal);
        if(this.controls.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException(nameof(controls));
        (this.scope,this.map,this.width,this.height)=(scope,map,width,height);
    }

    // Share of the next search budget. Back off in barren areas, and
    // restart only when new checkpoints or new evidence are available.
    public double Share(ExplorationMode mode)
    {
        if(mode!=ExplorationMode.Spatial) return 0;
        int misses=trials.AsEnumerable().Reverse().TakeWhile(t=>t.Outcome!=PassageOutcome.Opened).Count();
        double initial=trials.Count==misses ? .05 : .15;
        return initial/(1+misses/3);
    }

    static bool Edge(int[] p,int i,int w)=>p[i]!=AutoMapper.Masked &&
        p[i+1]!=AutoMapper.Masked && p[i+w]!=AutoMapper.Masked && (p[i]!=p[i+1] || p[i]!=p[i+w]);

    // Look for open columns between textured banks and tall textured
    // faces against open space. These are hypotheses, never collision data.
    public PassageSite[] Scan(ExplorationMode mode,string origin,PixelPoint camera,
        int[] pixels,PixelPoint focus,PixelPoint motion)
    {
        if(mode!=ExplorationMode.Spatial) return [];
        if(string.IsNullOrWhiteSpace(origin) || pixels.Length!=width*height || !Inside(focus))
            throw new ArgumentException("Invalid checkpoint.");
        var sites=new List<PassageSite>();
        int step=Math.Max(2,Math.Min(width,height)/64);
        int half=width/12;
        void Offer(int x,int y,int dx,PassageClue clue,double score)
        {
            // A small local texture signature transfers priority between
            // similar surfaces without transferring replay evidence.
            int sx=Math.Clamp(x+dx*half,4,width-5),sy=Math.Clamp(y,4,height-5);
            string pattern=ObjectDiscovery.Patch(pixels,width,new(sx,sy),9,9)!;
            var point=new PixelPoint(checked(camera.X+x),checked(camera.Y+y));
            sites.Add(new(origin,camera,point,clue,dx,pattern,score));
        }
        // Prefer releasing the controls over a gap when descending.
        if(motion.Y>0)
        {
            double best=0;
            int cx=0,cy=0;
            int coast=focus.X+(int)Math.Clamp((long)motion.X*2/3,-half,half);
            for(int y=focus.Y+height/8;y<height-step;y+=step)
            {
                int row=y*width;
                int left=Math.Clamp(coast,0,width-2),right=left;
                bool Clear(int x)=>pixels[row+x]!=AutoMapper.Masked && !Edge(pixels,row+x,width);
                while(left>0 && Clear(left))left--;
                while(right<width-2 && Clear(right))right++;
                if(right-left<width/14 || right-left>width/4 || left<half || right+half>=width-1)continue;
                int a=0,b=0;
                for(int v=0;v<step;v++)
                for(int u=0;u<half;u++)
                {
                    if(Edge(pixels,row+v*width+left-u,width))a++;
                    if(Edge(pixels,row+v*width+right+u,width))b++;
                }
                double density=(double)Math.Min(a,b)/(step*half);
                int center=(left+right)/2;
                double score=density-Math.Abs(coast-center)/(double)half*.35-(right-left)*.5/width;
                if(score>best){best=score;cx=center;cy=y;}
            }
            if(best>.32)Offer(cx,cy,motion.X<0?-1:1,PassageClue.Gap,best);
        }
        foreach(int sign in new[]{-1,1})
        {
            if((long)motion.X*sign<0)continue;
            double best=0;
            int wall=0;
            for(int dist=half;dist<=width/3;dist+=step)
            {
                int x=focus.X+sign*dist;
                if(x-half<0 || x+half>=width-1)continue;
                int blocks=0,all=0,contrast=0;
                for(int y=0;y+step<height;y+=step)
                {
                    int inner=0,outer=0;
                    for(int u=1;u<=half;u++)
                    {
                        if(Edge(pixels,y*width+x+sign*u,width))inner++;
                        if(Edge(pixels,y*width+x-sign*u,width))outer++;
                    }
                    if(inner>half*.43 && outer<half*.20)blocks++;
                    contrast+=inner-outer;
                    all++;
                }
                double score=((double)blocks+.05*contrast/half)/all;
                if(score>best){best=score;wall=x;}
            }
            if(best>.54)Offer(wall,focus.Y,sign,PassageClue.Wall,best);
        }
        return [..sites];
    }

    // Let existing object and navigation evidence prioritize nearby sites.
    // The host chooses the actual actions for these hypotheses.
    public IEnumerable<PassageSite> MapClues(ExplorationMode mode,string origin,PixelPoint camera,
        PixelPoint focus,int[] pixels,WorldCoverage world,ObjectStudy? objects=null)
    {
        if(mode!=ExplorationMode.Spatial)yield break;
        if(world.Scope!=scope || world.Map!=map || world.Width!=width || world.Height!=height ||
            objects!=null && (objects.Scope!=scope || objects.Map!=map ||
                objects.Width!=width || objects.Height!=height) ||
            pixels.Length!=width*height || !Inside(focus) || string.IsNullOrWhiteSpace(origin))
            throw new ArgumentException("Mismatched discovery observations.");
        bool Visible(PixelPoint p)=>(ulong)((long)p.X-camera.X)<(uint)width &&
            (ulong)((long)p.Y-camera.Y)<(uint)height;
        int Side(PixelPoint p)=>(long)p.X-camera.X<focus.X?-1:1;
        int size=world.CellSize;
        foreach(var f in world.Frontiers().Where(f=>f.Visible).DistinctBy(f=>f.Toward))
        {
            long x=(long)f.Toward.X*size+size/2,y=(long)f.Toward.Y*size+size/2;
            if(x<int.MinValue || x>int.MaxValue || y<int.MinValue || y>int.MaxValue)continue;
            var point=new PixelPoint((int)x,(int)y);
            if(!Visible(point))continue;
            var local=new PixelPoint(point.X-camera.X,point.Y-camera.Y);
            if(ObjectDiscovery.Patch(pixels,width,local,9,9) is {} pattern)
                yield return new(origin,camera,point,PassageClue.Frontier,Side(point),pattern,.1);
        }
        if(objects==null)yield break;
        foreach(var site in objects.Sites)
        {
            var patch=site.World;
            if(!Visible(patch.Position) || site.Sightings<2 && site.Links==0)continue;
            var local=new PixelPoint(patch.Position.X-camera.X,patch.Position.Y-camera.Y);
            if(ObjectDiscovery.Patch(pixels,width,local,patch.Width,patch.Height)!=patch.Shape)continue;
            yield return new(origin,camera,patch.Position,PassageClue.Object,Side(patch.Position),
                patch.Shape,site.Links>0 ? .6 : .25);
        }
    }

    public static IEnumerable<InputSegment[]> PlatformMoves(PassageSite site,string left,string right,
        string jump,int hold,int jumpFields,int settle,string? down=null,string? use=null)
    {
        if(hold is <2 or >InputMacro.MaxDuration || jumpFields<1 || jumpFields>=hold ||
            settle is <1 or >InputMacro.MaxDuration)throw new ArgumentException("Invalid probe timings.");
        string forward=site.Direction>0 ? right : left,back=site.Direction>0 ? left : right;
        InputSegment Move(int fields,params string[] held)=>new(held,fields,0,0);
        if(site.Clue==PassageClue.Gap)
        {
            foreach(var side in new[]{back,forward})
                yield return [Move(settle),Move(jumpFields,side,jump),Move(hold-jumpFields,side)];
            yield return [Move(settle),Move(hold,back)];
        }
        else
        {
            yield return [Move(hold,forward)];
            yield return [Move(jumpFields,forward,jump),Move(hold-jumpFields,forward)];
        }
        if(down!=null)yield return [Move(jumpFields,down),Move(hold-jumpFields,forward)];
        if(use!=null)yield return [Move(jumpFields,use),Move(hold-jumpFields,forward)];
    }

    // Reserve a share of the cumulative field budget. Never take a
    // partial trial or infer the current game mode from the title.
    public PassageTrial? Step(AdaptiveExploration policy,int totalFields,IEnumerable<PassageSite> sites,
        Func<PassageSite,IEnumerable<InputSegment[]>> menu,
        Func<string,InputSegment[],PassageTrace> simulate,CancellationToken cancel=default)
    {
        if(policy.Scope!=scope || policy.Width!=width || policy.Height!=height || totalFields<0)
            throw new ArgumentException("Mismatched policy or budget.");
        var mode=policy.Mode;
        long limit=(long)(totalFields*Share(mode));
        if(Fields>=limit)return null;
        cancel.ThrowIfCancellationRequested();
        var probe=Rank(mode,sites,menu).FirstOrDefault(p=>Fields+4*p.Inputs.Sum(i=>i.Fields)<=limit);
        return probe==null ? null : Test(mode,probe,limit,simulate,cancel);
    }

    // Feed the planner only proposals from the exact restored origin.
    // It still has to verify safety, progress and the neutral observation tail.
    public IEnumerable<CheckpointMove> Suggestions(string origin,int tail)
    {
        if(tail is <1 or >InputMacro.MaxDuration)throw new ArgumentOutOfRangeException(nameof(tail));
        foreach(var trial in trials.Where(t=>t.Outcome==PassageOutcome.Opened && t.Probe.Site.Origin==origin))
        {
            var plan=TransitionPlans.Copy(trial.Probe.Inputs);
            if(plan.Length<InputMacro.MaxSegments)
                yield return new("passage",[],[..plan,new InputSegment([],tail,0,0)]);
        }
    }

    public IEnumerable<PassageProbe> Rank(ExplorationMode mode,IEnumerable<PassageSite> sites,
        Func<PassageSite,IEnumerable<InputSegment[]>> menu)
    {
        if(mode!=ExplorationMode.Spatial)yield break;
        var choices=new List<(PassageProbe Probe,double Score)>();
        foreach(var site in sites)
        {
            Validate(site);
            if(trials.Any(t=>t.Outcome==PassageOutcome.Opened && Nearby(t.Probe.Site,site)))continue;
            // Similarity changes priority only. A successful input may
            // be unavailable to a different character or inventory.
            var learned=trials.Where(t=>t.Outcome==PassageOutcome.Opened &&
                t.Probe.Site.Clue==site.Clue && site.Direction==t.Probe.Site.Direction &&
                site.Pattern==t.Probe.Site.Pattern).Select(t=>CheckpointPlanner.Key(t.Probe.Inputs)).ToHashSet();
            int priority=0;
            foreach(var inputs in menu(site))
            {
                var probe=new PassageProbe(site,inputs);
                Validate(probe);
                double score=site.Score+(learned.Contains(CheckpointPlanner.Key(inputs))?1:0)-priority++*.25
                    -trials.Count(t=>Nearby(t.Probe.Site,site))*.15;
                if(!tried.Contains(Key(probe)))choices.Add((Copy(probe),score));
            }
        }
        foreach(var choice in choices.OrderByDescending(c=>c.Score).DistinctBy(c=>Key(c.Probe)))yield return choice.Probe;
    }

    bool Nearby(PassageSite a,PassageSite b)=>a.Clue==b.Clue &&
        Math.Abs((long)a.Point.X-b.Point.X)<width/4 && Math.Abs((long)a.Point.Y-b.Point.Y)<height/2;

    bool Inside(PixelPoint p)=>(uint)p.X<width && (uint)p.Y<height;
    void Validate(PassageSite site)
    {
        if(site==null || site.Camera==null || site.Point==null || string.IsNullOrWhiteSpace(site.Origin) ||
            string.IsNullOrWhiteSpace(site.Pattern) || !Enum.IsDefined(site.Clue) ||
            !double.IsFinite(site.Score) || site.Direction is not (-1 or 1))
            throw new ArgumentException("Invalid passage site.");
    }
    void Validate(PassageProbe probe)
    {
        Validate(probe.Site);
        if(!InputMacro.Valid(probe.Inputs,controls,InputMacro.MaxSegments,int.MaxValue) ||
            !probe.Inputs.Any(s=>s.Held.Length!=0 || s.X!=0 || s.Y!=0))
            throw new ArgumentException("Expected an active probe.");
    }
    static (string,string) Key(PassageProbe p)=>(p.Site.Origin,CheckpointPlanner.Key(p.Inputs));
    static PassageProbe Copy(PassageProbe p)=>p with {Inputs=TransitionPlans.Copy(p.Inputs)};
    static PassageTrial Copy(PassageTrial t)=>t with {Probe=Copy(t.Probe)};

    // Four matched runs. The budget counts all four, including the neutral
    // control. Interrupted or divergent trials never become negative evidence.
    public PassageTrial? Test(ExplorationMode mode,PassageProbe probe,long fieldLimit,
        Func<string,InputSegment[],PassageTrace> simulate,CancellationToken cancel=default)
    {
        if(mode!=ExplorationMode.Spatial)return null;
        Validate(probe);
        var plan=Copy(probe);
        int duration=plan.Inputs.Sum(s=>s.Fields);
        if(tried.Contains(Key(plan)) || fieldLimit<Fields+4*duration)return null;
        var neutral=plan.Inputs.Select(s=>new InputSegment([],s.Fields,0,0)).ToArray();
        PassageTrace Run(InputSegment[] expected)
        {
            cancel.ThrowIfCancellationRequested();
            var sent=TransitionPlans.Copy(expected);
            var t=simulate(plan.Site.Origin,sent);
            cancel.ThrowIfCancellationRequested();
            if(t==null || t.Origin!=plan.Site.Origin || !TransitionPlans.Unchanged(expected,sent) ||
                t.Samples is not {Length:>=3} || t.Samples.Any(s=>s==null || s.Pixels?.Length!=width*height ||
                    s.Focus is {} p && !Inside(p)) || t.Samples[0].Field!=0 || t.Samples[^1].Field!=duration ||
                t.Samples.Zip(t.Samples.Skip(1)).Any(p=>p.First.Field>=p.Second.Field))
                throw new InvalidDataException("Invalid passage simulation.");
            return t with { Samples=t.Samples.Select(s=>s with {Pixels=[..s.Pixels]}).ToArray() };
        }
        void Replay(PassageTrace a,PassageTrace b)
        {
            if(a.Safe!=b.Safe || a.Samples.Length!=b.Samples.Length ||
                a.Samples.Zip(b.Samples).Any(p=>p.First.Focus!=p.Second.Focus ||
                    p.First.Field!=p.Second.Field || !p.First.Pixels.AsSpan().SequenceEqual(p.Second.Pixels)))
                throw new InvalidDataException("Non-reproducible passage trial.");
        }
        var idle=Run(neutral);
        var action=Run(plan.Inputs);
        if(!idle.Samples[0].Pixels.AsSpan().SequenceEqual(action.Samples[0].Pixels) ||
            !idle.Samples.Select(s=>s.Field).SequenceEqual(action.Samples.Select(s=>s.Field)))
            throw new InvalidDataException("Mismatched checkpoints or sampling.");
        Replay(idle,Run(neutral));
        Replay(action,Run(plan.Inputs));
        var result=Evaluate(plan,idle,action);
        Record(result);
        return Copy(result);
    }

    PassageTrial Evaluate(PassageProbe probe,PassageTrace idle,PassageTrace active)
    {
        var unknown=new PassageTrial(probe,PassageOutcome.Inconclusive,null);
        if(!idle.Safe || !active.Safe || active.Samples.Any(s=>s.Focus==null))return unknown;
        var matcher=new ScrollMatcher(width,height);
        PixelPoint here=new(0,0),there=here;
        PixelPoint? opened=null;
        for(int i=1;i<active.Samples.Length;i++)
        {
            var a=active.Samples[i];
            var b=idle.Samples[i];
            var before=active.Samples[i-1];
            var passive=idle.Samples[i-1];
            if(matcher.Shift(before.Pixels,a.Pixels) is not {} step ||
                matcher.Shift(passive.Pixels,b.Pixels) is not {} drift)return unknown;
            here=new(here.X+step.X,here.Y+step.Y);
            there=new(there.X+drift.X,there.Y+drift.Y);
            if(i<2)continue;
            var focus=a.Focus!;
            var actor=new PixelPoint(here.X+focus.X,here.Y+focus.Y);
            // Around the actor, look for a broad, persistent replacement
            // of texture still present in the time-matched control. Sample
            // beyond the sprite itself to reject ordinary actor animation.
            int r=Math.Max(4,Math.Min(width,height)/10);
            int changed=0,texture=0,valid=0;
            for(int y=focus.Y-r;y<=focus.Y+r;y++)
            for(int x=focus.X-r;x<=focus.X+r;x++)
            {
                if(Math.Abs(x-focus.X)<r/2 && Math.Abs(y-focus.Y)<r*2/3)continue;
                int u=x+here.X-there.X,v=y+here.Y-there.Y;
                bool In(int px,int py)=>(uint)px<width-1 && (uint)py<height-1;
                if(!In(x,y)||!In(u,v)||!In(x+step.X,y+step.Y)||!In(u+drift.X,v+drift.Y))continue;
                int ia=y*width+x,ib=v*width+u;
                int p=a.Pixels[ia],q=b.Pixels[ib];
                if(p==AutoMapper.Masked || q==AutoMapper.Masked)continue;
                valid++;
                if(Edge(b.Pixels,ib,width))texture++;
                if(p!=q && q==passive.Pixels[ib+drift.Y*width+drift.X] &&
                    p==before.Pixels[ia+step.Y*width+step.X])changed++;
            }
            if(valid<r*r || texture<valid*.25 || changed<valid*.28)continue;
            opened??=actor;
            if(Math.Max(Math.Abs(actor.X-opened.X),Math.Abs(actor.Y-opened.Y))>=r*3/2)
            {
                var c=probe.Site.Camera;
                return new(probe,PassageOutcome.Opened,new(checked(c.X+opened.X),checked(c.Y+opened.Y)));
            }
        }
        return new(probe,PassageOutcome.NoOpening,null);
    }

    void Record(PassageTrial trial)
    {
        if(trial?.Probe==null)throw new InvalidDataException("Missing passage probe.");
        Validate(trial.Probe);
        if(!Enum.IsDefined(trial.Outcome) || (trial.Outcome==PassageOutcome.Opened)!=(trial.Opening!=null) ||
            !tried.Add(Key(trial.Probe)))throw new InvalidDataException("Invalid or duplicate passage trial.");
        Fields+=4*trial.Probe.Inputs.Sum(i=>i.Fields);
        trials.Add(Copy(trial));
    }

    public PassageArchive Save()=>new(1,scope,map,width,height,[..Trials]);
    public static PassageDiscovery Restore(string scope,string map,IEnumerable<string> controls,PassageArchive data)
    {
        if(data is not {Version:1,Trials:not null} || data.Scope!=scope || data.Map!=map)
            throw new InvalidDataException("Mismatched passage archive.");
        var study=new PassageDiscovery(scope,map,data.Width,data.Height,controls);
        foreach(var trial in data.Trials)study.Record(trial);
        return study;
    }
}
