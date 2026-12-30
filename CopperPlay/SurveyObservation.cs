namespace CopperPlay.Survey;

/// <summary>Compact replayable input to the learning layer. Coordinates are relative
/// to the current crop. Only compare pixels inside the overlap of a registered pair.</summary>
public sealed record SurveyObservation(int Id, int Parent, VisualAnchor[] Anchors, HudReading[] Hud, ObjectPatch[] Objects)
{
    public static SurveyObservation Capture(WorldGraph graph, Sample sample, int[] pixels, int width,
        HudReading[] hud, Sample? prior = null, int[]? previous = null)
    {
        if (width != graph.Width || pixels.Length != width * graph.Height)
            throw new ArgumentException("Incompatible viewport.");
        ObjectPatch[] objects = [];
        if (prior != null && previous != null)
        {
            if (prior.Id != sample.Parent || previous.Length != pixels.Length)
                throw new ArgumentException("Wrong comparison frame.");
            if (prior.Area == sample.Area && sample.Safe && sample.Actor != null)
            {
                int dx = checked(sample.X - prior.X), dy = checked(sample.Y - prior.Y);
                int height = graph.Height;
                if (Math.Abs((long)dx) < width && Math.Abs((long)dy) < height)
                {
                    int left = Math.Max(0, -dx), right = Math.Min(width, width - dx);
                    int top = Math.Max(0, -dy), bottom = Math.Min(height, height - dy);
                    var aligned = new int[pixels.Length];
                    for (int y = top; y < bottom; y++)
                        Array.Copy(previous, (y + dy) * width + left + dx, aligned, y * width + left, right - left);
                    objects = ObjectDiscovery.Find(pixels, aligned, width).Where(p =>
                        p.Position.X - (p.Width - 1) / 2 >= left && p.Position.X + p.Width / 2 < right &&
                        p.Position.Y - (p.Height - 1) / 2 >= top && p.Position.Y + p.Height / 2 < bottom).ToArray();
                }
            }
        }
        return new(sample.Id, sample.Parent, graph.Describe(pixels), hud, objects);
    }
}
