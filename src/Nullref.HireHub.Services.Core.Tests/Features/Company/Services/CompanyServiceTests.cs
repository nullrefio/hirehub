using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Company.Models;
using Nullref.HireHub.Services.Core.Features.Company.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Company.Services;

public class CompanyServiceTests : TestBase
{
    [Fact]
    public async Task Create_DefaultsBoardHideClosedAfterDaysToFourteen_AndKeepsAnExplicitNull()
    {
        var service = GetService<CompanyService>();

        var created = await service.Create(new UpdateCompanyModel { Name = "Acme" });
        Assert.Equal(14, created.BoardHideClosedAfterDays);

        var updated = await service.Update(new UpdateCompanyModel { Name = "Acme", BoardHideClosedAfterDays = null });
        Assert.Null(updated.BoardHideClosedAfterDays);
        Assert.Null((await service.Get()).BoardHideClosedAfterDays);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(14)]
    [InlineData(365)]
    public async Task Update_AcceptsBoardHideClosedAfterDaysFromOneTo365(int days)
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", BoardHideClosedAfterDays = days });

        Assert.Equal(days, result.BoardHideClosedAfterDays);
        Assert.Equal(days, (await service.Get()).BoardHideClosedAfterDays);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(366)]
    public async Task Update_RejectsBoardHideClosedAfterDaysOutsideOneTo365(int days)
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(new UpdateCompanyModel { Name = "Acme", BoardHideClosedAfterDays = days }));

        Assert.Equal(14, (await service.Get()).BoardHideClosedAfterDays);
    }

    [Fact]
    public async Task Create_SavesBrandingFields()
    {
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel
        {
            Name = "Acme Corp",
            LogoUrl = "https://acme.test/logo.png",
            PrimaryColorHex = "#336699",
            Headline = "Join us",
            CareerSiteDescription = "We build things.",
            Address = "123 Main St, Springfield",
        });

        Assert.Equal("https://acme.test/logo.png", result.LogoUrl);
        Assert.Equal("#336699", result.PrimaryColorHex);
        Assert.Equal("Join us", result.Headline);
        Assert.Equal("We build things.", result.CareerSiteDescription);
        Assert.Equal("123 Main St, Springfield", result.Address);
    }

    [Fact]
    public async Task Create_SavesSlaAlertingEnabled()
    {
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel { Name = "Acme Corp", SlaAlertingEnabled = true });

        Assert.True(result.SlaAlertingEnabled);
    }

    [Fact]
    public async Task Create_SavesAutomationsEnabled()
    {
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel { Name = "Acme Corp", AutomationsEnabled = true });

        Assert.True(result.AutomationsEnabled);
    }

    [Fact]
    public async Task Create_SavesRetentionPurgeEnabled()
    {
        // Regression test (TIER0-CHUNK22-SPEC.md §0 Chunk 22 Session 0 finding): Create used to
        // build its entity without ever reading model.RetentionPurgeEnabled, so a newly-created
        // tenant's Company row always got RetentionPurgeEnabled = false regardless of what the
        // create request specified, until a later Update call. Fixed alongside
        // IdentityVerificationEnabled in the same commit.
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel { Name = "Acme Corp", RetentionPurgeEnabled = true });

        Assert.True(result.RetentionPurgeEnabled);
    }

    [Fact]
    public async Task Create_SavesIdentityVerificationEnabled()
    {
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel { Name = "Acme Corp", IdentityVerificationEnabled = true });

        Assert.True(result.IdentityVerificationEnabled);
    }

    [Fact]
    public async Task Create_DefaultsRequireCompensationRangeForPostingToFalse()
    {
        // TIER0-CHUNK23-SPEC.md §0 Decision 4 — additive, zero behaviour change until a tenant
        // opts in, the same default-false shape as RequireOpeningsForJobs/RequireOpeningsForHires.
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel { Name = "Acme Corp" });

        Assert.False(result.RequireCompensationRangeForPosting);
    }

    [Fact]
    public async Task Create_SavesRequireCompensationRangeForPosting()
    {
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel { Name = "Acme Corp", RequireCompensationRangeForPosting = true });

        Assert.True(result.RequireCompensationRangeForPosting);
    }

    [Fact]
    public async Task Create_DefaultsFeedbackRemindersToOnAnd24Hours()
    {
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel { Name = "Acme Corp" });

        Assert.True(result.FeedbackRemindersEnabled);
        Assert.Equal(24, result.FeedbackReminderAfterHours);
    }

    [Fact]
    public async Task Create_DefaultsBlockSubmitWhenCredentialsMissingToOff()
    {
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel { Name = "Acme Corp" });

        Assert.False(result.BlockSubmitWhenCredentialsMissing);
    }

    [Fact]
    public async Task Update_SavesBlockSubmitWhenCredentialsMissing()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", BlockSubmitWhenCredentialsMissing = true });

        Assert.True(result.BlockSubmitWhenCredentialsMissing);
        Assert.True((await service.Get()).BlockSubmitWhenCredentialsMissing);
    }

    [Fact]
    public async Task Create_DefaultsSubmittalFeedbackHoursToFortyEight()
    {
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel { Name = "Acme Corp" });

        Assert.Equal(48, result.SubmittalFeedbackHours);
    }

    [Fact]
    public async Task Update_SavesSubmittalFeedbackHours_AndAnOmittedValueFallsBackToFortyEight()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", SubmittalFeedbackHours = 24 });

        Assert.Equal(24, result.SubmittalFeedbackHours);
        Assert.Equal(24, (await service.Get()).SubmittalFeedbackHours);

        var omitted = await service.Update(new UpdateCompanyModel { Name = "Acme" });
        Assert.Equal(48, omitted.SubmittalFeedbackHours);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(721)]
    public async Task Update_RefusesSubmittalFeedbackHoursOutsideOneToSevenHundredTwenty(int hours)
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(new UpdateCompanyModel { Name = "Acme", SubmittalFeedbackHours = hours }));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(720)]
    public async Task Update_AcceptsTheEdgesOfTheSubmittalFeedbackRange(int hours)
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", SubmittalFeedbackHours = hours });

        Assert.Equal(hours, result.SubmittalFeedbackHours);
    }

    [Fact]
    public async Task Create_DefaultsTheOwnershipWindowToNinetyDays_AndDuplicateBlockingToOff()
    {
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel { Name = "Acme Corp" });

        Assert.Equal(90, result.SubmittalOwnershipDays);
        Assert.False(result.BlockDuplicateSubmittals);
    }

    [Fact]
    public async Task Update_SavesTheDuplicateSubmittalSettings_AndAnOmittedValueFallsBackToTheDefaults()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", SubmittalOwnershipDays = 30, BlockDuplicateSubmittals = true });

        Assert.Equal((30, true), (result.SubmittalOwnershipDays, result.BlockDuplicateSubmittals));
        var again = await service.Get();
        Assert.Equal((30, true), (again.SubmittalOwnershipDays, again.BlockDuplicateSubmittals));

        var omitted = await service.Update(new UpdateCompanyModel { Name = "Acme" });
        Assert.Equal((90, false), (omitted.SubmittalOwnershipDays, omitted.BlockDuplicateSubmittals));
    }

    [Fact]
    public async Task Update_SavesWhetherTheWallboardShowsNames_OffByDefault()
    {
        var service = GetService<CompanyService>();
        var created = await service.Create(new UpdateCompanyModel { Name = "Acme" });
        Assert.False(created.WallboardShowsNames);

        var on = await service.Update(new UpdateCompanyModel { Name = "Acme", WallboardShowsNames = true });
        Assert.True(on.WallboardShowsNames);
        Assert.True((await service.Get()).WallboardShowsNames);

        var omitted = await service.Update(new UpdateCompanyModel { Name = "Acme" });
        Assert.False(omitted.WallboardShowsNames);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(366)]
    public async Task Update_RefusesAnOwnershipWindowOutsideOneToThreeHundredSixtyFiveDays(int days)
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(new UpdateCompanyModel { Name = "Acme", SubmittalOwnershipDays = days }));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(365)]
    public async Task Update_AcceptsTheEdgesOfTheOwnershipWindow(int days)
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", SubmittalOwnershipDays = days });

        Assert.Equal(days, result.SubmittalOwnershipDays);
    }

    [Fact]
    public async Task Update_SavesTheFeedbackReminderSettings()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", FeedbackRemindersEnabled = false, FeedbackReminderAfterHours = 48 });

        Assert.False(result.FeedbackRemindersEnabled);
        Assert.Equal(48, result.FeedbackReminderAfterHours);
        var reloaded = await service.Get();
        Assert.False(reloaded.FeedbackRemindersEnabled);
        Assert.Equal(48, reloaded.FeedbackReminderAfterHours);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(169)]
    public async Task Update_RejectsAFeedbackReminderDelayOutsideOneToOneHundredSixtyEightHours(int hours)
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(new UpdateCompanyModel { Name = "Acme", FeedbackReminderAfterHours = hours }));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(168)]
    public async Task Update_AcceptsTheBoundaryFeedbackReminderDelays(int hours)
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", FeedbackReminderAfterHours = hours });

        Assert.Equal(hours, result.FeedbackReminderAfterHours);
    }

    [Fact]
    public async Task Create_ThrowsIfACompanyRowAlreadyExists()
    {
        var service = GetService<CompanyService>();

        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        await Assert.ThrowsAsync<EntityExistsException>(() => service.Create(new UpdateCompanyModel { Name = "Acme Again" }));
    }

    [Theory]
    [InlineData("336699")]      // missing '#'
    [InlineData("#36699")]      // 5 digits
    [InlineData("#3366990")]    // 7 digits
    [InlineData("#zzzzzz")]     // not hex
    public async Task Create_RejectsAMalformedPrimaryColorHex(string malformed)
    {
        var service = GetService<CompanyService>();

        await Assert.ThrowsAnyAsync<Exception>(() => service.Create(new UpdateCompanyModel { Name = "Acme", PrimaryColorHex = malformed }));
    }

    [Fact]
    public async Task Create_AllowsANullPrimaryColorHex()
    {
        var service = GetService<CompanyService>();

        var result = await service.Create(new UpdateCompanyModel { Name = "Acme", PrimaryColorHex = null });

        Assert.Null(result.PrimaryColorHex);
    }

    [Fact]
    public async Task Update_SavesRequireCompensationRangeForPosting()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", RequireCompensationRangeForPosting = true });

        Assert.True(result.RequireCompensationRangeForPosting);
    }

    [Fact]
    public async Task Update_ThrowsIfNoCompanyRowExists()
    {
        var service = GetService<CompanyService>();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Update(new UpdateCompanyModel { Name = "Acme" }));
    }

    [Fact]
    public async Task Update_SavesBrandingFieldsOnTheExistingRow()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel
        {
            Name = "Acme Corp",
            LogoUrl = "https://acme.test/logo.png",
            PrimaryColorHex = "#336699",
            Headline = "Join us",
            CareerSiteDescription = "We build things.",
            Address = "123 Main St, Springfield",
        });

        Assert.Equal("Acme Corp", result.Name);
        Assert.Equal("https://acme.test/logo.png", result.LogoUrl);
        Assert.Equal("#336699", result.PrimaryColorHex);
        Assert.Equal("Join us", result.Headline);
        Assert.Equal("We build things.", result.CareerSiteDescription);
        Assert.Equal("123 Main St, Springfield", result.Address);
    }

    [Fact]
    public async Task Update_SavesSlaAlertingEnabled()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", SlaAlertingEnabled = true });

        Assert.True(result.SlaAlertingEnabled);
    }

    [Fact]
    public async Task Update_SavesAutomationsEnabled()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", AutomationsEnabled = true });

        Assert.True(result.AutomationsEnabled);
    }

    [Fact]
    public async Task Update_SavesIdentityVerificationEnabled()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", IdentityVerificationEnabled = true });

        Assert.True(result.IdentityVerificationEnabled);
    }

    [Theory]
    [InlineData("336699")]      // missing '#'
    [InlineData("#36699")]      // 5 digits
    [InlineData("#3366990")]    // 7 digits
    [InlineData("#zzzzzz")]     // not hex
    public async Task Update_RejectsAMalformedPrimaryColorHex(string malformed)
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(new UpdateCompanyModel { Name = "Acme", PrimaryColorHex = malformed }));
    }

    [Fact]
    public async Task Update_AllowsANullPrimaryColorHex()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        var result = await service.Update(new UpdateCompanyModel { Name = "Acme", PrimaryColorHex = null });

        Assert.Null(result.PrimaryColorHex);
    }

    [Fact]
    public async Task Create_DefaultsTheLocalRadiusToFifty_AndKeepsAnExplicitNullAsOff()
    {
        var service = GetService<CompanyService>();

        var created = await service.Create(new UpdateCompanyModel { Name = "Acme" });
        Assert.Equal(50, created.LocalRadiusMiles);

        var off = await service.Update(new UpdateCompanyModel { Name = "Acme", LocalRadiusMiles = null });
        Assert.Null(off.LocalRadiusMiles);
        Assert.Null((await service.Get()).LocalRadiusMiles);

        var set = await service.Update(new UpdateCompanyModel { Name = "Acme", LocalRadiusMiles = 75 });
        Assert.Equal(75, (await service.Get()).LocalRadiusMiles);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(500)]
    public async Task Update_AcceptsTheEdgesOfTheLocalRadiusRange(int miles)
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        Assert.Equal(miles, (await service.Update(new UpdateCompanyModel { Name = "Acme", LocalRadiusMiles = miles })).LocalRadiusMiles);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(501)]
    public async Task Update_RefusesALocalRadiusOutsideOneTo500(int miles)
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(new UpdateCompanyModel { Name = "Acme", LocalRadiusMiles = miles }));

        Assert.Equal(50, (await service.Get()).LocalRadiusMiles);
    }

    [Fact]
    public async Task Update_SavesWhetherToShowTheHcssMeasureIds_OffByDefault()
    {
        var service = GetService<CompanyService>();
        var created = await service.Create(new UpdateCompanyModel { Name = "Acme" });
        Assert.False(created.ShowHcssMeasureIds);

        var on = await service.Update(new UpdateCompanyModel { Name = "Acme", ShowHcssMeasureIds = true });
        Assert.True(on.ShowHcssMeasureIds);
        Assert.True((await service.Get()).ShowHcssMeasureIds);

        var omitted = await service.Update(new UpdateCompanyModel { Name = "Acme" });
        Assert.False(omitted.ShowHcssMeasureIds);
    }

    [Fact]
    public async Task Create_CanStartWithTheHcssMeasureIdsOn()
    {
        var created = await GetService<CompanyService>().Create(new UpdateCompanyModel { Name = "Acme", ShowHcssMeasureIds = true });

        Assert.True(created.ShowHcssMeasureIds);
    }
}
