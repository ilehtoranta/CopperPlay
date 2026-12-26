namespace CopperPlay;

public static partial class ObjectAttribution
{
    // At a proposed first touch, check the raw components on both sides
    // of the transition. A tracked ID can jump onto a neighbour that was
    // already touching, even when the neighbour never received its own ID.
    // Alternative matches can veto attribution, never create a new track.
    static bool ExistingOverlap(EncounterSample[] path,int k,ObjectTrack p,ObjectTrack q,
        ObjectTrack a,ObjectTrack b)
    {
        if(Gap(a,b)>1 || path[k-1].ClearanceDetections is not {} before ||
           path[k].ClearanceDetections is not {} after) return false;

        // Compare displacement in component widths/heights and symmetric
        // changes in scale so that a wide region has little tolerance for
        // movement across its thin axis.
        static double Cost(ObjectTrack x,ObjectTrack y)
        {
            double dx=2d*(x.X-y.X)/(x.Width+y.Width),dy=2d*(x.Y-y.Y)/(x.Height+y.Height);
            double dw=Math.Log((double)x.Width/y.Width),dh=Math.Log((double)x.Height/y.Height);
            return dx*dx+dy*dy+dw*dw+dh*dh;
        }

        static bool Same(ObjectTrack x,ObjectTrack y)=>x.Color==y.Color && x.X==y.X && x.Y==y.Y &&
            x.Width==y.Width && x.Height==y.Height && x.Area==y.Area;

        static ObjectTrack? Alternative(ObjectTrack from,ObjectTrack assigned,ObjectTrack peer,
            ObjectTrack[] parts,double limit)
        {
            ObjectTrack? best=null;
            bool observed=false,tied=false;
            foreach(var part in parts)
            {
                if(part.Color!=from.Color || part.Missing!=0 || part.Detached) continue;
                if(Same(part,assigned))
                {
                    observed=true;
                    continue;
                }
                if(Same(part,peer) || Gap(from,part)>1 || Gap(assigned,part)<1) continue;
                double cost=Cost(from,part);
                if(cost==limit && best!=null) tied=true;
                if(cost>=limit) continue;
                best=part;
                limit=cost;
                tied=false;
            }
            return observed && !tied ? best : null;
        }

        (ObjectTrack Prior,ObjectTrack Next) Compare(ObjectTrack old,ObjectTrack current,
            ObjectTrack oldPeer,ObjectTrack currentPeer)
        {
            // Require a large discontinuity and a substantially better
            // continuation in BOTH directions, not just a nearby distractor.
            double cost=Cost(old,current);
            double limit=Math.Min(2,cost*.6);
            if(old.Color==current.Color && cost>=1 &&
               Alternative(old,current,currentPeer,after,limit) is {} next &&
               Alternative(current,old,oldPeer,before,limit) is {} prior) return (prior,next);
            return (old,current);
        }

        var first=Compare(p,a,q,b);
        var second=Compare(q,b,p,a);
        return (first.Prior!=p || second.Prior!=q) && !Same(first.Prior,second.Prior) &&
            Gap(first.Prior,second.Prior)<=1 && Gap(first.Next,second.Next)>=1.25;
    }
}
