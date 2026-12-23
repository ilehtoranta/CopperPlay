namespace CopperPlay;

// A sparse patch of pixels that translated with a demonstrated move.
// Pixel coordinates are relative to the host's observation raster.
public sealed record PointerTarget(int At,int Width,int Height,double GainX,double GainY,int[] Positions,int[] Colors)
{
    public bool Valid(int width,int height)=>Width==width && Height==height &&
        GainX is >=.5 and <=2 && GainY is >=.5 and <=2 &&
        Positions is {Length:>=8 and <=256} && Colors?.Length==Positions.Length &&
        Positions.All(i=>i>=0 && i<width*height);

    public static PointerTarget? Learn(int at,InputSegment move,int width,int[] before,int[] after)
    {
        if(width<=0 || before.Length!=after.Length || before.Length%width!=0 ||
           DemonstrationPolicy.Movable(move)) return null;
        int height=after.Length/width;
        int[] changed=Enumerable.Range(0,after.Length).Where(i=>before[i]!=after[i]).ToArray();
        if(changed.Length<8 || changed.Length>after.Length/3) return null;
        double[] scales=[1,.5,2];
        PointerTarget? best=null;
        foreach(double gx in scales)
        foreach(double gy in scales)
        {
            int dx=(int)Math.Round(move.X*gx),dy=(int)Math.Round(move.Y*gy);
            var points=new List<int>();
            foreach(int i in changed)
            {
                int x=i%width-dx,y=i/width-dy;
                if((uint)x>=width || (uint)y>=height) continue;
                int j=y*width+x;
                if(before[j]==after[i] && before[j]!=after[j]) points.Add(i);
            }
            if(points.Count<8) continue;
            // Keep a compact cluster so unrelated animation cannot dominate.
            int cx=points.Select(i=>i%width).Order().ElementAt(points.Count/2);
            int cy=points.Select(i=>i/width).Order().ElementAt(points.Count/2);
            var patch=points.Where(i=>Math.Abs(i%width-cx)<=16 && Math.Abs(i/width-cy)<=16)
                .Take(256).ToArray();
            if(patch.Length<8 || patch.Length<=(best?.Positions.Length??0)) continue;
            best=new(at,width,height,gx,gy,patch,patch.Select(i=>after[i]).ToArray());
        }
        return best;
    }

    // Move before pressing so the receiving program can sample the new
    // position. Keep the original deadline and never synthesize a click.
    public InputSegment[]? Plan(InputSegment expected,InputSegment actual,InputSegment next,int[] pixels)
    {
        if(Reacquire(expected,actual,next,pixels) is not {} aim) return null;
        if(DemonstrationPolicy.Movable(aim) || next.Held.Length==0) return [aim];
        if(next.Fields<2 || actual.Held.Length!=0) return null;
        int lead=Math.Min(2,next.Fields-1);
        return [new([],lead,aim.X,aim.Y),next with {Fields=next.Fields-lead}];
    }

    public InputSegment? Reacquire(InputSegment expected,InputSegment actual,InputSegment next,int[] pixels)
    {
        if(Width<=0 || Height<=0 || (long)Width*Height!=pixels.Length || !Valid(Width,Height) ||
           !DemonstrationPolicy.Same(expected,actual) || !DemonstrationPolicy.Movable(next)) return null;
        int dx=actual.X-expected.X,dy=actual.Y-expected.Y;
        if(Math.Abs(dx)>100 || Math.Abs(dy)>100) return null;
        int Score(int x,int y)
        {
            int count=0;
            for(int k=0;k<Positions.Length;k++)
            {
                int i=Positions[k],u=i%Width+x,v=i/Width+y;
                if((uint)u<Width && (uint)v<Height && pixels[v*Width+u]==Colors[k]) count++;
            }
            return count;
        }
        int baseline=Score(0,0);
        if(baseline>=Positions.Length*.85) return next;
        int px=(int)Math.Round(dx*GainX),py=(int)Math.Round(dy*GainY);
        int best=baseline,bx=0,by=0;
        // Clipping may leave the cursor partway along either axis.
        for(int y=Math.Min(py,0)-3;y<=Math.Max(py,0)+3;y++)
        for(int x=Math.Min(px,0)-3;x<=Math.Max(px,0)+3;x++)
        {
            int score=Score(x,y);
            if(score>best) (best,bx,by)=(score,x,y);
        }
        if(best<Positions.Length*.65 || best-baseline<Positions.Length*.2) return null;
        int xMove=-(int)Math.Round(bx/GainX),yMove=-(int)Math.Round(by/GainY);
        return Math.Abs(xMove)<=100 && Math.Abs(yMove)<=100 ? next with {X=xMove,Y=yMove} : null;
    }
}
