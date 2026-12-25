namespace CopperPlay;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ContactRelation>))]
public enum ContactRelation { Unresolved, SharedObject, SeparateMotion }

public sealed record ContactStructure(ContactRelation Relation,bool OnTarget,int RootId,int PartId,
    int Field,int Observations,int JointChanges,int IndependentOffsets,string Reason)
{
    public int[] ChangeFields {get;init;}=[];
}

public static partial class ObjectAttribution
{
    // Match the exact pair across both arms. Distances are relative to the
    // other component, so scrolling the entire scene cannot establish a link.
    static ContactStructure? Disambiguate(AttributionTrial trial,AttributionTracks tracks,
        int index,List<Contact> hits)
    {
        if(hits.Count!=2 || hits[0].Time!=hits[1].Time || hits[0].Gain!=hits[1].Gain) return null;
        bool targets=hits[0].Responder.Id==hits[1].Responder.Id;
        if(!targets && hits[0].Target.Id!=hits[1].Target.Id) return null;
        ObjectTrack Part(Contact h)=>targets ? h.Target : h.Responder;
        var a=Part(hits[0]);var b=Part(hits[1]);
        if((long)a.Width*a.Height<(long)b.Width*b.Height) (a,b)=(b,a);
        var first=tracks.Bindings.Single(t=>t.Track.Id==a.Id);
        var second=tracks.Bindings.Single(t=>t.Track.Id==b.Id);
        int hit=hits[0].Time,observations=0,changes=0;
        HashSet<(int,int,int,int)> offsets=[];
        HashSet<int> fields=[];
        ContactStructure Result(ContactRelation relation,string why)=>
            new(relation,targets,a.Id,b.Id,hit,observations,changes,offsets.Count,why) {ChangeFields=fields.Order().ToArray()};

        // Recover the measured lead-in before the common anchor. An ID is
        // meaningful only within its own path. Never match across a gap.
        (ObjectTrack A,ObjectTrack B)? Read(int path,int k)
        {
            var list=k<0 ? trial.Origin : trial.Paths[path][k].Objects;
            var x=list.FirstOrDefault(o=>o.Missing==0 && o.Id==first.Local[path]);
            var y=list.FirstOrDefault(o=>o.Missing==0 && o.Id==second.Local[path]);
            if(x==null || y==null || (x.FirstColor??x.Color)!=(a.FirstColor??a.Color) ||
                (y.FirstColor??y.Color)!=(b.FirstColor??b.Color)) return null;
            return (x,y);
        }
        int start=Math.Max(first.Start,second.Start)-1;
        while(start>=0 && Read(index,start-1)!=null && Read(index+1,start-1)!=null) start--;
        bool nested=true,consistent=true,early=false,diverged=false,separated=false;
        var forward=new Dictionary<Appearance,Appearance>();
        var inverse=new Dictionary<Appearance,Appearance>();
        Appearance?[] previous=[null,null],insets=[null,null];
        int[] transitions=[0,0];
        for(int k=start;k<trial.Times.Length && (k<0 || trial.Times[k]<=hits[0].Onset);k++)
        {
            int time=k<0 ? 0 : trial.Times[k];
            if(Read(index,k) is not {} left || Read(index+1,k) is not {} right)
            {
                if(time<=hit || nested) return Result(ContactRelation.Unresolved,"incomplete component history");
                break;
            }
            observations++;
            void Record(ObjectTrack x,ObjectTrack y,int arm)
            {
                nested&=Nested(x,y);
                var outer=Appearance.Of(x);var inner=Appearance.Of(y);
                if(forward.TryGetValue(outer,out var detail) && detail!=inner ||
                   inverse.TryGetValue(inner,out var body) && body!=outer) consistent=false;
                forward[outer]=inner;inverse[inner]=outer;
                if(previous[arm] is {} old && old!=outer && insets[arm]!=inner)
                {
                    transitions[arm]++;
                    changes++;
                    fields.Add(time);
                    if(time<hit) early=true;
                }
                previous[arm]=outer;
                insets[arm]=inner;
            }
            Record(left.A,left.B,0);
            Record(right.A,right.B,1);
            diverged|=previous[0]!=previous[1];
            if(time<hit && Gap(left.A,left.B)>=1.25 && Gap(right.A,right.B)>=1.25)
                separated=true;
            int x=left.A.X-left.B.X,y=left.A.Y-left.B.Y;
            int u=right.A.X-right.B.X,v=right.A.Y-right.B.Y;
            // Require distinct configurations, not duplicate displayed frames.
            if(Math.Abs(x-u)>=Math.Max(3,Math.Min(left.A.Width,left.B.Width)*.1) ||
               Math.Abs(y-v)>=Math.Max(3,Math.Min(left.A.Height,left.B.Height)*.1))
                offsets.Add((x,y,u,v));
        }
        if(separated && offsets.Count>=2)
            return Result(ContactRelation.SeparateMotion,"separation and differential movement");
        if(nested && consistent && early && diverged && transitions.Min()>=2 &&
           forward.Count>=2 && offsets.Count==0)
            return Result(ContactRelation.SharedObject,"nested components with coupled appearance changes");
        return Result(ContactRelation.Unresolved,"insufficient independent component evidence");
    }

    readonly record struct Appearance(int Color,int Width,int Height,int Area,ushort Shape)
    {
        public static Appearance Of(ObjectTrack o)=>new(o.Color,o.Width,o.Height,o.Area,o.Shape);
    }
}
