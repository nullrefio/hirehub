using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;
using Nullref.HireHub.Services.Core.Features.Company.Models;
using Nullref.HireHub.Services.Core.Features.Company.Services;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>Chunk 52d: the palette, the company's colour mode and pill layout (validation, defaults, round trip) and a job's colour key.</summary>
public class BoardColourSettingsTests : BoardSignalsTestBase
{
    // ---- palette

    [Fact]
    public void ThePalette_IsTheEightKeysTheAngularAppDefines()
        => Assert.Equal(["violet", "cyan", "blue", "slate", "amber", "teal", "rose", "green"], BoardColorPalette.Keys);

    [Theory]
    [InlineData("violet", "violet")]
    [InlineData(" Teal ", "teal")]
    [InlineData("GREEN", "green")]
    [InlineData("pink", null)]
    [InlineData("#7c3aed", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Normalize_AcceptsOnlyPaletteKeys(string? key, string? expected)
        => Assert.Equal(expected, BoardColorPalette.Normalize(key));

    // ---- pill layout rules

    [Fact]
    public void PillRules_AcceptNullEmptyAndUpToThreeDistinctPills()
    {
        Assert.Null(BoardCardPillRules.Validate(null));
        Assert.Null(BoardCardPillRules.Validate([]));
        Assert.Null(BoardCardPillRules.Validate([BoardCardPillConstants.Tags, BoardCardPillConstants.Blocked, BoardCardPillConstants.Offer]));
        Assert.Null(BoardCardPillRules.ToStored([]));
    }

    [Fact]
    public void PillRules_RejectFourPillsADuplicateAndAnUnknownValue()
    {
        Assert.NotNull(BoardCardPillRules.Validate([BoardCardPillConstants.Blocked, BoardCardPillConstants.Offer, BoardCardPillConstants.Shift, BoardCardPillConstants.Tags]));
        Assert.NotNull(BoardCardPillRules.Validate([BoardCardPillConstants.Blocked, BoardCardPillConstants.Blocked]));
        Assert.NotNull(BoardCardPillRules.Validate([(BoardCardPillConstants)99]));
    }

    [Fact]
    public void EveryPillOfThe52bPriorityListHasAMemberWithADisplayName_InPriorityOrder()
    {
        var members = Enum.GetValues<BoardCardPillConstants>();

        Assert.Equal(16, members.Length); // 52b's fourteen, readiness (53a) and due time (60a)
        Assert.Equal(Enumerable.Range(0, 16), members.Select(x => (int)x));
        Assert.All(members, m => Assert.False(string.IsNullOrWhiteSpace(
            typeof(BoardCardPillConstants).GetField(m.ToString())!
                .GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.DisplayAttribute), false)
                .Cast<System.ComponentModel.DataAnnotations.DisplayAttribute>().Single().Name)));
    }

    // ---- company settings

    [Fact]
    public async Task Company_DefaultsToStageTimeAndTheDefaultPills_AndRoundTripsTheChoice()
    {
        var service = GetService<CompanyService>();

        var created = await service.Create(new UpdateCompanyModel { Name = "Acme" });
        Assert.Equal(BoardCardColorModeConstants.StageTime, created.BoardCardColorMode);
        Assert.Null(created.BoardCardPills);

        var updated = await service.Update(new UpdateCompanyModel
        {
            Name = "Acme", BoardCardColorMode = BoardCardColorModeConstants.Recruiter,
            BoardCardPills = [BoardCardPillConstants.Interview, BoardCardPillConstants.Blocked],
        });
        Assert.Equal(BoardCardColorModeConstants.Recruiter, updated.BoardCardColorMode);

        var read = await service.Get();
        Assert.Equal(BoardCardColorModeConstants.Recruiter, read.BoardCardColorMode);
        Assert.Equal([BoardCardPillConstants.Interview, BoardCardPillConstants.Blocked], read.BoardCardPills);
    }

    [Fact]
    public async Task Company_AnEmptyPillListMeansTheDefaultPriority_AndIsStoredAsNull()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme", BoardCardPills = [BoardCardPillConstants.Tags] });

        await service.Update(new UpdateCompanyModel { Name = "Acme", BoardCardPills = [] });

        Assert.Null((await service.Get()).BoardCardPills);
        using var context = OpenTenantContext();
        Assert.Null(context.Company.Single().BoardCardPills);
    }

    [Fact]
    public async Task Company_RejectsMoreThanThreePillsDuplicatesAnUnknownPillAndAnUnknownMode_AndKeepsTheOldSettings()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme", BoardCardColorMode = BoardCardColorModeConstants.Source, BoardCardPills = [BoardCardPillConstants.Shift] });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(new UpdateCompanyModel
        {
            Name = "Acme",
            BoardCardPills = [BoardCardPillConstants.Blocked, BoardCardPillConstants.Offer, BoardCardPillConstants.Shift, BoardCardPillConstants.Tags],
        }));
        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(new UpdateCompanyModel { Name = "Acme", BoardCardPills = [BoardCardPillConstants.Tags, BoardCardPillConstants.Tags] }));
        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(new UpdateCompanyModel { Name = "Acme", BoardCardPills = [(BoardCardPillConstants)99] }));
        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(new UpdateCompanyModel { Name = "Acme", BoardCardColorMode = (BoardCardColorModeConstants)42 }));

        var kept = await service.Get();
        Assert.Equal(BoardCardColorModeConstants.Source, kept.BoardCardColorMode);
        Assert.Equal([BoardCardPillConstants.Shift], kept.BoardCardPills);
    }

    [Fact]
    public async Task Company_EveryColourModeIsAccepted()
    {
        var service = GetService<CompanyService>();
        await service.Create(new UpdateCompanyModel { Name = "Acme" });

        foreach (var mode in Enum.GetValues<BoardCardColorModeConstants>())
            Assert.Equal(mode, (await service.Update(new UpdateCompanyModel { Name = "Acme", BoardCardColorMode = mode })).BoardCardColorMode);
    }

    // ---- job colour

    [Fact]
    public async Task Job_ColourKeyIsSavedOnCreateAndChangedOrClearedOnUpdate()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());

        var job = await service.Create(new CreateJobModel { Title = "ICU nurse", Color = " Violet " });
        Assert.Equal("violet", job.Color);

        var changed = await service.Update(job.Id, new UpdateJobModel { Title = "ICU nurse", Color = "rose" });
        Assert.Equal("rose", changed.Color);
        Assert.Equal("rose", (await service.Get(job.Id)).Color);

        var cleared = await service.Update(job.Id, new UpdateJobModel { Title = "ICU nurse", Color = null });
        Assert.Null(cleared.Color);
    }

    [Theory]
    [InlineData("magenta")]
    [InlineData("#ff00ff")]
    [InlineData("violet;background:red")]
    public async Task Job_RejectsAColourKeyThatIsNotOnThePalette_OnCreateAndUpdate(string key)
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());
        var job = await service.Create(new CreateJobModel { Title = "ICU nurse", Color = "cyan" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Create(new CreateJobModel { Title = "Other", Color = key }));
        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(job.Id, new UpdateJobModel { Title = "ICU nurse", Color = key }));

        Assert.Equal("cyan", (await service.Get(job.Id)).Color);
    }

    [Fact]
    public async Task Job_BlankColourMeansNone()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageJobs);
        var service = GetService<JobService>(GetJobAuthorizationService());

        var job = await service.Create(new CreateJobModel { Title = "ICU nurse", Color = "  " });

        Assert.Null(job.Color);
    }
}
