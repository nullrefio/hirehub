using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Models;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 57c: which credential types a client, or one of its facilities, asks for: reading, replacing one scope at a time, and what is refused.</summary>
public class ClientCredentialRequirementServiceTests : CredentialTestBase
{
    private ClientCredentialRequirementService BuildRequirements() => GetService<ClientCredentialRequirementService>(GetService<AuditService>());

    private static ClientCredentialRequirementInputModel Ask(Guid typeId, bool required = true) => new() { CredentialTypeId = typeId, IsRequired = required };

    private static SetClientCredentialRequirementsModel Set(Guid? facilityId, params ClientCredentialRequirementInputModel[] items) => new() { FacilityId = facilityId, Items = [.. items] };

    [Fact]
    public async Task List_IsEmptyForAClientThatAsksForNothing_AndNotFoundForAnUnknownClient()
    {
        var (clientId, _) = SeedClientWithFacility();

        Assert.Empty((await BuildRequirements().List(clientId)).Items);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildRequirements().List(Guid.NewGuid()));
    }

    [Fact]
    public async Task Replace_StoresTheClientWideSet_RequiredFirst_ThenNiceToHave_InPickerOrder()
    {
        SignInAsAdmin();
        var (clientId, _) = SeedClientWithFacility();

        var result = await BuildRequirements().Replace(clientId, Set(null, Ask(TypeId(Mmr), required: false), Ask(TypeId(Bls)), Ask(TypeId(StateLicence))));

        Assert.Equal([StateLicence, Bls, Mmr], result.Items.Select(x => x.TypeName));
        Assert.Equal([true, true, false], result.Items.Select(x => x.IsRequired));
        Assert.All(result.Items, x => Assert.Null(x.FacilityId));
    }

    [Fact]
    public async Task Replace_EditsOneScopeOnly_ClientWideAndEachFacilityAreIndependent()
    {
        SignInAsAdmin();
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", "Mercy North");
        var bls = TypeId(Bls);
        var licence = TypeId(StateLicence);
        await BuildRequirements().Replace(clientId, Set(null, Ask(bls)));
        await BuildRequirements().Replace(clientId, Set(facilityId, Ask(bls, required: false), Ask(licence)));

        // Replacing the client-wide scope again leaves the facility's rows alone, and the other way round.
        var afterClientWide = await BuildRequirements().Replace(clientId, Set(null));
        Assert.Equal(2, afterClientWide.Items.Count);
        Assert.All(afterClientWide.Items, x => Assert.Equal(facilityId, x.FacilityId));
        Assert.All(afterClientWide.Items, x => Assert.Equal("Mercy North", x.FacilityName));

        await BuildRequirements().Replace(clientId, Set(null, Ask(licence, false)));
        var afterFacility = await BuildRequirements().Replace(clientId, Set(facilityId));
        var only = Assert.Single(afterFacility.Items);
        Assert.Null(only.FacilityId);
        Assert.False(only.IsRequired);
    }

    [Fact]
    public async Task Replace_ListsClientWideRowsBeforeFacilityRows()
    {
        SignInAsAdmin();
        var (clientId, facilityId) = SeedClientWithFacility();
        await BuildRequirements().Replace(clientId, Set(facilityId, Ask(TypeId(Bls))));
        var result = await BuildRequirements().Replace(clientId, Set(null, Ask(TypeId(Mmr))));

        Assert.Equal([null, facilityId], result.Items.Select(x => x.FacilityId));
    }

    [Fact]
    public async Task Replace_AddsRemovesAndFlips_AndCallingItTwiceChangesNothing()
    {
        SignInAsAdmin();
        var (clientId, _) = SeedClientWithFacility();
        await BuildRequirements().Replace(clientId, Set(null, Ask(TypeId(StateLicence)), Ask(TypeId(Bls))));

        var next = Set(null, Ask(TypeId(Bls), required: false), Ask(TypeId(Mmr)));
        await BuildRequirements().Replace(clientId, next);
        var again = await BuildRequirements().Replace(clientId, next);

        Assert.Equal([Mmr, Bls], again.Items.Select(x => x.TypeName));
        Assert.Equal([true, false], again.Items.Select(x => x.IsRequired));
        using var context = OpenTenantContext();
        Assert.Equal(2, context.ClientCredentialRequirement.Count(x => x.ClientId == clientId));
    }

    [Fact]
    public async Task Replace_NeverTouchesAnotherClient()
    {
        SignInAsAdmin();
        var (one, _) = SeedClientWithFacility("One Health");
        var (two, _) = SeedClientWithFacility("Two Health");
        await BuildRequirements().Replace(one, Set(null, Ask(TypeId(Bls))));
        await BuildRequirements().Replace(two, Set(null, Ask(TypeId(Bls))));

        await BuildRequirements().Replace(one, Set(null));

        Assert.Empty((await BuildRequirements().List(one)).Items);
        Assert.Single((await BuildRequirements().List(two)).Items);
    }

    [Fact]
    public async Task Replace_RefusesDuplicates_UnknownTypes_RetiredNewTypes_TooManyTypes_AndAForeignFacility()
    {
        SignInAsAdmin();
        var (clientId, _) = SeedClientWithFacility();
        var (_, otherFacility) = SeedClientWithFacility("Other Health");
        var bls = TypeId(Bls);

        var duplicate = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildRequirements().Replace(clientId, Set(null, Ask(bls), Ask(bls, false))));
        Assert.Equal("duplicate_requirement", duplicate.Code);
        var unknown = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildRequirements().Replace(clientId, Set(null, Ask(Guid.NewGuid()))));
        Assert.Equal("credential_type_invalid", unknown.Code);
        var foreign = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildRequirements().Replace(clientId, Set(otherFacility, Ask(bls))));
        Assert.Equal("facility_not_in_client", foreign.Code);

        await BuildTypes().Update(bls, new SaveCredentialTypeModel { Name = Bls, Category = CredentialCategoryConstants.Certification, ReminderDays = [30], IsActive = false });
        var retired = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildRequirements().Replace(clientId, Set(null, Ask(bls))));
        Assert.Equal("credential_type_inactive", retired.Code);

        var tooMany = Enumerable.Range(0, ClientCredentialRequirementService.MaxPerScope + 1).Select(_ => Ask(Guid.NewGuid())).ToArray();
        var many = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildRequirements().Replace(clientId, Set(null, tooMany)));
        Assert.Equal("too_many_requirements", many.Code);
        Assert.Empty((await BuildRequirements().List(clientId)).Items);
    }

    [Fact]
    public async Task Replace_KeepsARequirementWhoseTypeWasRetiredLater()
    {
        SignInAsAdmin();
        var (clientId, _) = SeedClientWithFacility();
        var bls = TypeId(Bls);
        await BuildRequirements().Replace(clientId, Set(null, Ask(bls)));
        await BuildTypes().Update(bls, new SaveCredentialTypeModel { Name = Bls, Category = CredentialCategoryConstants.Certification, ReminderDays = [30], IsActive = false });

        var result = await BuildRequirements().Replace(clientId, Set(null, Ask(bls, false)));

        Assert.False(Assert.Single(result.Items).IsRequired);
    }

    [Fact]
    public async Task Replace_ForAnUnknownClient_IsNotFound()
    {
        SignInAsAdmin();
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildRequirements().Replace(Guid.NewGuid(), Set(null, Ask(TypeId(Bls)))));
    }
}
