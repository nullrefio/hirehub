using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.RegularExpressions;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Geography.Services;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Geography;

/// <summary>Decision 9 (Chunk 68): the Local flag says "check your agency's stipend policy" and never gives tax advice. These words must not appear in anything the geography code produces.</summary>
public static class GeoWording
{
    private static readonly Regex[] Banned =
    [
        new(@"\btax(es|ed|able)?\b", RegexOptions.IgnoreCase),
        new(@"\bIRS\b", RegexOptions.IgnoreCase),
        new(@"\bper diem rules?\b", RegexOptions.IgnoreCase),
        new(@"\btax home\b", RegexOptions.IgnoreCase),
    ];

    /// <summary>The first banned phrase found in the text, or null.</summary>
    public static string? Forbidden(string? text)
        => text == null ? null : Banned.Select(x => x.Match(text)).FirstOrDefault(x => x.Success)?.Value;
}

public class GeoWordingTests : GeoRadiusTestBase
{
    private static IEnumerable<string> Descriptions(Type enumType)
        => enumType.GetFields(BindingFlags.Public | BindingFlags.Static).SelectMany(Texts);

    private static IEnumerable<string> Texts(MemberInfo member)
    {
        if (member.GetCustomAttribute<DescriptionAttribute>()?.Description is { } description)
            yield return description;
        if (member.GetCustomAttribute<DisplayAttribute>()?.Name is { } name)
            yield return name;
    }

    [Fact]
    public void TheBannedWords_AreCaught_AndOrdinaryTextIsNot()
    {
        Assert.NotNull(GeoWording.Forbidden("Check the tax rules"));
        Assert.NotNull(GeoWording.Forbidden("IRS"));
        Assert.NotNull(GeoWording.Forbidden("your tax home"));
        Assert.NotNull(GeoWording.Forbidden("per diem rules apply"));
        Assert.Null(GeoWording.Forbidden("Local (34 mi): check your agency's stipend policy"));
        Assert.Null(GeoWording.Forbidden("syntax"));
    }

    [Fact]
    public void TheEnumDescriptions_AreFree_OfTaxLanguage()
    {
        var texts = Descriptions(typeof(TicketDistanceStatusConstants))
            .Concat(Descriptions(typeof(NearbyOriginStatusConstants)))
            .Concat(Texts(typeof(FilterFieldConstants).GetField(nameof(FilterFieldConstants.WithinMilesOf))!))
            .ToList();

        Assert.NotEmpty(texts);
        Assert.All(texts, x => Assert.Null(GeoWording.Forbidden(x)));
    }

    [Fact]
    public void TheModelPropertyAttributes_AreFree_OfTaxLanguage()
    {
        var types = new[] { typeof(TicketDistanceModel), typeof(NearbyCandidatesModel), typeof(NearbyCandidateModel), typeof(CandidateListQueryModel) };
        var texts = types.SelectMany(t => t.GetProperties()).SelectMany(Texts).ToList();

        Assert.All(texts, x => Assert.Null(GeoWording.Forbidden(x)));
    }

    [Fact]
    public void TheValidationMessages_AreFree_OfTaxLanguage()
    {
        var invalid = new CandidateListQueryModel { NearZip = "ab", NearFacilityId = Guid.NewGuid(), WithinMiles = 9000 };
        var messages = invalid.Validate(new ValidationContext(invalid)).Select(x => x.ErrorMessage)
            .Concat([HomeLocationRules.StateMessage, HomeLocationRules.ZipMessage])
            .ToList();

        Assert.True(messages.Count >= 3);
        Assert.All(messages, x => Assert.Null(GeoWording.Forbidden(x)));
    }

    [Fact]
    public async Task TheErrorMessages_AreFree_OfTaxLanguage()
    {
        var candidates = GetService<CandidateService>(
            GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());
        var geography = GetService<GeographyService>(ZipCentroids.Shared, GetJobAuthorizationService());
        var world = SeedWorld();
        var noZip = SeedFacilityAt(world.JobId, null, "99999");
        var messages = new List<string>();

        async Task Catch(Func<Task> action)
        {
            try { await action(); }
            catch (Exception ex) when (ex is CodedNotFoundException or CodedUnprocessableException or RequestValidationException) { messages.Add(ex.Message); }
        }

        await Catch(() => candidates.List(new CandidateListQueryModel { NearFacilityId = Guid.NewGuid(), WithinMiles = 10 }));
        await Catch(() => candidates.List(new CandidateListQueryModel { NearFacilityId = noZip, WithinMiles = 10 }));
        await Catch(() => candidates.List(new CandidateListQueryModel { NearZip = "99999", WithinMiles = 10 }));
        await Catch(() => geography.GetNearbyCandidates(world.JobId, 33));

        Assert.Equal(4, messages.Count);
        Assert.All(messages, x => Assert.Null(GeoWording.Forbidden(x)));
    }

    [Fact]
    public void TheMatchReasons_AreFree_OfTaxLanguage()
    {
        var availability = new TenantEntity.CandidateAvailability { TravelPreference = CandidateTravelPreferenceConstants.Local };
        var home = new GeoPoint(45.5, -122.7);
        var texts = new[] { 0d, 12d, 80d, 2400d }
            .Select(miles => JobMatchRules.Evaluate(availability, new TenantEntity.Job { Title = "RN" }, new DateOnly(2027, 1, 15), home,
                new GeoPoint(home.Latitude + miles / GeoMath.EarthRadiusMiles * 180d / Math.PI, home.Longitude), 50)!)
            .SelectMany(x => x.Reasons)
            .ToList();

        Assert.NotEmpty(texts);
        Assert.All(texts, x => Assert.Null(GeoWording.Forbidden(x)));
    }
}
