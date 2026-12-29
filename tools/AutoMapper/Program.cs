using System.Drawing.Drawing2D;
using CopperPlay;
using Microsoft.VisualBasic;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        if(args is ["--export",var input,var output])
        {
            var map=MapFiles.Open(input);
            MapFiles.Export(output,map.Current!);
            return;
        }
        Application.Run(new Viewer(args.FirstOrDefault(a=>a!="--collect"),args.Contains("--collect")));
    }
}

internal sealed class Selection : Form
{
    Point? start;
    public Rectangle SelectionBox { get; private set; }
    public Selection()
    {
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        Bounds=SystemInformation.VirtualScreen;
        TopMost=true;
        DoubleBuffered=true;
        BackColor=Color.Black;
        Opacity=.35;
        Cursor=Cursors.Cross;
        KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape)Close();};
        MouseDown+=(_,e)=>start=e.Location;
        MouseMove+=(_,e)=>
        {
            if(start is not {} p) return;
            SelectionBox=Rectangle.FromLTRB(Math.Min(p.X,e.X),Math.Min(p.Y,e.Y),Math.Max(p.X,e.X),Math.Max(p.Y,e.Y));
            Invalidate();
        };
        MouseUp+=(_,_)=>
        {
            if(SelectionBox.Width>=32 && SelectionBox.Height>=32)
            {
                SelectionBox=RectangleToScreen(SelectionBox);
                DialogResult=DialogResult.OK;
            }
            Close();
        };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        using var pen=new Pen(Color.Aquamarine,4);
        e.Graphics.DrawRectangle(pen,SelectionBox);
        e.Graphics.DrawString("Drag around the playfield, excluding HUD and borders.   Esc cancels.",Font,
            Brushes.White,PointToClient(Cursor.Position)+new Size(16,16));
    }
}

internal sealed class Viewer : Form
{
    readonly FlowLayoutPanel bar=new(){Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
    readonly Label status=new(){Dock=DockStyle.Bottom,Height=34,TextAlign=ContentAlignment.MiddleLeft,Padding=new(12,0,0,0)};
    readonly ComboBox pages=new(){Width=110,DropDownStyle=ComboBoxStyle.DropDownList};
    readonly System.Windows.Forms.Timer timer=new(){Interval=65};
    readonly CheckBox trail=new(){Text="Track",AutoSize=true,Margin=new(12,8,2,2)};
    readonly CheckBox collect=new(){Text="Collect",AutoSize=true,Margin=new(8,8,2,2)};
    readonly ContextMenuStrip itemMenu=new();
    readonly Button pause;
    AutoMapper? map;
    Rectangle target;
    Bitmap? image;
    MapImage? bounds;
    PointF pan;
    float zoom=1;
    bool fit=true,dirty,cut;
    Point? drag;
    PixelPoint? focus;
    int tick;
    MapArea? Sheet=>map!=null && pages.SelectedIndex>=0 ? map.Areas[pages.SelectedIndex] : null;
    public Viewer(string? file,bool enableCollection=false)
    {
        Text="CopperPlay   /   AutoMapper";
        Font=new("Segoe UI",10);
        BackColor=Color.FromArgb(14,22,34);
        ForeColor=Color.FromArgb(221,232,240);
        bar.BackColor=status.BackColor=Color.FromArgb(24,37,53);
        DoubleBuffered=true;
        Size=new(1130,650);
        MinimumSize=new(580,360);
        Controls.AddRange([bar,status]);
        Button Add(string text,Action action)
        {
            Button button=new(){Text=text,FlatStyle=FlatStyle.Flat,AutoSize=true,
                BackColor=Color.FromArgb(40,58,77),Cursor=Cursors.Hand};
            button.FlatAppearance.BorderSize=0;
            button.Click+=(_,_)=>Guard(action);
            bar.Controls.Add(button);
            return button;
        }
        var pick=Add("Select region",Pick);
        pick.BackColor=Color.FromArgb(20,103,91);
        pause=Add("Resume",Toggle);
        Add("New area",()=>{cut=true;status.Text="Next captured frame starts a separate area.";});
        Add("Fit",()=>{fit=true;Invalidate();});
        Add("Open",()=>Open(null));
        Add("Save",()=>Save(false));
        Add("Export",()=>Save(true));
        pages.SelectedIndexChanged+=(_,_)=>Guard(()=>{fit=true;RefreshMap();});
        bar.Controls.AddRange([pages,trail,collect]);
        var next=Add("Next target",FocusItem);
        var reset=Add("New run",()=>
        {
            Run(false);
            if(map==null || MessageBox.Show(this,"Reset pickup progress in every area and keep discoveries?",
                "New run",MessageBoxButtons.YesNo)!=DialogResult.Yes) return;
            map.StartRun();dirty=true;RefreshMap();
        });
        next.Visible=reset.Visible=false;
        collect.CheckedChanged+=(_,_)=>Guard(()=>
        {
            next.Visible=reset.Visible=collect.Checked;
            if(map!=null && map.Collect!=collect.Checked) {map.Collect=collect.Checked;dirty=true;}
            RefreshMap();
        });
        collect.Checked=enableCollection;
        trail.CheckedChanged+=(_,_)=>Invalidate();
        timer.Tick+=(_,_)=>Guard(Sample);
        status.Text="Select the visible game region. Leave this window beside the game.";
        if(file!=null) Shown+=(_,_)=>Guard(()=>Open(file));
        Resize+=(_,_)=>Invalidate();
        FormClosing+=(_,e)=>{if(!Discard())e.Cancel=true;};
        FormClosed+=(_,_)=>{timer.Dispose();image?.Dispose();itemMenu.Dispose();};
    }

    bool Discard()=>!dirty || MessageBox.Show(this,"Discard unsaved map changes?","AutoMapper",
        MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes;

    void Guard(Action action)
    {
        try { action(); }
        catch(Exception ex) { Run(false); status.Text=ex.Message; }
    }

    void Run(bool on)
    {
        timer.Enabled=on;
        pause.Text=on ? "Pause" : "Resume";
    }

    void Pick()
    {
        Run(false);
        using var pick=new Selection();
        if(pick.ShowDialog(this)!=DialogResult.OK) return;
        var rect=pick.SelectionBox;
        if(map==null || rect.Width!=map.Width || rect.Height!=map.Height)
        {
            if(!Discard()) return;
            var fresh=new AutoMapper(GameMemoryScope.Fingerprint("capture/v1",Guid.NewGuid().ToByteArray()),
                rect.Width,rect.Height);
            pages.Items.Clear();
            map=fresh;
            map.Collect=collect.Checked;
            image?.Dispose();
            image=null;
            bounds=null;
            dirty=cut=false;
            Invalidate();
        }
        target=rect;
        Run(true);
    }

    void Toggle()
    {
        if(target.IsEmpty) {Pick();return;}
        Run(!timer.Enabled);
        if(!timer.Enabled) RefreshMap();
    }

    void Sample()
    {
        if(map==null) return;
        if(WindowState!=FormWindowState.Minimized && Bounds.IntersectsWith(target))
        {
            status.Text="Capture waiting. Move AutoMapper clear of the selected rectangle.";
            return;
        }
        var frame=map.Capture(MapFiles.Grab(target),newArea:cut);
        if(frame==null){status.Text="Waiting for a reliable match…";return;}
        dirty=true;
        cut=false;
        while(pages.Items.Count<map.Areas.Count) pages.Items.Add($"Area {pages.Items.Count+1}");
        if(pages.SelectedIndex!=frame.Area) pages.SelectedIndex=frame.Area;
        else if(++tick%3==0) RefreshMap();
    }

    void Open(string? file)
    {
        Run(false);
        if(!Discard()) return;
        if(file==null)
        {
            using var dialog=new OpenFileDialog{Filter="CopperPlay atlas|*.cmap"};
            if(dialog.ShowDialog(this)!=DialogResult.OK) return;
            file=dialog.FileName;
        }
        var loaded=MapFiles.Open(file);
        pages.Items.Clear();
        target=Rectangle.Empty;
        map=loaded;
        collect.Checked=map.Collect=loaded.Collect || collect.Checked;
        dirty=cut=false;
        for(int i=1;i<=map.Areas.Count;i++) pages.Items.Add($"Area {i}");
        pages.SelectedIndex=map.Areas.ToList().IndexOf(map.Current!);
    }

    void Save(bool export)
    {
        if(map==null || Sheet==null) return;
        Run(false);
        RefreshMap();
        using var dialog=new SaveFileDialog{Filter=export ? "PNG image|*.png|SVG with pins|*.svg" : "CopperPlay atlas|*.cmap"};
        if(dialog.ShowDialog(this)!=DialogResult.OK) return;
        if(export) MapFiles.Export(dialog.FileName,Sheet);
        else {MapFiles.Save(dialog.FileName,map);dirty=false;}
        status.Text="Saved "+dialog.FileName;
    }

    void RefreshMap()
    {
        focus=null;
        if(Sheet==null) return;
        var next=Sheet.Render();
        var bitmap=MapFiles.Bitmap(next);
        if(!fit && bounds!=null){pan.X+=(next.Left-bounds.Left)*zoom;pan.Y+=(next.Top-bounds.Top)*zoom;}
        bounds=next;
        image?.Dispose();
        image=bitmap;
        status.Text=$"{(timer.Enabled?"LIVE":"PAUSED")}     {next.Width} × {next.Height}     {Sheet.SeenPixels:N0} pixels seen     Wheel to zoom   ·   Drag to pan   ·   Right-click to pin   ·   Track is estimated";
        if(collect.Checked)
        {
            var sites=Sheet.Items.Sites.Where(s=>s.State!=PickupState.Ignored).ToArray();
            status.Text=$"{(timer.Enabled?"LIVE":"PAUSED")}    {sites.Count(s=>s.State==PickupState.Collected)} of {sites.Count(s=>s.Kind!=null)} known items marked collected   ·   {sites.Count(s=>s.Kind==null)} unidentified   ·   Right-click a marker to review";
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        int available=ClientSize.Height-bar.Height-status.Height;
        if(image==null || Sheet==null || bounds==null)
        {
            TextRenderer.DrawText(g,"Select a game region or open an atlas",Font,ClientRectangle,ForeColor,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            return;
        }
        if(fit)
        {
            zoom=Math.Max(.001f,Math.Min((ClientSize.Width-40f)/image.Width,(available-40f)/image.Height));
            pan=new((ClientSize.Width-zoom*image.Width)/2,bar.Height+(available-zoom*image.Height)/2);
        }
        g.InterpolationMode=InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        g.DrawImage(image,pan.X,pan.Y,image.Width*zoom,image.Height*zoom);
        PointF ScreenPoint(PixelPoint p)=>new(pan.X+(p.X-bounds.Left)*zoom,pan.Y+(p.Y-bounds.Top)*zoom);
        if(trail.Checked)
            foreach(var p in Sheet.Trail)
            {
                var point=ScreenPoint(p);
                g.FillEllipse(Brushes.Gold,point.X-2,point.Y-2,4,4);
            }
        var camera=ScreenPoint(Sheet.Camera);
        g.DrawRectangle(Pens.Aquamarine,camera.X,camera.Y,Sheet.Width*zoom,Sheet.Height*zoom);
        if(collect.Checked)
        {
            foreach(var item in Sheet.Items.Sites.Where(s=>s.State!=PickupState.Ignored))
            {
                var p=ScreenPoint(item.Position);
                using var brush=new SolidBrush(MapFiles.ItemColor(item.State));
                g.FillEllipse(Brushes.Black,p.X-6,p.Y-6,12,12);
                g.FillEllipse(brush,p.X-4,p.Y-4,8,8);
            }
            if(focus!=null)
            {
                var p=ScreenPoint(focus);
                using var ring=new Pen(Color.White,2);
                g.DrawEllipse(ring,p.X-11,p.Y-11,22,22);
            }
        }
        foreach(var pin in Sheet.Pins)
        {
            var p=ScreenPoint(pin.Position);
            g.FillEllipse(Brushes.Gold,p.X-5,p.Y-5,10,10);
            TextRenderer.DrawText(g,pin.Label,Font,new Point((int)p.X+7,(int)p.Y-10),Color.White,BackColor);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if(image==null)return;
        fit=false;
        float z=Math.Clamp(zoom*(e.Delta>0 ? 1.25f : .8f),.01f,20);
        pan=new(e.X+(pan.X-e.X)*z/zoom,e.Y+(pan.Y-e.Y)*z/zoom);
        zoom=z;
        Invalidate();
    }

    void FocusItem()
    {
        if(Sheet==null || bounds==null) return;
        Run(false);
        var camera=Sheet.Camera;
        var target=CollectionPlanner.Next(Sheet,new(camera.X+Sheet.Width/2,camera.Y+Sheet.Height/2));
        if(target==null){status.Text="No pending targets. Right-click a blue candidate to identify it.";return;}
        focus=target.Position;
        fit=false;
        zoom=Math.Max(zoom,2);
        pan=new(ClientSize.Width/2-(focus.X-bounds.Left)*zoom,
            ClientSize.Height/2-(focus.Y-bounds.Top)*zoom);
        status.Text=target.Item is {} item ?
            $"Next target   ·   {item.Kind} at ({focus.X}, {focus.Y})   ·   {item.State}" :
            $"No pending items   ·   Explore near ({focus.X}, {focus.Y}) if reachable, or identify blue candidates.";
        Invalidate();
    }

    void Review(PickupSite item,Point mouse)
    {
        var book=Sheet!.Items;
        itemMenu.Items.Clear();
        itemMenu.Items.Add($"{item.Kind??"Unknown"} · {item.State} · {item.Sightings} sightings").Enabled=false;
        if(item.Proof!=PickupProof.None) itemMenu.Items.Add($"Evidence · {item.Proof}").Enabled=false;
        void Option(string caption,Action action)=>itemMenu.Items.Add(caption,null,(_,_)=>Guard(()=>
        {
            action();dirty=true;RefreshMap();
        }));
        Option("Name matching items…",()=>
        {
            var name=Interaction.InputBox("Item type for this and identical candidates","Identify",item.Kind??"").Trim();
            if(name.Length>0) book.Identify(item.Position,name);
        });
        if(item.Kind!=null)
            foreach(var state in new[]{PickupState.Collected,PickupState.Missed,PickupState.Unreachable,PickupState.Discovered})
                Option("Mark "+state,()=>book.Mark(item.Position,state));
        Option("Ignore",()=>book.Mark(item.Position,PickupState.Ignored));
        itemMenu.Show(this,mouse);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if(e.Button==MouseButtons.Left) { drag=e.Location;Capture=true;return; }
        if(e.Button!=MouseButtons.Right || bounds==null || Sheet==null) return;
        Run(false);
        var p=new PixelPoint(bounds.Left+(int)Math.Floor((e.X-pan.X)/zoom),bounds.Top+(int)Math.Floor((e.Y-pan.Y)/zoom));
        if(collect.Checked && ModifierKeys.HasFlag(Keys.Control) && Sheet.Contains(p))
        {
            Guard(()=>
            {
                string kind=Interaction.InputBox("Item type at this location","Add collectible").Trim();
                if(kind.Length==0) return;
                Sheet.AddItem(p,kind);
                dirty=true;
                var matches=Sheet.FindSimilar(p).Except(Sheet.Items.Sites.Select(s=>s.Position)).ToArray();
                if(matches.Length>0 && MessageBox.Show(this,$"Add {matches.Length} matching items too?",
                    "Collectibles",MessageBoxButtons.YesNo)==DialogResult.Yes)
                    foreach(var match in matches) Sheet.AddItem(match,kind);
                RefreshMap();
            });
            return;
        }
        if(collect.Checked && !ModifierKeys.HasFlag(Keys.Shift))
        {
            float Distance(PickupSite s)=>Math.Abs(pan.X+(s.Position.X-bounds.Left)*zoom-e.X)+
                Math.Abs(pan.Y+(s.Position.Y-bounds.Top)*zoom-e.Y);
            var near=Sheet.Items.Sites.Where(s=>s.State!=PickupState.Ignored).MinBy(Distance);
            if(near!=null && Distance(near)<=10){Review(near,e.Location);return;}
        }
        if(!Sheet.Contains(p)) return;
        for(int i=0;i<Sheet.Pins.Count;i++)
        {
            var q=Sheet.Pins[i].Position;
            if(Math.Abs(p.X-q.X)*zoom>7 || Math.Abs(p.Y-q.Y)*zoom>7) continue;
            if(MessageBox.Show(this,"Remove this marker?","AutoMapper",MessageBoxButtons.YesNo)==DialogResult.Yes)
            { Sheet.RemovePin(i);dirty=true;Invalidate(); }
            return;
        }
        string label=Interaction.InputBox("Name this location","Add marker").Trim();
        if(label.Length>0) Guard(()=>
        {
            Sheet.Mark(p,label);
            dirty=true;
            Invalidate();
            var matches=Sheet.FindSimilar(p);
            if(matches.Length>0 && MessageBox.Show(this,$"Also label {matches.Length} matching patterns in this area?",
                "Repeated landmark",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)
                foreach(var match in matches) Sheet.Mark(match,label);
        });
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(drag is not {} previous) return;
        fit=false;
        pan.X+=e.X-previous.X;pan.Y+=e.Y-previous.Y;
        drag=e.Location;
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e) { drag=null;Capture=false; }
}
