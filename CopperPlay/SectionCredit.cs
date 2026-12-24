namespace CopperPlay;

// Adjacent prefixes share the exact same history up to this intervention
// and the same controls afterwards. Only score their common measured time.
internal static class SectionCredit
{
    internal static int Vote(AdjustmentLesson lesson)
    {
        if(lesson.ProgressVote is int vote) return vote;
        double margin=Math.Max(.002,1.0/lesson.RemainingFields);
        if(lesson.LostRoute || lesson.Gain<=-margin || lesson.Exit<=-2*margin) return -1;
        return lesson.Gain>=margin && lesson.Exit>=0 && lesson.Separation<=.045 ? 1 : 0;
    }

    internal static AdjustmentLesson? Measure(AdjustmentContext context,int start,int[] times,
        PaceObservation[] before,PaceObservation[] after,PaceTrace gauge,bool wasOnRoute,bool onRoute)
    {
        int end=times[^1],remaining=end-start;
        if(remaining<=context.Duration || !wasOnRoute && !onRoute) return null;
        int split=end-remaining/3;
        double area=0,late=0;
        int covered=0,lateCovered=0;
        int previous=start;
        double? prior=0;
        for(int i=0;i<times.Length;i++)
        {
            int time=times[i];
            if(time<=start) continue;
            double? delta=gauge.Read(before[i].Bars) is long a && gauge.Read(after[i].Bars) is long b
                ? (double)(b-a)/gauge.Extent : null;
            if(delta is double y && prior is double x)
            {
                int dt=time-previous;
                covered+=dt;
                area+=.5*(x+y)*dt;
                if(time>split)
                {
                    int length=time-Math.Max(previous,split);
                    lateCovered+=length;
                    late+=length*(y+.5*(x-y)*length/dt);
                }
            }
            previous=time;
            prior=delta;
        }
        if(covered<.8*remaining || lateCovered<.75*(end-split) || prior==null) return null;
        double distance=Journey.Error(before[^1].Picture,after[^1].Picture);
        if(!(distance<=1)) return null;
        var progress=RouteProgress.Measure(before,after,times,start);
        bool lost=wasOnRoute && !onRoute;
        int? vote=progress==null ? null : lost ? -1 : !onRoute || !progress.Aligned ? 0 :
            progress.Advances ? 1 : progress.DistanceGain<0 || progress.LeadFields<0 ? -1 : 0;
        return new(context,area/covered,late/lateCovered,distance)
            {RemainingFields=remaining,LostRoute=lost,ProgressVote=vote};
    }
}
