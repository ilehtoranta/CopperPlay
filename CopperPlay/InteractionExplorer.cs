namespace CopperPlay.Survey;

public sealed record InteractionAction(string Move, double Weight);
public interface IInteractionAdapter : ISurveyAdapter
{
    // Propose only inputs that are valid for this source and its visible state.
    IEnumerable<InteractionAction> Actions(Sample source, ObjectPatch target, IReadOnlyList<HudReading> hud);
}

public sealed record SurveyEvidence(int Id, ObjectPatch Target, string Move, ObjectEffect Effect)
{
    public string? GainedFact { get; init; }
}
public sealed record LearningArchive(int Version, string Scope, int Width, int Height, int Grid,
    SurveyObservation[] Frames, SurveyEvidence[] Evidence);

/// <summary>Optional scheduling layer over one checkpoint survey. Use the same survey's
/// Record after delivery. No credits for progress, pickups or goal completion are issued here.</summary>
public sealed partial class InteractionExplorer
{
    readonly CheckpointExplorer survey;
    readonly IInteractionAdapter adapter;
    readonly Dictionary<int, SurveyObservation> frames = [];
    readonly Dictionary<int, List<Choice>> candidates = [];
    readonly Dictionary<(int, string), ObjectPatch> targets = [];
    readonly Dictionary<string, int> frequency = [];
    readonly Dictionary<(int, string), SurveyEvidence> evidence = [];
    readonly Dictionary<(string Shape, string Move), int> links = [];
    public WorldGraph World { get; }
    public ObservableState State { get; } = new();
    public int Count => frames.Count;
    public int Candidates => targets.Count;
    public IEnumerable<SurveyEvidence> Evidence => evidence.Values;

    public InteractionExplorer(CheckpointExplorer survey)
    {
        this.survey = survey;
        adapter = survey.Adapter as IInteractionAdapter ??
            throw new ArgumentException("Expected an interaction adapter.");
        World = new(adapter.Width, adapter.Height, adapter.Grid);
    }

    public void Observe(SurveyObservation observation)
    {
        if (!survey.Nodes.TryGetValue(observation.Id, out var n) || n.Parent != observation.Parent ||
            frames.ContainsKey(n.Id) || observation.Objects.Length > 32 ||
            observation.Objects.Any(p => !GameMemoryScope.Valid(p.Shape) || p.Width < 2 || p.Height < 2 ||
                p.Width > adapter.Width / 4 || p.Height > adapter.Height / 4 ||
                p.Position.X < (p.Width - 1) / 2 || p.Position.X >= adapter.Width - p.Width / 2 ||
                p.Position.Y < (p.Height - 1) / 2 || p.Position.Y >= adapter.Height - p.Height / 2))
            throw new ArgumentException("Invalid survey observation.");
        World.Validate(n, observation.Anchors);
        var actions = new List<(ObjectPatch Patch, InteractionAction Action)>();
        if (n.Safe && n.Actor != null)
            foreach (var patch in observation.Objects)
                foreach (var action in adapter.Actions(n, patch, observation.Hud))
                {
                    if (string.IsNullOrWhiteSpace(action.Move) || !double.IsFinite(action.Weight))
                        throw new ArgumentException("Invalid interaction binding.");
                    actions.Add((patch, action));
                }
        State.Observe(n.Id, n.Parent, observation.Hud);
        var place = World.Observe(n, observation.Anchors, State.Context(n.Id));
        frames.Add(n.Id, observation);
        IndexTransitions(n);
        foreach (var shape in observation.Objects.Select(p => p.Shape).Distinct())
            frequency[shape] = frequency.GetValueOrDefault(shape) + 1;
        foreach (var (patch, action) in actions)
        {
            var p = patch.Position;
            var target = new Target("Object", p.X, p.Y, action.Move, action.Weight);
            // Never pool attempts across distinct displayed inventories or different actions.
            var identity = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
                new { place.Place, X = place.X + p.X, Y = place.Y + p.Y, patch.Shape, action.Move, State = State.Context(n.Id) });
            string key = "Object-" + GameMemoryScope.Fingerprint(adapter.Scope, identity)[..24];
            if (!targets.TryAdd((n.Id, key), patch)) continue;
            if (!candidates.TryGetValue(n.Id, out var list)) candidates[n.Id] = list = [];
            list.Add(new(n, new(key, target), target.Weight));
        }
    }

    public ObjectPatch? TargetAt(int id, string key) => targets.GetValueOrDefault((id, key));

    // Run paired, repeated trials through ObjectStudy. Only the exact origin, output
    // geometry and discovered patch can supply evidence for this candidate.
    public ObjectTrial? Probe(Choice choice, ObjectStudy study, int[] pixels, EpisodeLimits limits,
        IEnumerable<ObjectProbe> probes, Func<int, InputSegment[], ObjectTrace> simulate,
        CancellationToken cancel = default)
    {
        int id = choice.Source.Id;
        var target = TargetAt(id, choice.Exit.Key);
        if (target == null || !candidates[id].Any(c => c.Source == choice.Source && c.Exit == choice.Exit) ||
            study.Scope != adapter.Scope || study.Width != adapter.Width || study.Height != adapter.Height ||
            !World.Describe(pixels).SequenceEqual(frames[id].Anchors) ||
            ObjectDiscovery.Patch(pixels, adapter.Width, target.Position, target.Width, target.Height) != target.Shape)
            throw new ArgumentException("Wrong study or target.");
        var slot = Slot(choice.Exit.Goal.Move);
        if (slot != null && !slot.Matches(frames[id].Hud, study.Save().Origins.Single(o => o.Id == id).Facts))
            throw new ArgumentException("Study inventory differs from the observed slots.");
        if (!study.Step(adapter.Scope, id, pixels, limits, p => p == target ?
            probes.Where(x => slot == null || x.Move.Target == choice.Exit.Goal.Move) : [], simulate, cancel))
            return null;
        var trial = study.Trials.Last();
        Learn(new(id, target, choice.Exit.Goal.Move, trial.Effect) { GainedFact = slot?.Gain(trial) });
        return trial;
    }

    void Learn(SurveyEvidence item)
    {
        if (!Enum.IsDefined(item.Effect) || !candidates.TryGetValue(item.Id, out var list))
            throw new InvalidDataException("Unknown evidence.");
        var c = list.Single(x => x.Exit.Goal.Move == item.Move && TargetAt(item.Id, x.Exit.Key) == item.Target);
        if (item.GainedFact != null &&
            (item.Effect is not (ObjectEffect.InventoryChange or ObjectEffect.Linked) ||
             Slot(item.Move) is not {} slot || !slot.Occupied(item.GainedFact) ||
             !frames[item.Id].Hud.Any(h => h.Kind == ChannelKind.Slot && h.Name == slot.Name && h.Appearance == slot.Empty)))
            throw new InvalidDataException("Incompatible inventory evidence.");
        var key = (item.Id, c.Exit.Key);
        if (evidence.TryGetValue(key, out var previous) && Strong(previous)) return;
        evidence[key] = item;
        if (Strong(item))
        {
            var binding = (item.Target.Shape, item.Move);
            links[binding] = links.GetValueOrDefault(binding) + 1;
        }
    }

    // Substantial weight for controlled links. A raw slot change is only a reason
    // to investigate a shape, and is never imported as a paired result.
    public IEnumerable<Choice> Investigations()
    {
        var used = survey.Orders.GroupBy(t => t.Key).ToDictionary(g => g.Key, g => g.Count());
        var recent = survey.Orders.TakeLast(25).Select(t => t.Id).ToHashSet();
        var hints = new HashSet<(string, string)>();
        foreach (var change in State.Changes)
        {
            if (change.From.Kind != ChannelKind.Slot || !candidates.TryGetValue(change.Before, out var options)) continue;
            var matches = options.Where(c => adapter.Tried(c.Source, c.Exit, survey.Nodes[change.After])).Take(2).ToArray();
            if (matches.Length == 1 && Slot(matches[0].Exit.Goal.Move) == null)
                hints.Add((targets[(change.Before, matches[0].Exit.Key)].Shape, matches[0].Exit.Goal.Move));
        }
        var shapeAttempts = new Dictionary<(string, string), int>();
        foreach (var t in survey.Orders)
            if (TargetAt(t.Id, t.Key) is {} p)
            {
                var move = candidates[t.Id].First(c => c.Exit.Key == t.Key).Exit.Goal.Move;
                var binding = (p.Shape, move);
                shapeAttempts[binding] = shapeAttempts.GetValueOrDefault(binding) + 1;
            }
        foreach (var (id, list) in candidates)
        {
            if (recent.Contains(id)) continue;
            foreach (var c in list)
            {
                var key = c.Exit.Key;
                if (used.ContainsKey(key)) continue;
                var patch = targets[(id, key)];
                var binding = (patch.Shape, c.Exit.Goal.Move);
                var result = evidence.GetValueOrDefault((id, key));
                if (result?.Effect == ObjectEffect.Unchanged) continue;
                var status = Assess(c);
                if (status is PickupStatus.Moving or PickupStatus.NoGain) continue;
                // Single sightings often include transient actors. Prefer repeated but
                // uncommon features over both one-off effects and wallpaper.
                double score = c.Score + (result != null && Strong(result) ? 10 : 0)
                    - (status == PickupStatus.RepeatedPattern ? 5 : 0)
                    + (status == PickupStatus.InventoryOnly ? 4 : 0)
                    + (links.ContainsKey(binding) ? 2 : 0) + (hints.Contains(binding) ? 1 : 0)
                    - (frequency[patch.Shape] == 1 ? 2 : Math.Log(1 + frequency[patch.Shape]) * .45)
                    - 2 * Math.Log(1 + shapeAttempts.GetValueOrDefault(binding));
                yield return c with { Score = score };
            }
        }
    }

    public IEnumerable<Choice> Movement()
    {
        var recent = survey.Orders.TakeLast(40).Where(t => frames.ContainsKey(t.Id))
            .Select(t => World.Locations[t.Id].Place).ToHashSet();
        foreach (var c in survey.Rank(true, PassageKey))
        {
            int id = c.Source.Id;
            if (!frames.ContainsKey(id)) { yield return c; continue; }
            var goal = c.Exit.Goal;
            if (Traversed(c)) continue;
            bool seen = World.Visited(id, goal.X, goal.Y, State.Context(id));
            yield return c with { Score = c.Score - (seen ? 6 : 0) - (recent.Contains(World.Locations[id].Place) ? 3 : 0) };
        }
    }

    public Choice? Select(Func<Choice, bool>? eligible = null)
    {
        int turn = survey.Orders.Count % 4;
        eligible ??= _ => true;
        Choice? Explore() => Movement().Where(eligible).MaxBy(c => c.Score +
            (turn == 2 && c.Exit.Goal.Kind is ("Wall" or "Gap" or "Frontier") ? 8 : 0));
        Choice? Test() => Investigations().Where(eligible).MaxBy(c => c.Score);
        return turn % 2 == 0 ? Explore() ?? Test() : Test() ?? Explore();
    }

    public Ticket TicketFor(Choice best, int episode, int latest)
    {
        var key = PassageKey(best.Source.Id, best.Exit.Key);
        int attempt = survey.Orders.Count(t => PassageKey(t.Id, t.Key) == key);
        return new(best.Source.Id, best.Exit.Key, adapter.Guide(best.Source, best.Exit, attempt), episode, latest);
    }

    public Ticket? Pick(int episode, int latest) =>
        Select() is {} choice ? TicketFor(choice, episode, latest) : null;

    public LearningArchive Save() => new(1, adapter.Scope, adapter.Width, adapter.Height, adapter.Grid,
        frames.Values.ToArray(), evidence.Values.ToArray());

    public static InteractionExplorer Restore(CheckpointExplorer survey, LearningArchive archive)
    {
        var a = survey.Adapter;
        if (archive.Version != 1 || archive.Scope != a.Scope || archive.Width != a.Width ||
            archive.Height != a.Height || archive.Grid != a.Grid)
            throw new InvalidDataException("Incompatible learning archive.");
        var result = new InteractionExplorer(survey);
        foreach (var frame in archive.Frames) result.Observe(frame);
        foreach (var item in archive.Evidence) result.Learn(item);
        return result;
    }
}
