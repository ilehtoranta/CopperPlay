namespace CopperPlay;

// A transparent bar may pass over textured scenery. Learn colours only
// from clean detections and never update this state in hypothetical branches.
public sealed class PaceReader
{
    sealed class Fill(Indicator shape,int border)
    {
        public Indicator Shape=>shape;
        public int Border=>border;
        public int Samples;
        public int Absent;
        public readonly HashSet<int> Colours=[];
    }
    readonly List<Fill> known=[];

    public Indicator[] Read(int[] pixels,int width,bool learn=true)
    {
        var detected=VisualMemory.ReadBars(pixels,width);
        if(learn)
        {
            known.RemoveAll(f=>++f.Absent>64);
            foreach(var bar in detected)
            {
                if(known.Count==16) break;
                if(!known.Any(f=>VisualMemory.SameField(f.Shape,bar)))
                    known.Add(new(bar,pixels[bar.Y*width+bar.X]));
            }
        }
        List<Indicator>? extended=null;
        foreach(var f in known)
        {
            var bar=f.Shape;
            bool vertical=bar.Kind=="vertical";
            int w=vertical ? bar.Height : bar.Width,h=vertical ? bar.Width : bar.Height;
            if(bar.X+bar.Width>=width || bar.Y+bar.Height>=pixels.Length/width || h<5) continue;
            int At(int x,int y)=>pixels[(bar.Y+(vertical ? x : y))*width+bar.X+(vertical ? y : x)];
            var hits=detected.Where(d=>VisualMemory.SameField(bar,d)).ToArray();
            if(hits.Length>0)
            {
                if(!learn || hits.Length!=1 || hits[0].Y!=bar.Y || hits[0].Height!=bar.Height ||
                   At(0,0)!=f.Border || At(-1,h/2)!=At(w,h/2)) continue;
                var fill=Enumerable.Range(1,w-2).Select(x=>At(x,h/2))
                    .Where(c=>c!=f.Border && c!=At(-1,h/2)).ToArray();
                if(fill.Length!=hits[0].Value || fill.Length==0) continue;
                f.Absent=0;
                f.Samples++;
                if(f.Colours.Count<32) f.Colours.UnionWith(fill);
                continue;
            }
            if(f.Samples<2 || f.Colours.Count>32 ||
                !Enumerable.Range(0,w).All(x=>At(x,0)==f.Border && At(x,h-1)==f.Border) ||
                !Enumerable.Range(0,h).All(y=>At(0,y)==f.Border && At(w-1,y)==f.Border)) continue;
            int first=-1,last=-1;
            for(int x=1;x<w-1;x++)
            {
                int colour=At(x,h/2);
                if(!f.Colours.Contains(colour)) continue;
                if(At(x,h/2-1)!=colour || At(x,h/2+1)!=colour || last>=0 && last!=x-1)
                { first=-1; break; }
                if(first<0) first=x;
                last=x;
            }
            if(first<0 || first>3 && last<w-4) continue;
            extended??=[..detected];
            extended.Add(bar with {Value=last-first+1});
        }
        return extended?.ToArray()??detected;
    }
}
