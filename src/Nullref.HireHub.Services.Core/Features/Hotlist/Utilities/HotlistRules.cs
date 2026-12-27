using Nullref.HireHub.Services.Core.Features.Hotlist.Models;

namespace Nullref.HireHub.Services.Core.Features.Hotlist.Utilities;

/// <summary>
/// The pure rules of hotlists (Chunk 59b): the one-of check, name cleaning and the reorder arithmetic. No database here, so each is tested alone.
/// </summary>
public static class HotlistRules
{
    /// <summary>At most this many entries per bulk call, the same cap as every other bulk action (tickets, tags).</summary>
    public const int MaxBatch = 200;

    /// <summary>Exactly one of the three targets is set. A hotlist item is a candidate, a job or a client contact: never none, never two.</summary>
    public static bool HasExactlyOneTarget(Guid? candidateId, Guid? jobId, Guid? clientContactId)
        => (candidateId != null ? 1 : 0) + (jobId != null ? 1 : 0) + (clientContactId != null ? 1 : 0) == 1;

    /// <summary>Which kind an item is, or null when it does not have exactly one target.</summary>
    public static HotlistItemKindConstants? KindOf(Guid? candidateId, Guid? jobId, Guid? clientContactId)
    {
        if (!HasExactlyOneTarget(candidateId, jobId, clientContactId))
            return null;
        return candidateId != null ? HotlistItemKindConstants.Candidate : jobId != null ? HotlistItemKindConstants.Job : HotlistItemKindConstants.ClientContact;
    }

    /// <summary>The name or description as stored: trimmed, blank = null.</summary>
    public static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// The new order of a list after moving <paramref name="selected"/>. <paramref name="order"/> is the whole list; <paramref name="visible"/> are the entries the caller can see, so "up" and "down" jump to the neighbour they can
    /// see rather than swapping with an entry they cannot (which would look like nothing happened). The selected entries keep their order among themselves; an entry that is not in the list is ignored.
    /// </summary>
    public static List<Guid> Move(IReadOnlyList<Guid> order, IReadOnlySet<Guid> selected, IReadOnlySet<Guid> visible, HotlistMoveDirectionConstants direction)
    {
        var result = order.ToList();
        var chosen = result.Where(selected.Contains).ToList();
        if (chosen.Count == 0)
            return result;

        switch (direction)
        {
            case HotlistMoveDirectionConstants.Top:
                return chosen.Concat(result.Where(x => !selected.Contains(x))).ToList();
            case HotlistMoveDirectionConstants.Bottom:
                return result.Where(x => !selected.Contains(x)).Concat(chosen).ToList();
            case HotlistMoveDirectionConstants.Up:
                foreach (var id in chosen)
                {
                    var index = result.IndexOf(id);
                    var target = -1;
                    for (var i = index - 1; i >= 0; i--)
                    {
                        if (!selected.Contains(result[i]) && visible.Contains(result[i]))
                        {
                            target = i;
                            break;
                        }
                    }

                    if (target < 0)
                        continue;
                    result.RemoveAt(index);
                    result.Insert(target, id);
                }

                return result;
            default:
                foreach (var id in Enumerable.Reverse(chosen))
                {
                    var index = result.IndexOf(id);
                    var target = -1;
                    for (var i = index + 1; i < result.Count; i++)
                    {
                        if (!selected.Contains(result[i]) && visible.Contains(result[i]))
                        {
                            target = i;
                            break;
                        }
                    }

                    if (target < 0)
                        continue;
                    result.RemoveAt(index);
                    result.Insert(target, id);
                }

                return result;
        }
    }
}
