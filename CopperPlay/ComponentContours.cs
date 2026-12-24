namespace CopperPlay;

// Scan through the expected centre in both orientations. Positions only
// seed the search. Full pixel runs determine the sides and both ends.
internal static class ComponentContours
{
    internal static IEnumerable<ObjectTrack> Find(int[] pixels,int width,List<Indicator> fields,
        VisualMemory after)
    {
        int height=pixels.Length/width;
        foreach(var old in after.Objects.Concat(after.Reserve))
        {
            if(old.Samples<3 || old.Missing!=1 || Math.Min(old.Width,old.Height)<4 ||
               old.Area<old.Width*old.Height*.55) continue;
            for(int axis=0;axis<2;axis++)
            for(int attempt=0;attempt<2;attempt++)
            {
                bool vertical=axis==1,moving=attempt==0;
                if(!moving && old.Dx==0 && old.Dy==0) continue;
                int x=old.X+(moving ? old.Dx : 0);
                int y=old.Y+(moving ? old.Dy : 0);
                var part=Scan(pixels,width,height,old,x,y,vertical);
                if(part==null) continue;
                int l=part.X-(part.Width-1)/2,t=part.Y-(part.Height-1)/2;
                if(fields.Any(f=>l<f.X+f.Width && l+part.Width>f.X &&
                    t<f.Y+f.Height && t+part.Height>f.Y)) continue;
                yield return part;
            }
        }
    }

    static ObjectTrack? Scan(int[] image,int w,int h,ObjectTrack old,int x,int y,bool vertical)
    {
        int u=vertical ? y : x,v=vertical ? x : y;
        int span=vertical ? old.Height : old.Width,depth=vertical ? old.Width : old.Height;
        int cols=vertical ? h : w,rows=vertical ? w : h;
        if(u<0 || u>=cols || v<0 || v>=rows) return null;
        bool On(int i,int j)=>image[vertical ? i*w+j : j*w+i]==old.Color;
        int lo=cols,hi=-1,first=rows,last=-1,area=0,links=0;
        // A genuine neck has few same-colour connections to the next
        // row. A solid surface passing through the search window has many.
        bool Walk(int step)
        {
            int left=u,right=u;
            for(int j=v;j>=0 && j<rows;j+=step)
            {
                if(Math.Abs(j-v)>depth) return false;
                int l=u,r=u;
                if(On(u,j))
                {
                    while(l>0 && u-l<span && On(l-1,j)) l--;
                    while(r+1<cols && r-u<span && On(r+1,j)) r++;
                }
                int length=r-l+1;
                if(length<span*.45 || length>span*1.35 || u-l==span || r-u==span || l==0 || r==cols-1)
                {
                    if(j==v) return false;
                    int count=0;
                    for(int i=left;i<=right;i++) if(On(i,j)) count++;
                    if(count>Math.Max(1,span/5)) return false;
                    if(count>0) links++;
                    return true;
                }
                if(j!=v)
                {
                    // A second disconnected run touching this row could
                    // give the retained silhouette an unexamined exit.
                    for(int i=left;i<=right;i++) if((i<l || i>r) && On(i,j)) return false;
                    for(int i=l;i<=r;i++) if((i<left || i>right) && On(i,j-step)) return false;
                }
                left=l;right=r;
                if(j==v && step>0) continue;
                lo=Math.Min(lo,l);hi=Math.Max(hi,r);
                first=Math.Min(first,j);last=Math.Max(last,j);
                area+=length;
            }
            return false;
        }
        if(!Walk(-1) || !Walk(1) || links!=1 || Math.Abs(area-old.Area)>old.Area*.28 ||
           Math.Abs(hi-lo+1-span)>Math.Max(1,span/5) ||
           Math.Abs(last-first+1-depth)>Math.Max(1,depth/5)) return null;
        int cx=(lo+hi)/2,cy=(first+last)/2;
        return new(0,old.Color,vertical ? cy : cx,vertical ? cx : cy,
            vertical ? last-first+1 : hi-lo+1,vertical ? hi-lo+1 : last-first+1,area)
            {RecoveryOnly=true,Detached=true};
    }

    internal static VisualMemory Restore(VisualMemory before,VisualMemory after,
        ObjectTrack[] contours,CameraMotion camera)
    {
        if(contours.Length==0) return after;
        var prior=before.Objects.Concat(before.Reserve).Where(p=>p.Missing==0).ToArray();
        var current=after.Objects.Concat(after.Reserve).ToArray();
        List<(ObjectTrack old,ObjectTrack part)> matches=[];
        foreach(var b in contours)
        {
            // Never duplicate a region already owned by another track.
            if(current.Any(t=>t.Missing==0 && t.Color==b.Color &&
                2*Math.Abs(t.X-b.X)<t.Width+b.Width && 2*Math.Abs(t.Y-b.Y)<t.Height+b.Height)) continue;
            foreach(var a in prior)
            {
                if(a.Color!=b.Color || Math.Abs(b.Width-a.Width)>Math.Max(1,a.Width/5) ||
                   Math.Abs(b.Height-a.Height)>Math.Max(1,a.Height/5) ||
                   Math.Abs(a.Area-b.Area)>a.Area*.28 ||
                   System.Numerics.BitOperations.PopCount((uint)(a.Shape^b.Shape))>4) continue;
                int dx=b.X-a.X-camera.X,dy=b.Y-a.Y-camera.Y;
                bool Near(int u,int v)=>Math.Abs(u)<=Math.Clamp(a.Width/4,2,6) &&
                    Math.Abs(v)<=Math.Clamp(a.Height/4,2,6);
                if(Near(dx,dy) || Near(dx-a.Dx,dy-a.Dy)) matches.Add((a,b));
            }
        }
        ObjectTrack RestoreOne(ObjectTrack track)
        {
            if(track.Missing!=1 || track.Samples<3) return track;
            var options=matches.Where(m=>m.old.Id==track.Id).ToArray();
            if(options.Length!=1) return track;
            var (a,b)=options[0];
            if(matches.Count(m=>m.part==b)!=1) return track;
            return b with {Id=a.Id,Samples=a.Samples+1,FirstColor=a.FirstColor??a.Color,
                PreviousColor=a.PreviousColor,Dx=b.X-a.X-camera.X,Dy=b.Y-a.Y-camera.Y,
                RecoveryOnly=false,Detached=false};
        }
        return after with {Objects=after.Objects.Select(RestoreOne).ToArray(),
            Reserve=after.Reserve.Select(RestoreOne).ToArray()};
    }
}
