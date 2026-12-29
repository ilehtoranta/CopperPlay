namespace CopperPlay;

// The live mapper samples often enough for a bounded displacement. Unlike a
// checkpoint, it can also see a frame containing only a narrow strip of land.
internal sealed class ScrollMatcher(int width,int height)
{
    readonly Dictionary<uint,int> source=new();
    readonly Dictionary<int,int> votes=new();
    readonly SceneRegistration strict=new(width,height);

    uint Patch(int[] p,int i)
    {
        uint h=2166136261;
        for(int y=-3;y<=3;y+=3)
        for(int x=-3;x<=3;x+=3)
        {
            int k=i+y*width+x;
            h=unchecked((h^(uint)p[k])*16777619);
            h=unchecked((h^(uint)p[k+1])*16777619);
        }
        return h;
    }

    // Return the change of camera position in scene pixels.
    public PixelPoint? Shift(int[] a,int[] b)
    {
        if(a.AsSpan().SequenceEqual(b)) return new(0,0);
        source.Clear();
        votes.Clear();
        // Stagger the samples to avoid looking only inside doubled pixels
        // when an emulator displays a low-resolution frame at integer scale.
        for(int y=3;y<height-3;y+=2)
        for(int x=3+(y/2%2);x<width-4;x+=2)
        {
            int i=y*width+x;
            if(a[i]==a[i+1] && a[i]==a[i+width]) continue;
            uint h=Patch(a,i);
            if(!source.TryAdd(h,i)) source[h]=-1;
        }
        for(int y=3;y<height-3;y++)
        for(int x=3;x<width-4;x++)
        {
            int j=y*width+x;
            if(b[j]==b[j+1] && b[j]==b[j+width]) continue;
            if(!source.TryGetValue(Patch(b,j),out int i) || i<0) continue;
            if(Math.Abs(i%width-x)>=width/2 || Math.Abs(i/width-y)>=height/2) continue;
            int delta=i-j;
            votes[delta]=votes.GetValueOrDefault(delta)+1;
        }
        int best=0,second=0;
        PixelPoint? result=null;
        double leastError=1,nextError=1;
        PixelPoint? precise=null;
        foreach(var pair in votes.Where(v=>v.Value>=3).OrderByDescending(v=>v.Value).Take(6))
        {
            int dx=pair.Key%width;
            if(dx>width/2) dx-=width;
            if(dx< -width/2) dx+=width;
            int dy=(pair.Key-dx)/width;
            int left=Math.Max(0,-dx),right=Math.Min(width-1,width-1-dx);
            int top=Math.Max(0,-dy),bottom=Math.Min(height-1,height-1-dy);
            int errors=0,compared=0,edges=0,support=0,minX=width,maxX=0,minY=height,maxY=0;
            for(int y=top;y<bottom;y++)
            for(int x=left;x<right;x++)
            {
                int j=y*width+x,i=j+pair.Key;
                if(a[i]==AutoMapper.Masked || b[j]==AutoMapper.Masked) continue;
                compared++;
                if(a[i]!=b[j]) errors++;
                if(a[i+1]==AutoMapper.Masked || a[i+width]==AutoMapper.Masked ||
                   b[j+1]==AutoMapper.Masked || b[j+width]==AutoMapper.Masked) continue;
                if(a[i]==a[i+1] && a[i]==a[i+width] && b[j]==b[j+1] && b[j]==b[j+width]) continue;
                edges++;
                if(a[i]!=b[j] || a[i+1]!=b[j+1] || a[i+width]!=b[j+width]) continue;
                support++;
                minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);
                minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
            }
            if(errors>compared*.22 || support<32 || support<edges*.18 ||
                maxX-minX<width/8 && maxY-minY<height/5) continue;
            // In a repeating texture the stationary candidate gets more
            // overlap for free. Compare error rates on dense scenery before
            // falling back to absolute support for sparse or noisy scenes.
            if(compared>=width*height/4 && support>=compared*.3)
            {
                double error=(double)errors/compared;
                if(error<leastError) { nextError=leastError;leastError=error;precise=new(dx,dy); }
                else nextError=Math.Min(nextError,error);
            }
            int score=support+pair.Value*4-errors/2;
            if(score>best) { second=best;best=score;result=new(dx,dy); }
            else second=Math.Max(second,score);
        }
        if(precise!=null && leastError<.05 && nextError>leastError*1.25+.001) return precise;
        if(result!=null && best>second*1.03) return result;
        if(strict.Match(a,b) is {} motion) return new(-motion.X,-motion.Y);
        return null;
    }
}
