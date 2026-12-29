using LazyCrafter.Core.Model;

namespace LazyCrafter.Core;

/// <summary>
/// The dispatcher's own planning objects: the recipe graph, the venture resolver and the tiering built on both.
/// <para>
/// The ingredient tree needs only the graph and asks for it from Draw, usually before anything was planned. The
/// other two are therefore created on first use, each on its own: a graph that already exists says nothing about
/// whether they do. Not thread-safe; main thread only, like the dispatcher that owns it.
/// </para>
/// </summary>
public sealed class DispatchCore(IGameData data)
{
    private VentureResolver? _ventures;
    private Tiering? _tiering;

    public RecipeGraph Graph { get; } = new(data);

    public VentureResolver Ventures => _ventures ??= new VentureResolver(data);

    /// <summary>The tiering, created with the arguments of the first call and reused after that.</summary>
    public Tiering TieringFor(IReadOnlyList<RetainerStats> retainers, IReadOnlySet<uint>? gatheredItems) =>
        _tiering ??= new Tiering(Graph, new SourceClassifier(data, Graph, Ventures, retainers, gatheredItems));
}
