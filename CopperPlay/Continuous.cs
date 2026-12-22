namespace CopperPlay;

// The host provides compatible combinations. A channel can be shared by
// several combinations, but the planner never synthesizes raw device inputs.
public sealed record Hold(int Fields,string[] Channels);
public sealed record ControlWindow(int Duration,double Priority,string Mode);

public sealed partial class EpisodeSearch<T>
{
    public ControlWindow Window(int index,string control,string target,string[] channels,int pulse,int limit)
    {
        if(pulse<1 || limit<pulse || limit>int.MaxValue/4 || channels.Length==0)
            throw new ArgumentOutOfRangeException(nameof(limit));
        var n=Positions[index];
        if(n.Result.SceneChange || n.Review!=null) return new(pulse,0,"probe");
        var prev=n.Action?.Hold;
        bool same=prev!=null && n.Action!.Control==control && n.Action.Target==target;
        bool overlap=prev!=null && prev.Channels.Intersect(channels).Any();
        bool responsive=n.Effects.Length>0;
        int duration=Math.Min(limit,pulse*3);
        if(same)
        {
            if(Progress(index)<0 || !responsive && prev!.Fields>pulse)
                return new(Math.Clamp(prev!.Fields/2,pulse,limit),-1,"shorten");
            if(responsive)
            {
                // Leave a chance to correct an accumulating open-loop run.
                int streak=0;
                for(int p=index;p>0;p=Positions[p].Parent)
                {
                    var q=Positions[p];
                    if(q.Result.SceneChange || q.Review!=null || q.Action!.Control!=control ||
                        q.Action.Target!=target || q.Effects.Length==0) break;
                    if(++streak==3) break;
                }
                return new(Math.Min(limit,prev!.Fields*2),streak>=3 ? .5 : 4,"sustain");
            }
        }
        if(overlap && !same && responsive)
        {
            // Use a short correction while retaining the active channel.
            bool repeated=index>0 && Positions[n.Parent].Action is {} prior &&
                prior.Control==control && prior.Target==target;
            return new(Math.Clamp(prev!.Fields/2,pulse,limit),repeated ? .5 : 2,"adjust");
        }
        return new(duration,same ? 1 : 0,"probe");
    }
}
