using System.Linq.Expressions;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Filtering;

/// <summary>
/// Compiles a validated FilterNodeModel into a LINQ predicate over Ticket (TIER0-CHUNK5-SPEC.md §6).
/// Ticket is the only subject this chunk (spec §0 Decision 1) — a second subject gets its own
/// evaluator when it has a real caller, not a generic Apply&lt;T&gt; built ahead of need.
///
/// Apply is async, which TIER0-CHUNK5-SPEC.md's §6 signature wasn't: a StageHistory node cannot
/// be compiled as a correlated Any() subquery inside the same hand-built expression tree as the
/// rest of the predicate — EF Core's NavigationExpandingExpressionVisitor cannot translate a
/// manually assembled Expression.Call(Queryable.Any, ...) that closes over the outer Ticket
/// parameter this way (confirmed against the InMemory provider: it produces an untranslatable
/// "NavigationTreeExpression" wrapping the outer parameter reference). Real C#-compiled
/// `context.Set.Any(h => h.TicketId == t.Id)` syntax works fine; a hand-assembled Expression
/// tree with the identical shape does not, at least not without infrastructure this evaluator
/// has no reason to build. Instead, each StageHistory node is resolved eagerly — one extra
/// query per node, bounded by FilterNodeModel.MaxNodeCount — into a concrete list of matching
/// TicketIds, which folds into the rest of the predicate as a plain Contains/IN check. This is
/// a deliberate, documented deviation from the spec's literal (synchronous) signature; see
/// Services.Core/AGENTS.md.
///
/// Callers must pass an already-validated FilterNodeModel (TicketListQueryModel/SavedView both
/// validate on the way in via CONVENTIONS.md A5's .Validate()) — this evaluator does not
/// re-validate shape and will throw an unhandled exception on a malformed node rather than a
/// friendly RequestValidationException.
/// </summary>
public interface ITicketFilterEvaluator
{
    Task<IQueryable<Ticket>> Apply(IQueryable<Ticket> tickets, FilterNodeModel? node, TenantDataContextType context);
}

[ScopedLifetime]
public class TicketFilterEvaluator : ITicketFilterEvaluator
{
    public async Task<IQueryable<Ticket>> Apply(IQueryable<Ticket> tickets, FilterNodeModel? node, TenantDataContextType context)
    {
        if (node == null) return tickets;

        var parameter = Expression.Parameter(typeof(Ticket), "t");
        var body = await Build(node, parameter, context);
        var predicate = Expression.Lambda<Func<Ticket, bool>>(body, parameter);
        return tickets.Where(predicate);
    }

    private async Task<Expression> Build(FilterNodeModel node, ParameterExpression t, TenantDataContextType context)
    {
        switch (node.NodeType)
        {
            case FilterNodeTypeConstants.And:
                {
                    Expression result = null!;
                    foreach (var clause in node.Clauses!)
                    {
                        var clauseExpr = await Build(clause, t, context);
                        result = result == null ? clauseExpr : Expression.AndAlso(result, clauseExpr);
                    }
                    return result;
                }

            case FilterNodeTypeConstants.Or:
                {
                    Expression result = null!;
                    foreach (var clause in node.Clauses!)
                    {
                        var clauseExpr = await Build(clause, t, context);
                        result = result == null ? clauseExpr : Expression.OrElse(result, clauseExpr);
                    }
                    return result;
                }

            case FilterNodeTypeConstants.Not:
                return Expression.Not(await Build(node.Clauses![0], t, context));

            case FilterNodeTypeConstants.Compare:
                return node.Field switch
                {
                    FilterFieldConstants.LicensedIn => await BuildLicensedIn(node, t, context),
                    FilterFieldConstants.WithinMilesOf => await BuildWithinMilesOf(node, t, context),
                    _ => BuildCompare(node, t),
                };

            case FilterNodeTypeConstants.StageHistory:
                return await BuildStageHistory(node, t, context);

            default:
                throw new ArgumentOutOfRangeException(nameof(node), node.NodeType, "Unrecognised FilterNodeTypeConstants.");
        }
    }

    private static Expression BuildCompare(FilterNodeModel node, ParameterExpression t)
    {
        var field = node.Field!.Value;
        var op = node.Operator!.Value;

        // CurrentStageKind, ClientId and FacilityId are the fields that aren't a direct Ticket property. Chunk 57b: the client and the facility are the ticket's JOB's (Ticket.Job.FacilityId, and
        // Ticket.Job.ClientFacility.ClientId), read as nullable Guids because a job may have no facility yet (and then no client): IsNull keeps those, Equals / In never match them.
        Expression left = field switch
        {
            FilterFieldConstants.CurrentStageKind => Expression.Property(Expression.Property(t, nameof(Ticket.CurrentStage)), nameof(PipelineStage.Kind)),
            FilterFieldConstants.FacilityId => Expression.Property(Expression.Property(t, nameof(Ticket.Job)), nameof(Job.FacilityId)),
            FilterFieldConstants.ClientId => Expression.Convert(
                Expression.Property(Expression.Property(Expression.Property(t, nameof(Ticket.Job)), nameof(Job.ClientFacility)), nameof(Facility.ClientId)),
                typeof(Guid?)),
            _ => Expression.Property(t, field switch
            {
                FilterFieldConstants.AssignedToUserId => nameof(Ticket.AssignedToUserId),
                FilterFieldConstants.CurrentStageId => nameof(Ticket.CurrentStageId),
                FilterFieldConstants.JobId => nameof(Ticket.JobId),
                FilterFieldConstants.CandidateId => nameof(Ticket.CandidateId),
                FilterFieldConstants.CreatedTimestamp => nameof(Ticket.CreatedTimestamp),
                FilterFieldConstants.ModifiedTimestamp => nameof(Ticket.ModifiedTimestamp),
                FilterFieldConstants.CurrentStageEnteredAt => nameof(Ticket.CurrentStageEnteredAt),
                _ => throw new ArgumentOutOfRangeException(nameof(node), field, "Unrecognised FilterFieldConstants."),
            }),
        };

        if (op is FilterOperatorConstants.IsNull or FilterOperatorConstants.IsNotNull)
        {
            var isNull = Expression.Equal(left, Expression.Constant(null, left.Type));
            return op == FilterOperatorConstants.IsNull ? isNull : Expression.Not(isNull);
        }

        if (op == FilterOperatorConstants.In)
        {
            // Expanded to an Or-chain of Equal comparisons rather than Enumerable.Contains: it
            // sidesteps having to build a runtime List<T> whose element type exactly matches
            // left.Type when left.Type is nullable (AssignedToUserId is Guid? — boxing a
            // non-null Nullable<Guid> produces a boxed Guid, not a boxed Guid?, so a naive
            // Contains<Guid?> over a constant list built from boxed values throws at expression-
            // build time). Equal-per-token via BuildConstant handles the nullable wrap correctly
            // and the token counts here are small (bounded by FilterNodeModel's own size cap).
            var tokens = ParseTokens(node.Value!);
            return tokens
                .Select(token => (Expression)Expression.Equal(left, BuildConstant(ParseSingle(field, token), left.Type)))
                .Aggregate(Expression.OrElse);
        }

        var right = BuildConstant(ParseSingle(field, node.Value!), left.Type);
        return op switch
        {
            FilterOperatorConstants.Equals => Expression.Equal(left, right),
            FilterOperatorConstants.NotEquals => Expression.NotEqual(left, right),
            FilterOperatorConstants.GreaterThan => Expression.GreaterThan(left, right),
            FilterOperatorConstants.LessThan => Expression.LessThan(left, right),
            FilterOperatorConstants.GreaterThanOrEqual => Expression.GreaterThanOrEqual(left, right),
            FilterOperatorConstants.LessThanOrEqual => Expression.LessThanOrEqual(left, right),
            _ => throw new ArgumentOutOfRangeException(nameof(node), op, "Unrecognised FilterOperatorConstants."),
        };
    }

    /// <summary>
    /// Chunk 53c: <c>LicensedIn</c> is not a Ticket column, it is a fact about the ticket's candidate (a Verified, unexpired licence for one of the states, a compact licence counting for every
    /// member state; see LicenceStateRules). Like StageHistory it is resolved eagerly, here into the ids of the candidates that match, and folds into the predicate as a plain Contains check on
    /// <c>Ticket.CandidateId</c>. Equals and In keep the tickets whose candidate is licensed there; NotEquals keeps the rest (including candidates with no licence at all). The same
    /// resolution serves saved views, board chips, automation conditions and transition rules, since they all come through this evaluator. An expired licence never matches.
    /// </summary>
    private static async Task<Expression> BuildLicensedIn(FilterNodeModel node, ParameterExpression t, TenantDataContextType context)
    {
        var states = ParseTokens(node.Value!);
        var candidateIds = await LicenceStateEngine.CandidateIdsLicensedIn(context, states, DateOnly.FromDateTime(DateTime.UtcNow));

        var containsMethod = typeof(Enumerable).GetMethods()
            .First(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(Guid));
        var licensed = Expression.Call(containsMethod, Expression.Constant(candidateIds, typeof(List<Guid>)), Expression.Property(t, nameof(Ticket.CandidateId)));
        return node.Operator == FilterOperatorConstants.NotEquals ? Expression.Not(licensed) : licensed;
    }

    /// <summary>
    /// Chunk 68c: <c>WithinMilesOf</c> is a fact about the ticket's candidate and its job's facility, not a Ticket column. Resolved eagerly like <see cref="BuildLicensedIn"/>, into ticket ids, and folded in as a plain Contains check.
    /// "50" measures the candidate's home ZIP centre to the job facility's ZIP centre (the stored point, else a lookup of its ZIP); "50@97201" measures it from that ZIP's centre (only the candidate point is read, inside a bounding box).
    /// The distance is the whole-mile number every screen prints. LessThanOrEqual keeps those at most that far, GreaterThan those farther; a ticket whose candidate or facility has no recognised ZIP is in neither list
    /// (so Not(...) of a node, being the plain complement, does keep them). Serves saved views, board chips, automation conditions and transition rules.
    /// </summary>
    private static async Task<Expression> BuildWithinMilesOf(FilterNodeModel node, ParameterExpression t, TenantDataContextType context)
    {
        if (!WithinMilesValue.TryParse(node.Value, out var miles, out var zip))
            throw new ArgumentOutOfRangeException(nameof(node), node.Value, "Unrecognised WithinMilesOf value.");
        var farther = node.Operator == FilterOperatorConstants.GreaterThan;
        var centroids = ZipCentroids.Shared;
        var ids = new List<Guid>();

        if (zip != null)
        {
            // From a ZIP: only the candidate's point matters. An unknown ZIP matches nobody.
            if (centroids.Find(zip) is { } origin)
            {
                var insideIds = (await GeoSearch.CandidatesWithin(context, origin, miles)).Select(x => x.Id).ToList();
                if (!farther)
                {
                    if (insideIds.Count > 0)
                        ids.AddRange(await context.Ticket.AsNoTracking().Where(x => insideIds.Contains(x.CandidateId)).Select(x => x.Id).ToListAsync());
                }
                else
                {
                    ids.AddRange(await context.Ticket.AsNoTracking()
                        .Where(x => x.Candidate!.HomeLatitude != null && x.Candidate.HomeLongitude != null && !insideIds.Contains(x.CandidateId))
                        .Select(x => x.Id)
                        .ToListAsync());
                }
            }
        }
        else
        {
            // Candidate to the job's facility: facilities are few, so their points are read once and the tickets with a candidate point and a facility are projected to four columns.
            var facilities = await context.Facility.AsNoTracking().Select(x => new { x.Id, x.Latitude, x.Longitude, x.PostalCode }).ToListAsync();
            var points = new Dictionary<Guid, GeoPoint>();
            foreach (var facility in facilities)
            {
                if (GeoPoints.ForFacility(facility.Latitude, facility.Longitude, facility.PostalCode, centroids) is { } point)
                    points[facility.Id] = point;
            }

            if (points.Count > 0)
            {
                var rows = await context.Ticket.AsNoTracking()
                    .Where(x => x.Candidate!.HomeLatitude != null && x.Candidate.HomeLongitude != null && x.Job!.FacilityId != null)
                    .Select(x => new { x.Id, FacilityId = x.Job!.FacilityId!.Value, Lat = x.Candidate!.HomeLatitude, Lon = x.Candidate.HomeLongitude })
                    .ToListAsync();
                foreach (var row in rows)
                {
                    if (!points.TryGetValue(row.FacilityId, out var facilityPoint) || GeoPoints.Of(row.Lat, row.Lon) is not { } home)
                        continue;
                    var distance = GeoPoints.Miles(home, facilityPoint);
                    if (farther ? distance > miles : distance <= miles)
                        ids.Add(row.Id);
                }
            }
        }

        var containsMethod = typeof(Enumerable).GetMethods()
            .First(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(Guid));
        return Expression.Call(containsMethod, Expression.Constant(ids, typeof(List<Guid>)), Expression.Property(t, nameof(Ticket.Id)));
    }

    /// <summary>
    /// Resolves a StageHistory node eagerly into the TicketIds it matches — see this class's own
    /// doc comment for why. Deliberately does NOT exclude WasSkipped rows: "was this ticket ever
    /// in stage X" (a saved-view filter question) is different from "did the funnel actually
    /// pass through stage X" (§3.2's conversion-counting rule) — see this method's note in
    /// Services.Core/AGENTS.md before reusing it for reporting.
    /// </summary>
    private static async Task<Expression> BuildStageHistory(FilterNodeModel node, ParameterExpression t, TenantDataContextType context)
    {
        var query = context.TicketStageTransition.AsNoTracking().AsQueryable();

        query = node.StageId != null
            ? query.Where(h => h.ToStageId == node.StageId.Value)
            : query.Where(h => h.ToStage!.Kind == node.StageKind!.Value);

        if (node.OccurredAfter != null)
            query = query.Where(h => h.OccurredAt > node.OccurredAfter!.Value);

        if (node.OccurredBefore != null)
            query = query.Where(h => h.OccurredAt < node.OccurredBefore!.Value);

        var matchingTicketIds = await query.Select(h => h.TicketId).Distinct().ToListAsync();

        var containsMethod = typeof(Enumerable).GetMethods()
            .First(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(Guid));
        var idsConstant = Expression.Constant(matchingTicketIds, typeof(List<Guid>));
        var idProperty = Expression.Property(t, nameof(Ticket.Id));
        return Expression.Call(containsMethod, idsConstant, idProperty);
    }

    /// <summary>
    /// Builds a Constant node holding <paramref name="rawValue"/> (always boxed as the field's
    /// underlying, non-nullable CLR type — see ParseSingle) typed as <paramref name="targetType"/>.
    /// When targetType is a Nullable&lt;T&gt; (only AssignedToUserId today), a direct
    /// Expression.Constant(rawValue, targetType) throws: boxing a non-null Nullable&lt;T&gt;
    /// produces a boxed T, not a boxed Nullable&lt;T&gt;, so the boxed value's runtime type never
    /// matches the requested nullable type. Building the Constant against the underlying type and
    /// wrapping it in Convert is the correct, EF-Core-translatable way to compare a nullable
    /// column to a non-null literal.
    /// </summary>
    private static Expression BuildConstant(object rawValue, Type targetType)
    {
        var underlying = Nullable.GetUnderlyingType(targetType);
        if (underlying == null) return Expression.Constant(rawValue, targetType);
        return Expression.Convert(Expression.Constant(rawValue, underlying), targetType);
    }

    private static string[] ParseTokens(string value) =>
        value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Always returns the field's underlying, non-nullable CLR type boxed as object —
    /// see BuildConstant for why nullability is handled at the expression layer, not here.</summary>
    private static object ParseSingle(FilterFieldConstants field, string token) => field switch
    {
        FilterFieldConstants.AssignedToUserId or FilterFieldConstants.CurrentStageId or
            FilterFieldConstants.JobId or FilterFieldConstants.CandidateId or FilterFieldConstants.ClientId or FilterFieldConstants.FacilityId => Guid.Parse(token),
        FilterFieldConstants.CreatedTimestamp or FilterFieldConstants.ModifiedTimestamp or
            FilterFieldConstants.CurrentStageEnteredAt => DateTime.Parse(token, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal),
        FilterFieldConstants.CurrentStageKind => Enum.Parse<StageKindConstants>(token, ignoreCase: true),
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unrecognised FilterFieldConstants."),
    };
}
