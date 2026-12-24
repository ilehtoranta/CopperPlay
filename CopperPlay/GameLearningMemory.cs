using System.Security.Cryptography;
using System.Text;

namespace CopperPlay;

/// <summary>Opaque, domain-separated identity supplied by the simulator host.
/// It includes the edition and control configuration when known. Do not use a game name alone.</summary>
public static class GameMemoryScope
{
    public static bool Valid(string? key) => key is { Length:64 } &&
        key.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    public static string Fingerprint(string domain,ReadOnlySpan<byte> identity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);
        if(domain.Length>256 || identity.IsEmpty)
            throw new ArgumentException("Expected a bounded domain and nonempty identity.");
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData("CopperPlay/scope/v1\0"u8);
        var label=Encoding.UTF8.GetBytes(domain);
        Span<byte> length=stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length,label.Length);
        hash.AppendData(length);
        hash.AppendData(label);
        hash.AppendData(identity);
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}

/// <summary>Physical input names, sensory predictions, routes and recovery data belong to this scope only.</summary>
public sealed record GameSkillMemory(string Scope,SkillMemory Skills)
{
    public SkillMemory Open(string scope)
    {
        if(!GameMemoryScope.Valid(scope) || Scope!=scope || Skills is not {Version:1})
            throw new InvalidDataException("Game skill memory belongs to a different or unsupported scope.");
        return Skills;
    }
}

public enum LearningProcedure
{
    DiscoverControl,
    VaryDuration,
    RecheckControl
}

/// <summary>Only an abstract procedure and the result of an independent verification are shareable.
/// The two identities are opaque hashes; there is deliberately no action, picture, timing, route or payload.</summary>
public sealed record ProcedureObservation(string Game,string Evidence,LearningProcedure Procedure,bool Confirmed);

/// <summary>Bounded transferable experience of how to investigate a game, not how to play it.</summary>
public sealed class GeneralLearningMemory
{
    public const int Limit=512;
    public int Version {get;init;}=1;
    public List<ProcedureObservation> Observations {get;init;}=[];

    public bool Valid() => Version==1 && Observations is {Count:<=Limit} &&
        Observations.All(o=>o!=null && GameMemoryScope.Valid(o.Game) && GameMemoryScope.Valid(o.Evidence) &&
            Enum.IsDefined(o.Procedure)) &&
        Observations.Select(o=>(o.Game,o.Evidence)).Distinct().Count()==Observations.Count;

    /// <summary>
    /// Record the outcome of an independent, complete verification, not an unverified prediction.
    /// Hosts must give the same verification the same key even after replay.
    /// </summary>
    public bool Record(ProcedureObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if(!Valid() || !GameMemoryScope.Valid(observation.Game) || !GameMemoryScope.Valid(observation.Evidence) ||
            !Enum.IsDefined(observation.Procedure))
            throw new InvalidDataException("Invalid procedural evidence.");
        if(Observations.Any(o=>o.Game==observation.Game && o.Evidence==observation.Evidence))
            return false;
        Observations.Add(observation);
        if(Observations.Count>Limit) Observations.RemoveAt(0);
        return true;
    }

    /// <summary>
    /// Small tie-breaking preference from at least two other independently measured games.
    /// Weight games equally so extensive practice on one game cannot dominate the others.
    /// Zero means no transferable evidence; this is responsiveness, not gameplay success.
    /// </summary>
    public double Preference(string? currentGame,LearningProcedure procedure)
    {
        if(!GameMemoryScope.Valid(currentGame) || !Enum.IsDefined(procedure)) return 0;
        var games=Observations.Where(o=>o.Game!=currentGame && o.Procedure==procedure)
            .GroupBy(o=>o.Game).Where(g=>g.Count()>=2)
            .Select(g=>(g.Count(o=>o.Confirmed)+1d)/(g.Count()+2d)).ToArray();
        return games.Length<2 ? 0 : games.Average()-.5;
    }
}
