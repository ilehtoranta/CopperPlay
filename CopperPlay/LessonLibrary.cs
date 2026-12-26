using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CopperPlay;

// Origin identifies the exact simulator snapshot, including any prerequisite and held inputs.
public sealed record LessonContext(string Scope, string Origin, string Objective);

// Source identifies one verification (for example a recording and node), even after reopening it.
public sealed record LessonProof(string Source, string Check, string? Limit = null, string? Next = null,
    string? Cue = null);

public sealed record LessonStep(string Control, string Target, string Timing, string Inputs,
    string Observation, int Fields)
{
    // Display labels are advisory. Match the complete canonical input and picture, including releases.
    public static LessonStep FromTrace(DemonstrationStep step)
    {
        var input = SequenceSpec.Copy(step.Input);
        var identity = GameMemoryScope.Fingerprint("lesson/hold/v1", JsonSerializer.SerializeToUtf8Bytes(input));
        return new(string.Join("+", input.Held), FormattableString.Invariant($"{input.X},{input.Y}"),
            "hold", identity, step.Outcome, input.Fields);
    }
}

public sealed record Lesson(LessonContext Context, string Opening, LessonProof Proof,
    [property: JsonRequired] string? Failure, IReadOnlyList<LessonStep> Steps)
{
    [JsonIgnore]
    public bool Succeeded => Failure == null;
}

/// <summary>One game's verified routes. Hosts persist Encode() and supply the current scope on Open().</summary>
public sealed class LessonLibrary
{
    public const int MaxPerOutcome = 128, MaxSteps = 512, MaxBytes = 4 * 1024 * 1024;
    private const int Version = 1;
    // Reserve room for the envelope, checksum and separators. Failures cannot evict successes.
    private const int CategoryBytes = (MaxBytes - 1024) / 2;
    private sealed record Archive(int Version, string Scope, Lesson[] Lessons);
    private readonly List<(Lesson Lesson, int Bytes)> entries = [];
    public string Scope { get; }

    public LessonLibrary(string scope)
    {
        if (!GameMemoryScope.Valid(scope)) throw new ArgumentException("Expected a game fingerprint.", nameof(scope));
        Scope = scope;
    }

    private static bool Text(string? value, int max) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= max;

    private bool MatchesGame(LessonContext? context) => context != null && context.Scope == Scope &&
        GameMemoryScope.Valid(context.Origin) && Text(context.Objective, 700);

    public Lesson[] Find(LessonContext context)
    {
        if (!MatchesGame(context)) throw new InvalidDataException("Invalid lesson context or different game.");
        return entries.Where(e => e.Lesson.Context == context).Select(e => e.Lesson).ToArray();
    }

    /// <summary>
    /// Learn from an independently checked progress edge. Supply actual holds and picture
    /// digests from a fresh replay. An uncertain report or replay by itself is insufficient.
    /// </summary>
    public bool VerifyTrace(LessonContext context, LessonProof proof, ProgressEdge edge,
        IReadOnlySet<string> controls, IReadOnlyList<DemonstrationStep> applied, Func<bool> confirmOutcome)
    {
        if (!MatchesGame(context) || edge.From != context.Origin || edge.Objective != context.Objective ||
            !edge.Valid(controls) || edge.Result == ProgressResult.Uncertain ||
            edge.Trace.Length > MaxSteps || applied.Count != edge.Trace.Length) return false;
        var steps = edge.Trace.Select(LessonStep.FromTrace).ToArray();
        for (int i = 0; i < steps.Length; i++)
            if (steps[i] != LessonStep.FromTrace(applied[i])) return false;
        if (!confirmOutcome()) return false;
        return Remember(new(context, edge.From, proof, edge.Verified() ? null : edge.Evidence, steps));
    }

    private bool Valid(Lesson? lesson) => lesson != null && MatchesGame(lesson.Context) &&
        GameMemoryScope.Valid(lesson.Opening) && lesson.Proof is { } proof &&
        Text(proof.Source, 256) && Text(proof.Check, 360) &&
        (proof.Cue == null || Text(proof.Cue, 360)) &&
        (proof.Limit == null || Text(proof.Limit, 360)) && (proof.Next == null || Text(proof.Next, 360)) &&
        (lesson.Failure == null || Text(lesson.Failure, 256)) &&
        lesson.Steps is { Count: > 0 and <= MaxSteps } &&
        lesson.Steps.All(s => s != null && s.Control is { Length: <= 256 } &&
            s.Target is { Length: <= 256 } && s.Timing is { Length: <= 256 } &&
            GameMemoryScope.Valid(s.Inputs) && GameMemoryScope.Valid(s.Observation) && s.Fields > 0);

    internal bool Remember(Lesson lesson, bool loading = false)
    {
        if (!Valid(lesson)) throw new InvalidDataException("Invalid lesson evidence.");
        if (entries.Any(e => e.Lesson.Proof.Source == lesson.Proof.Source)) return false;
        int bytes = JsonSerializer.SerializeToUtf8Bytes(lesson).Length;
        if (bytes > CategoryBytes) throw new InvalidDataException("Oversized lesson.");
        var group = entries.Where(e => e.Lesson.Succeeded == lesson.Succeeded).ToArray();
        int total = bytes + group.Sum(e => e.Bytes);
        for (int i = 0; group.Length - i >= MaxPerOutcome || total > CategoryBytes; i++)
        {
            if (loading) throw new InvalidDataException("Oversized lesson archive.");
            entries.Remove(group[i]);
            total -= group[i].Bytes;
        }
        entries.Add((lesson with { Steps = Array.AsReadOnly(lesson.Steps.ToArray()) }, bytes));
        return true;
    }

    public byte[] Encode()
    {
        var archive = new Archive(Version, Scope, entries.Select(e => e.Lesson).ToArray());
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(archive);
        return [.. SHA256.HashData(body), .. body];
    }

    public static LessonLibrary Open(byte[] bytes, string scope)
    {
        if (bytes is not { Length: > 32 and <= MaxBytes } || !GameMemoryScope.Valid(scope) ||
            !SHA256.HashData(bytes.AsSpan(32)).AsSpan().SequenceEqual(bytes.AsSpan(0, 32)))
            throw new InvalidDataException("Damaged lesson archive or invalid scope.");

        Archive? archive;
        try { archive = JsonSerializer.Deserialize<Archive>(bytes.AsSpan(32)); }
        catch (JsonException ex) { throw new InvalidDataException("Malformed lesson archive.", ex); }
        if (archive?.Version != Version || archive.Scope != scope ||
            archive.Lessons is not { Length: <= 2 * MaxPerOutcome })
            throw new InvalidDataException("Incompatible lesson archive.");

        var library = new LessonLibrary(scope);
        foreach (var lesson in archive.Lessons)
            if (!library.Remember(lesson, loading: true))
                throw new InvalidDataException("Duplicate lesson source.");
        return library;
    }
}

// Snapshot the advice at the start of the episode. Each child inherits only routes that
// agree on every preceding experiment, input, picture, duration and observed condition.
internal sealed class LessonRecall<T>
{
    private readonly LessonLibrary library;
    private readonly LessonContext context;
    private readonly Func<T, string> inputKey;
    private readonly string opening;
    private readonly List<LessonStep> steps = [];
    private readonly Dictionary<int, Lesson[]> matches = [];

    internal LessonRecall(LessonLibrary library, LessonContext context, Func<T, string> inputKey,
        string state, Observation root)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(inputKey);
        this.library = library;
        this.context = context;
        this.inputKey = inputKey;
        opening = Digest("opening", new { state, root.Conditions });
        var available = library.Find(context).Where(l => l.Opening == opening).ToArray();
        if (available.Length > 0) matches.Add(0, available);
    }

    private static string Digest<V>(string domain, V value) =>
        GameMemoryScope.Fingerprint("lesson/v1/" + domain, JsonSerializer.SerializeToUtf8Bytes(value));

    private string Inputs(Experiment<T> action)
    {
        string[] keys = action.Inputs.Select(inputKey).ToArray();
        if (keys.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("A lesson needs a stable key for each input.");
        return Digest("inputs", keys);
    }

    internal void Record(int id, Position<T> node, string state)
    {
        var a = node.Action!;
        var result = node.Result;
        var observation = Digest("observation", new { state, result.After.Conditions, result.Pictures });
        var step = new LessonStep(a.Control, a.Target, a.Timing, Inputs(a), observation, result.Elapsed);
        steps.Add(step);
        if (!matches.TryGetValue(node.Parent, out var prior)) return;
        var next = prior.Where(l => l.Steps.Count > node.Depth && l.Steps[node.Depth - 1] == step).ToArray();
        if (next.Length > 0) matches.Add(id, next);
    }

    internal bool HasSuccess(int id) => matches.TryGetValue(id, out var routes) && routes.Any(l => l.Succeeded);

    // Independent repetitions do not multiply priority. A conflicting verdict abstains.
    // A loss identifies the final decision under this prefix, not every setup move.
    internal int Preference(int id, int depth, Experiment<T> action)
    {
        if (!matches.TryGetValue(id, out var routes)) return 0;
        string? key = null;
        bool success = false, failure = false;
        foreach (var route in routes)
        {
            var step = route.Steps[depth];
            if (step.Control != action.Control || step.Target != action.Target || step.Timing != action.Timing ||
                step.Inputs != (key ??= Inputs(action))) continue;
            if (route.Succeeded) success = true;
            else if (depth + 1 == route.Steps.Count) failure = true;
        }
        return success.CompareTo(failure);
    }

    internal bool VerifyAndRemember(int id, EpisodeSearch<T> tree, LessonProof proof, string? failure,
        IEnumerable<ColdStep<T>> replay, Func<bool> confirmOutcome)
    {
        var path = new Stack<int>();
        for (int i = id; i > 0; i = tree.Positions[i].Parent) path.Push(i);
        // Check the applied controls against the original per-experiment fingerprints.
        // Different inputs can land on identical pictures at every observation boundary.
        using var actual = replay.GetEnumerator();
        foreach (int i in path)
        {
            var pictures = tree.Positions[i].Result.Pictures;
            var keys = new string[pictures.Length];
            for (int j = 0; j < pictures.Length; j++)
            {
                if (!actual.MoveNext() || string.IsNullOrEmpty(pictures[j]) ||
                    actual.Current == null || actual.Current.Picture != pictures[j]) return false;
                keys[j] = inputKey(actual.Current.Input);
            }
            if (Digest("inputs", keys) != steps[i - 1].Inputs) return false;
        }
        if (actual.MoveNext() || !confirmOutcome()) return false;
        return library.Remember(new(context, opening, proof, failure, path.Select(i => steps[i - 1]).ToArray()));
    }
}
