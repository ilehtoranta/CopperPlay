namespace CopperPlay;

public sealed record Landmark(string Shape,PixelPoint At);
public sealed record View(string Map, PixelPoint Offset, Landmark[] Features)
{
    // At least three unique features must agree. Repeated scenery, a stationary
    // overlay and a scrolling background can otherwise create false identities.
    public static View Align(View? parent,Landmark[] features,string fresh)
    {
        if(parent!=null)
        {
            static IEnumerable<Landmark> Unique(Landmark[] items) =>
                items.GroupBy(f=>f.Shape).Where(g=>g.Count()==1).Select(g=>g.First());
            var offsets=Unique(parent.Features).Join(Unique(features),p=>p.Shape,q=>q.Shape,
                (p,q)=>new PixelPoint(p.At.X-q.At.X,p.At.Y-q.At.Y))
                .GroupBy(p=>p).OrderByDescending(g=>g.Count()).ToArray();
            if(offsets.Length>0 && offsets[0].Count()>=3 && offsets[0].Count()*2>offsets.Sum(g=>g.Count()))
            {
                var shift=offsets[0].Key;
                return new(parent.Map,new(parent.Offset.X+shift.X,parent.Offset.Y+shift.Y),features);
            }
        }
        return new(fresh,new(0,0),features);
    }

    public string Identity(PixelPoint p,int cell=16) =>
        $"{Map}/{(int)Math.Round((double)(p.X+Offset.X)/cell)}/{(int)Math.Round((double)(p.Y+Offset.Y)/cell)}";
}
