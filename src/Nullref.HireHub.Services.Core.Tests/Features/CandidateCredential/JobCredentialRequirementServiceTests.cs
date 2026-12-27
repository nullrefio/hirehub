using Nullref.HireHub.Services.Models;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Which credential types a job asks for: reading, replacing the set (add, remove, flip required, idempotent), and what is refused.</summary>
public class JobCredentialRequirementServiceTests : CredentialTestBase
{
    private JobCredentialRequirementService BuildRequirements() => GetService<JobCredentialRequirementService>();

    private static JobCredentialRequirementInputModel Ask(Guid typeId, bool required = true) => new() { CredentialTypeId = typeId, IsRequired = required };

    private static SetJobCredentialRequirementsModel Set(params JobCredentialRequirementInputModel[] items) => new() { Items = [.. items] };

    [Fact]
    public async Task List_IsEmptyForAJobThatAsksForNothing_AndNotFoundForAnUnknownJob()
    {
        var job = SeedTicket().JobId;

        Assert.Empty((await BuildRequirements().List(job)).Items);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildRequirements().List(Guid.NewGuid()));
    }

    [Fact]
    public async Task Replace_StoresTheSet_RequiredFirst_ThenNiceToHave_InPickerOrder()
    {
        var job = SeedTicket().JobId;

        var result = await BuildRequirements().Replace(job, Set(Ask(TypeId(Mmr), required: false), Ask(TypeId(Bls)), Ask(TypeId(StateLicence))));

        Assert.Equal([StateLicence, Bls, Mmr], result.Items.Select(x => x.TypeName));
        Assert.Equal([true, true, false], result.Items.Select(x => x.IsRequired));
        Assert.Equal(result.Items.Select(x => x.TypeName), (await BuildRequirements().List(job)).Items.Select(x => x.TypeName));
    }

    [Fact]
    public async Task Replace_AddsRemovesAndFlips_AndCallingItTwiceChangesNothing()
    {
        var job = SeedTicket().JobId;
        await BuildRequirements().Replace(job, Set(Ask(TypeId(StateLicence)), Ask(TypeId(Bls))));

        var next = Set(Ask(TypeId(Bls), required: false), Ask(TypeId(Mmr)));
        await BuildRequirements().Replace(job, next);
        var again = await BuildRequirements().Replace(job, next);

        Assert.Equal([Mmr, Bls], again.Items.Select(x => x.TypeName));
        Assert.Equal([true, false], again.Items.Select(x => x.IsRequired));
        using var context = OpenTenantContext();
        Assert.Equal(2, context.JobCredentialRequirement.Count(x => x.JobId == job));
    }

    [Fact]
    public async Task Replace_WithAnEmptySet_ClearsTheRequirements_OfThatJobOnly()
    {
        var one = SeedTicket().JobId;
        var two = SeedTicket().JobId;
        await BuildRequirements().Replace(one, Set(Ask(TypeId(Bls))));
        await BuildRequirements().Replace(two, Set(Ask(TypeId(Bls))));

        await BuildRequirements().Replace(one, Set());

        Assert.Empty((await BuildRequirements().List(one)).Items);
        Assert.Single((await BuildRequirements().List(two)).Items);
    }

    [Fact]
    public async Task Replace_RefusesDuplicates_UnknownTypes_RetiredNewTypes_AndTooManyTypes()
    {
        var job = SeedTicket().JobId;
        var bls = TypeId(Bls);

        var duplicate = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildRequirements().Replace(job, Set(Ask(bls), Ask(bls, false))));
        Assert.Equal("duplicate_requirement", duplicate.Code);
        var unknown = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildRequirements().Replace(job, Set(Ask(Guid.NewGuid()))));
        Assert.Equal("credential_type_invalid", unknown.Code);

        await BuildTypes().Update(bls, new SaveCredentialTypeModel { Name = Bls, Category = CredentialCategoryConstants.Certification, ReminderDays = [30], IsActive = false });
        var retired = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildRequirements().Replace(job, Set(Ask(bls))));
        Assert.Equal("credential_type_inactive", retired.Code);

        var tooMany = Enumerable.Range(0, JobCredentialRequirementService.MaxPerJob + 1).Select(_ => Ask(Guid.NewGuid())).ToArray();
        var many = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildRequirements().Replace(job, Set(tooMany)));
        Assert.Equal("too_many_requirements", many.Code);
        Assert.Empty((await BuildRequirements().List(job)).Items);
    }

    [Fact]
    public async Task Replace_KeepsARequirementWhoseTypeWasRetiredLater()
    {
        var job = SeedTicket().JobId;
        var bls = TypeId(Bls);
        await BuildRequirements().Replace(job, Set(Ask(bls)));
        await BuildTypes().Update(bls, new SaveCredentialTypeModel { Name = Bls, Category = CredentialCategoryConstants.Certification, ReminderDays = [30], IsActive = false });

        var result = await BuildRequirements().Replace(job, Set(Ask(bls, false)));

        Assert.False(Assert.Single(result.Items).IsRequired);
    }

    [Fact]
    public async Task Replace_ForAnUnknownJob_IsNotFound()
    {
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildRequirements().Replace(Guid.NewGuid(), Set(Ask(TypeId(Bls)))));
    }
}
