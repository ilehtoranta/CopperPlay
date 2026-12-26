namespace CopperPlay;

public static partial class ObjectAttribution
{
    // At a delayed onset the tracker can lose one component before it
    // returns. Prove separation without choosing an identity for a fragment.
    // This is a terminal clearance check only, never a contact or a new track.
    static bool DelayedClearance(EncounterSample[] path,EncounterSample raw,int index,
        ObjectTrack prior,ObjectTrack other,ObjectTrack current)
    {
        if(prior.Samples<3 || raw.ClearanceDetections is not {Length:>0} parts ||
           path[index].Groups.Any(g=>g.SplitFrom?.Id==prior.Id || g.SplitFrom?.Id==other.Id)) return false;
        ObjectTrack? back=null,peer=null;
        for(int k=index+1;k<path.Length && k<=index+3;k++)
        {
            back=path[k].Objects.FirstOrDefault(o=>o.Missing==0 && o.Id==prior.Id);
            if(back==null) continue;
            peer=path[k].Objects.FirstOrDefault(o=>o.Continues(current));
            break;
        }
        if(peer==null || back==null || back.Color!=prior.Color || back.Samples<=prior.Samples ||
           !back.Continues(prior) || !Compatible(back) || !StillApart(prior,other,back,peer)) return false;

        bool Compatible(ObjectTrack part)
        {
            double sx=(double)part.Width/prior.Width,sy=(double)part.Height/prior.Height;
            return sx is >=.4 and <=2 && sy is >=.4 and <=2 &&
                part.Area>=prior.Area*.3 && part.Area<=prior.Area*3d &&
                Math.Abs(part.X-prior.X)<=Math.Max(4,prior.Width*.5) &&
                Math.Abs(part.Y-prior.Y)<=Math.Max(4,prior.Height*.5) &&
                System.Numerics.BitOperations.PopCount((uint)(prior.Shape^part.Shape))<=5;
        }

        bool supported=false;
        foreach(var part in parts)
        {
            if(part.Color!=prior.Color || part.Missing!=0) continue;
            // Include even already assigned and split regions in the veto.
            // A nearby ambiguous alternative must also clear the other body.
            if(Math.Abs(part.X-prior.X)>Math.Max(8,prior.Width) ||
               Math.Abs(part.Y-prior.Y)>Math.Max(8,prior.Height*2)) continue;
            if(!StillApart(prior,other,part,current) || !StillApart(part,current,back,peer)) return false;
            if(part.Detached || part.RecoveryOnly || !Compatible(part)) continue;
            bool Assigned(ObjectTrack t)=>t.Missing==0 && t.Color==part.Color && t.X==part.X &&
                t.Y==part.Y && t.Width==part.Width && t.Height==part.Height && t.Area==part.Area;
            if(!raw.Objects.Any(Assigned) && !raw.Additional.Any(Assigned)) supported=true;
        }
        return supported;
    }
}
