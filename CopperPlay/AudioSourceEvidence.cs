namespace CopperPlay;

// A component at a common pose, not a simulator ID. Coordinates and
// distances belong to this fork. A proximity contrast is not a hitbox.
public sealed record AudioSourceEvidence(int Anchor,int Field,int Colour,int X,int Y,int Through,
    double NearMax,double FarMin,int NearEvents,int FarQuiet,int Opposed,int Repeated,int Unknown,
    bool ConflictingPath)
{
    public bool Supported=>NearEvents>=2 && FarQuiet>=2 && Opposed==0 && !ConflictingPath;
    public int? ContactId {get;init;}

    internal bool Valid(InteractionAudio audio,MechanismStudy? study)
    {
        var t=audio.Trials;
        return (ContactId==null || Supported && audio.Lower && t is {Misses:0,FalseAlarms:0} &&
                study is {Verified:true,ObjectId:>0} && ContactId==study.ObjectId) &&
            Anchor>0 && Field>=2 && Field<Through && Through<audio.Onset && Through>=audio.Onset-2 &&
            X>=0 && Y>=0 && NearMax>=0 && double.IsFinite(FarMin) && FarMin-NearMax>=1 &&
            NearEvents>=0 && NearEvents<=(t?.Hits??0) && FarQuiet>=0 && FarQuiet<=(t?.Quiet??0) &&
            Opposed>=0 && Repeated>=0 && Unknown>=(t==null ? 0 : t.Unknown+t.Misses+t.FalseAlarms) &&
            (!ConflictingPath || Opposed>0) &&
            (long)NearEvents+FarQuiet+Opposed+Repeated+Unknown==
                (t==null ? 0 : t.Hits+t.Misses+t.FalseAlarms+t.Quiet+t.Unknown);
    }
}

public sealed partial class PhysicalResponseProbe
{
    // Use the same visual deadline for both sides, including silent controls.
    // Moving the deadline according to each trial's sound would leak its label.
    sealed class SourceCheck(ObjectTrack anchor,Arrival seed,int through,double near,double far)
    {
        public sealed record Approach(double Distance,ObjectTrack[] Path)
        {
            public bool Same(Approach other)=>Path.Length==other.Path.Length &&
                Path.Zip(other.Path).All(pair=>AttributionTracks.Same(pair.First,pair.Second) &&
                    pair.First.Shape==pair.Second.Shape);
        }

        readonly List<(Approach Path,bool Event)> seen=[];
        int hits,quiet,opposed,repeated,unknown;
        bool conflict;

        public AudioSourceEvidence Result(PhysicalResponseProbe[] arms,MechanismStudy? study,InteractionAudio audio)
        {
            var result=new AudioSourceEvidence(anchor.Id,seed.Field,seed.Current.Color,seed.Current.X,
                seed.Current.Y,through,near,far,hits,quiet,opposed,repeated,unknown,conflict);
            if(!result.Supported || !audio.Lower || audio.Trials is not {Misses:0,FalseAlarms:0} ||
                study is not {Verified:true,ObjectId:int id}) return result;
            // A raw component and a mechanism track must describe the same
            // measurements up to the sound. IDs are local to each branch.
            for(int i=0;i<4;i++)
            {
                var p=arms[i];
                if(seed.Bind(p) is not {} track || i==0 && track.Id!=id) return result;
                bool touched=false;
                for(int j=seed.Field;j<through;j++)
                {
                    var raw=seen[i].Path.Path[j-seed.Field];
                    var next=p.observations[j].FirstOrDefault(o=>o.Continues(track));
                    if(next==null || next.Detached || !AttributionTracks.Same(raw,next) || next.Shape!=raw.Shape)
                        return result;
                    touched|=Separation(anchor,next)<=1;
                    track=next;
                }
                if(touched!=(i>=2)) return result;
            }
            return result with {ContactId=id};
        }

        static Approach? Follow(PhysicalResponseProbe p,ObjectTrack a,Arrival start,int end)
        {
            if(p.surround.Anchor!=a || p.detections.Count<end || p.surround.Broad(start.Field-2)==null ||
                p.surround.Broad(start.Field-1)==null) return null;
            List<ObjectTrack> path=[];
            return start.Clearance(p,a,end,path,requireExpansion:false) is double d ? new(d,path.ToArray()) : null;
        }

        public Approach? Measure(PhysicalResponseProbe p)=>Follow(p,anchor,seed,through);

        public static SourceCheck? Discover(InteractionAudio audio,PhysicalResponseProbe[] arms,int gap)
        {
            if(arms[0].surround.Anchor is not {} a || arms.Any(p=>p.surround.Anchor!=a || p.width!=arms[0].width))
                return null;
            int side=audio.Lower ? 2 : 0;
            var shape=Convert.FromHexString(audio.Signature);
            var key=audio.Texture==null ? null : Convert.FromHexString(audio.Texture);
            int second=arms[side+1].sound.FirstMatch(gap-1,shape,key);
            int end=Math.Min(audio.Onset-1,second-2);
            if(end<3) return null;
            double radius=.5*Math.Sqrt((double)a.Width*a.Width+(double)a.Height*a.Height);
            SourceCheck? selected=null;
            // Bind from the most recent common pose. Several earlier seeds
            // can follow the same component. Equal distances alone never
            // collapse distinct objects, including symmetric alternatives.
            foreach(var start in Arrivals(arms,a,end,allowStationary:true))
            {
                var paths=arms.Select(p=>Follow(p,a,start,end)).ToArray();
                if(paths.Any(p=>p==null)) continue;
                double near=Math.Max(paths[side]!.Distance,paths[side+1]!.Distance);
                double far=Math.Min(paths[2-side]!.Distance,paths[3-side]!.Distance);
                if(near>radius || far-near<1) continue;
                if(selected!=null)
                {
                    if(paths.Where((p,i)=>!AttributionTracks.Same(p!.Path[^1],selected.seen[i].Path.Path[^1])).Any())
                        return null;
                    continue;
                }
                selected=new(a,start,end,near,far);
                for(int i=0;i<4;i++) selected.seen.Add((paths[i]!,i/2==side/2));
            }
            return selected;
        }

        public void Observe(Approach? path,int recognized)
        {
            bool heard=recognized>0;
            if(path==null || heard && recognized-1<=through) {unknown++;return;}
            // Even in the undecided band, matching images with opposite
            // sound and indicator outcomes disprove visual sufficiency.
            var prior=seen.Where(s=>s.Path.Same(path)).ToArray();
            if(prior.Any(s=>s.Event==heard)) {repeated++;return;}
            seen.Add((path,heard));
            if(prior.Length>0)
            {
                conflict=true;
                opposed++;
                return;
            }
            if(path.Distance<=near)
            {
                if(heard) hits++; else opposed++;
            }
            else if(path.Distance>=far)
            {
                if(heard) opposed++; else quiet++;
            }
            else unknown++;
        }
    }
}
