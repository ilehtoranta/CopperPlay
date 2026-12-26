namespace CopperPlay;

public static partial class ObjectAttribution
{
    // A connected colour component can be just one part of an animated
    // object. Require one enclosing component and a repeatable joint change
    // of appearance *before* contact. Common translation alone is weak
    // evidence since unrelated objects also scroll together.
    static bool Nested(ObjectTrack outer,ObjectTrack inner)
    {
        if(outer.Color==inner.Color || outer.Width<inner.Width || outer.Height<inner.Height ||
            (long)outer.Area+inner.Area>(long)outer.Width*outer.Height) return false;
        return 2L*Math.Abs((long)outer.X-inner.X)+inner.Width<=outer.Width+2L &&
               2L*Math.Abs((long)outer.Y-inner.Y)+inner.Height<=outer.Height+2L;
    }

    static bool JointAnimation(AttributionTracks tracks,int[] times,ObjectTrack body,
        ObjectTrack part,int firstContact,int secondContact,bool timingVerified)
    {
        if(!Nested(body,part)) return false;
        int start=tracks.Bindings.Where(b=>b.Track.Id==body.Id || b.Track.Id==part.Id).Max(b=>b.Start);
        static (int,int,int,int,ushort) State(ObjectTrack t)=>(t.Color,t.Width,t.Height,t.Area,t.Shape);
        var normal=State(body);
        var detail=State(part);
        var states=new Dictionary<(int,int,int,int,ushort),(int,int,int,int,ushort)> {[normal]=detail};
        var inverse=new Dictionary<(int,int,int,int,ushort),(int,int,int,int,ushort)> {[detail]=normal};
        HashSet<int> first=[],second=[];
        for(int p=0;p<4;p++)
        {
            int contact=p<2 ? firstContact : secondContact;
            var path=tracks.Paths[p];
            bool changed=false;
            for(int i=start;i<times.Length && times[i]<=contact;i++)
            {
                var a=path[i].Objects.FirstOrDefault(o=>o.Continues(body));
                var b=path[i].Objects.FirstOrDefault(o=>o.Continues(part));
                if(a==null || b==null || !Nested(a,b)) return false;
                var shape=State(a);
                var inset=State(b);
                if(states.TryGetValue(shape,out var expected) && expected!=inset ||
                   inverse.TryGetValue(inset,out var parent) && parent!=shape) return false;
                states[shape]=inset;
                inverse[inset]=shape;
                bool next=shape!=normal;
                if(next && !changed && times[i]<contact)
                    (p<2 ? first : second).Add(times[i]);
                changed=next;
            }
        }
        // Identical prefixes replayed twice are not independent support.
        return timingVerified || first.Any(a=>second.Any(b=>a!=b));
    }

    static int[] Members(IEnumerable<Contact> contacts,bool targets)=>contacts
        .Select(c=>targets ? c.Target.Id : c.Responder.Id).Distinct().Order().ToArray();

    static bool Consolidate(List<Contact> first,List<Contact> second,AttributionTracks tracks,int[] times,
        ContactStructure? primary,ContactStructure? repeat)
    {
        if(first.Count<2 || second.Count!=first.Count) return false;
        static bool Simultaneous(List<Contact> hits)=>hits.All(c=>c.Time==hits[0].Time && c.Gain==hits[0].Gain);
        if(!Simultaneous(first) || !Simultaneous(second)) return false;
        var targets=Members(first,true);
        var responders=Members(first,false);
        if(targets.Length!=1 && responders.Length!=1 ||
            !targets.SequenceEqual(Members(second,true)) || !responders.SequenceEqual(Members(second,false)))
            return false;
        bool groupTargets=targets.Length>1;
        ObjectTrack Member(Contact c)=>groupTargets ? c.Target : c.Responder;
        var components=first.Select(Member).OrderByDescending(o=>(long)o.Width*o.Height).ToArray();
        var body=components[0];
        bool Linked(ContactStructure? evidence)=>evidence is {Relation:ContactRelation.SharedObject} &&
            evidence.OnTarget==groupTargets && evidence.RootId==body.Id && evidence.PartId==components[1].Id;
        bool replicated=Linked(primary) && Linked(repeat) &&
            !primary!.ChangeFields.SequenceEqual(repeat!.ChangeFields);
        if(components.Sum(c=>(long)c.Area)>(long)body.Width*body.Height ||
           primary?.Relation==ContactRelation.SeparateMotion || repeat?.Relation==ContactRelation.SeparateMotion ||
           components.Skip(1).Any(c=>!JointAnimation(tracks,times,body,c,
               replicated ? first[0].Onset : first[0].Time,
               replicated ? second[0].Onset : second[0].Time,replicated)))
            return false;
        // Put the enclosing track first and retain every raw candidate for audit.
        foreach(var list in new[]{first,second})
        {
            int i=list.FindIndex(c=>Member(c).Id==body.Id);
            (list[0],list[i])=(list[i],list[0]);
        }
        return true;
    }
}