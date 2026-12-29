using System.Drawing.Imaging;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml.Linq;
using CopperPlay;

internal static class MapFiles
{
    internal static Color ItemColor(PickupState state)=>state switch
    {
        PickupState.Collected=>Color.MediumSpringGreen,
        PickupState.Discovered=>Color.Gold,
        PickupState.Missed=>Color.Tomato,
        PickupState.Unreachable=>Color.Silver,
        _=>Color.DeepSkyBlue
    };
    internal static AutoMapper Open(string path)
    {
        using var file=File.OpenRead(path);
        using var zip=new GZipStream(file,CompressionMode.Decompress);
        var data=JsonSerializer.Deserialize<AutoMapArchive>(zip)??throw new InvalidDataException();
        return AutoMapper.Restore(data.Scope,data);
    }

    internal static void Save(string path,AutoMapper map)
    {
        using var file=File.Create(path);
        using var zip=new GZipStream(file,CompressionLevel.Fastest);
        JsonSerializer.Serialize(zip,map.Save());
    }

    internal static Bitmap Bitmap(MapImage image)
    {
        var bitmap=new Bitmap(image.Width,image.Height,PixelFormat.Format32bppArgb);
        var data=bitmap.LockBits(new(0,0,image.Width,image.Height),ImageLockMode.WriteOnly,bitmap.PixelFormat);
        try { Marshal.Copy(image.Argb,0,data.Scan0,image.Argb.Length); }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    internal static int[] Grab(Rectangle bounds)
    {
        using var bitmap=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(bitmap)) g.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size);
        var pixels=new int[bounds.Width*bounds.Height];
        var data=bitmap.LockBits(new(Point.Empty,bounds.Size),ImageLockMode.ReadOnly,bitmap.PixelFormat);
        try { Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
        finally { bitmap.UnlockBits(data); }
        for(int i=0;i<pixels.Length;i++) pixels[i]&=0xffffff;
        return pixels;
    }

    internal static void Export(string path,MapArea area)
    {
        var image=area.Render();
        using var bitmap=Bitmap(image);
        if(!path.EndsWith(".svg",StringComparison.OrdinalIgnoreCase))
        {
            bitmap.Save(path,ImageFormat.Png);
            return;
        }
        using var buffer=new MemoryStream();
        bitmap.Save(buffer,ImageFormat.Png);
        XNamespace ns="http://www.w3.org/2000/svg";
        var root=new XElement(ns+"svg",new XAttribute("viewBox",$"0 0 {image.Width} {image.Height}"),
            new XElement(ns+"image",new XAttribute("width",image.Width),new XAttribute("height",image.Height),
                new XAttribute("href","data:image/png;base64,"+Convert.ToBase64String(buffer.ToArray()))));
        foreach(var item in area.Items.Sites.Where(s=>s.State!=PickupState.Ignored))
            root.Add(new XElement(ns+"circle",new XAttribute("cx",item.Position.X-image.Left),
                new XAttribute("cy",item.Position.Y-image.Top),new XAttribute("r",5),
                new XAttribute("fill",ColorTranslator.ToHtml(ItemColor(item.State))),new XAttribute("stroke","#111827"),
                new XElement(ns+"title",$"{item.Kind??"Unknown"} · {item.State} · {item.Proof}")));
        foreach(var pin in area.Pins)
        {
            int x=pin.Position.X-image.Left,y=pin.Position.Y-image.Top;
            root.Add(new XElement(ns+"circle",new XAttribute("cx",x),new XAttribute("cy",y),
                new XAttribute("r",5),new XAttribute("fill","#ffdb69"),new XAttribute("stroke","#111827")),
                new XElement(ns+"text",new XAttribute("x",x+8),new XAttribute("y",y+4),
                    new XAttribute("font-family","sans-serif"),new XAttribute("font-size",14),
                    new XAttribute("fill","#fff"),new XAttribute("stroke","#111827"),
                    new XAttribute("stroke-width",3),new XAttribute("paint-order","stroke"),pin.Label));
        }
        root.Save(path);
    }
}
