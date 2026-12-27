using Nullref.HireHub.Services.Core.Features.Analytics.Models;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>
/// The rules of the GP concentration treemap (Chunk 65b), pure so they are testable without a database.
///
/// <b>GP.</b> The GP of an assignment in the range is the spread of <see cref="SpreadRules"/> (the unrounded sum of the daily shares of its weekly margin), so the total equals the spread report's <c>TotalSpread</c> for the same range and inputs. An assignment with no
/// usable rates on any day of the range is counted in <see cref="GpConcentrationReportModel.AssignmentsWithoutRates"/> and is in no block.
///
/// <b>Grouping.</b> Client first (<see cref="SpreadQueries.ClientGroup"/>), then facility (the keys of <see cref="SpreadQueries.FacilityGroup"/>, free-text facilities grouping by their text; the cell is named by the facility alone, as its client is the block around it). Both levels are fixed per assignment.
///
/// <b>Small N.</b> A client with fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> assignments (the No-client block included) is folded into one "Other clients" block with no facilities; inside a client, facilities with fewer than the minimum
/// are folded into one "Other facilities" cell; a report with fewer assignments in all is reduced to its N. The top-client callout never names a folded block.
/// </summary>
public static class GpConcentrationRules
{
    public const string OtherClientsKey = "other-clients";
    public const string OtherClientsName = "Other clients";
    public const string OtherFacilitiesKey = "other-facilities";
    public const string OtherFacilitiesName = "Other facilities";

    private sealed class FacilityBucket
    {
        public SpreadGroup Group { get; init; }
        public string Name { get; init; } = string.Empty;
        public Guid? FacilityId { get; init; }
        public decimal Gp { get; set; }
        public int Count { get; set; }
    }

    private sealed class ClientBucket
    {
        public SpreadGroup Group { get; init; }
        public Guid? ClientId { get; init; }
        public decimal Gp { get; set; }
        public int Count { get; set; }
        public Dictionary<string, FacilityBucket> Facilities { get; } = [];
    }

    public static GpConcentrationReportModel Build(IEnumerable<SpreadSource> sources, DateOnly from, DateOnly to)
    {
        var minimum = AnalyticsSuppressionHelper.MinimumSampleSize;
        var clients = new Dictionary<string, ClientBucket>();
        var counted = 0;
        var withoutRates = 0;
        decimal total = 0m;

        foreach (var source in sources)
        {
            var totals = SpreadRules.TotalsIn(source.Assignment, from, to);
            if (totals.Days == 0)
            {
                if (source.Assignment.End >= from && source.Assignment.Start <= to)
                    withoutRates++;
                continue;
            }

            counted++;
            total += totals.Spread;
            var clientGroup = SpreadQueries.ClientGroup(source);
            if (!clients.TryGetValue(clientGroup.Key, out var client))
                clients[clientGroup.Key] = client = new ClientBucket { Group = clientGroup, ClientId = source.ClientId };

            client.Gp += totals.Spread;
            client.Count++;

            var facilityGroup = SpreadQueries.FacilityGroup(source);
            if (!client.Facilities.TryGetValue(facilityGroup.Key, out var facility))
                client.Facilities[facilityGroup.Key] = facility = new FacilityBucket { Group = facilityGroup, FacilityId = source.FacilityId, Name = source.FacilityId != null ? source.FacilityName ?? "Unnamed facility" : facilityGroup.Name };

            facility.Gp += totals.Spread;
            facility.Count++;
        }

        var report = new GpConcentrationReportModel
        {
            ReportType = ReportTypeConstants.Activity,
            From = from,
            To = to,
            MinimumSampleSize = minimum,
            AssignmentCount = counted,
            AssignmentsWithoutRates = withoutRates,
            IsSuppressed = counted < minimum,
        };

        if (report.IsSuppressed)
            return report;

        report.TotalGp = Round2(total);

        var named = clients.Values.Where(x => x.Count >= minimum && !x.Group.IsUnassigned).OrderByDescending(x => x.Gp).ThenByDescending(x => x.Count).ThenBy(x => x.Group.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Group.Key, StringComparer.Ordinal).ToList();
        var unassigned = clients.Values.Where(x => x.Count >= minimum && x.Group.IsUnassigned).ToList();
        var folded = clients.Values.Where(x => x.Count < minimum).ToList();

        foreach (var client in named)
            report.Clients.Add(ToModel(client, total, minimum));

        if (folded.Count > 0)
        {
            report.Clients.Add(new GpConcentrationClientModel
            {
                Key = OtherClientsKey,
                Name = OtherClientsName,
                IsOther = true,
                AssignmentCount = folded.Sum(x => x.Count),
                Gp = Round2(folded.Sum(x => x.Gp)),
                Share = Share(folded.Sum(x => x.Gp), total),
            });
        }

        foreach (var client in unassigned)
            report.Clients.Add(ToModel(client, total, minimum));

        if (named.Count > 0)
        {
            report.TopClientName = named[0].Group.Name;
            report.TopClientShare = Share(named[0].Gp, total);
            report.TopThreeShare = Share(named.Take(3).Sum(x => x.Gp), total);
        }

        return report;
    }

    private static GpConcentrationClientModel ToModel(ClientBucket client, decimal total, int minimum)
    {
        var model = new GpConcentrationClientModel
        {
            Key = client.Group.Key,
            ClientId = client.ClientId,
            Name = client.Group.Name,
            IsUnassigned = client.Group.IsUnassigned,
            AssignmentCount = client.Count,
            Gp = Round2(client.Gp),
            Share = Share(client.Gp, total),
        };

        var big = client.Facilities.Values.Where(x => x.Count >= minimum).OrderByDescending(x => x.Gp).ThenByDescending(x => x.Count).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Group.Key, StringComparer.Ordinal).ToList();
        foreach (var facility in big)
        {
            model.Facilities.Add(new GpConcentrationFacilityModel
            {
                Key = facility.Group.Key,
                FacilityId = facility.FacilityId,
                Name = facility.Name,
                AssignmentCount = facility.Count,
                Gp = Round2(facility.Gp),
                ShareOfClient = Share(facility.Gp, client.Gp),
            });
        }

        var small = client.Facilities.Values.Where(x => x.Count < minimum).ToList();
        if (small.Count > 0)
        {
            model.Facilities.Add(new GpConcentrationFacilityModel
            {
                Key = OtherFacilitiesKey,
                Name = OtherFacilitiesName,
                IsOther = true,
                AssignmentCount = small.Sum(x => x.Count),
                Gp = Round2(small.Sum(x => x.Gp)),
                ShareOfClient = Share(small.Sum(x => x.Gp), client.Gp),
            });
        }

        return model;
    }

    private static decimal Share(decimal part, decimal whole) => whole > 0 ? Math.Round(part / whole, 3, MidpointRounding.AwayFromZero) : 0m;

    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
