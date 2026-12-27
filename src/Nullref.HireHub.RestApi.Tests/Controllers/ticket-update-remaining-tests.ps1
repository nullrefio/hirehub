# PowerShell script to batch update remaining TicketControllerIT success-path tests with mediator mocks
# This is a reference/documentation script showing the patterns to apply manually

# Remaining tests to update (as of current session):
# GetInterviewPanels_WithViewCandidatesPermission_ReturnsOk -> Mock ListInterviewSchedulingQuery
# CreateInterviewPanel_WithEditCandidatesPermission_ReturnsOk -> Mock CreateInterviewSchedulingCommand
# UpdateInterviewPanel_WithEditCandidatesPermission_ReturnsOk -> Mock UpdateInterviewSchedulingCommand
# CancelInterviewPanel_WithEditCandidatesPermission_ReturnsOk -> Mock CancelInterviewSchedulingCommand
# GetInterviewSlotOffers_WithViewCandidatesPermission_ReturnsOk -> Mock ListInterviewSlotOfferQuery
# CreateInterviewSlotOffer_WithEditCandidatesPermission_ReturnsOk -> Mock CreateInterviewSlotOfferCommand
# CancelInterviewSlotOffer_WithEditCandidatesPermission_ReturnsOk -> Mock CancelInterviewSlotOfferCommand
# GetScorecardAttributeCoverage_WithViewCandidatesPermission_ReturnsOk -> Mock GetAttributeCoverageInterviewKitQuery
# GetOffers_WithViewCandidatesPermission_ReturnsOk -> Mock ListOfferQuery
# GetOffer_WithViewCandidatesPermission_ReturnsOk -> Mock GetOfferQuery
# CreateOffer_WithExtendOfferPermission_ReturnsOk -> Mock CreateOfferCommand
# UpdateOffer_WithExtendOfferPermission_ReturnsOk -> Mock UpdateOfferCommand
# SubmitOfferForApproval_WithExtendOfferPermission_ReturnsOk -> Mock SubmitForApprovalOfferCommand
# ApproveOffer_WithApproveOfferPermission_ReturnsOk -> Mock ApproveOfferCommand
# RejectOffer_WithApproveOfferPermission_ReturnsOk -> Mock RejectOfferCommand
# ExtendOffer_WithExtendOfferPermission_ReturnsOk -> Mock ExtendOfferCommand
# RescindOffer_WithExtendOfferPermission_ReturnsOk -> Mock RescindOfferCommand
# BulkMoveStage_AuthenticatedWithNoPermission_ReturnsOk -> Mock BulkMoveStageTicketCommand

# Example pattern for each:
# GetInterviewPanels test:
$getInterviewPanelsPattern = @"
    [Fact]
    public async Task GetInterviewPanels_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<List<InterviewPanelModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<ListInterviewSchedulingQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# CreateInterviewPanel test:
$createInterviewPanelPattern = @"
    [Fact]
    public async Task CreateInterviewPanel_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<InterviewPanelModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateInterviewSchedulingCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath),
                new SaveInterviewPanelModel { ScheduledDate = DateTime.UtcNow.AddDays(7) })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# UpdateInterviewPanel test:
$updateInterviewPanelPattern = @"
    [Fact]
    public async Task UpdateInterviewPanel_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<InterviewPanelModel>();
        _mediator.Setup(x => x.Send(It.IsAny<UpdateInterviewSchedulingCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePutRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath).Add(Guid.NewGuid()),
                new SaveInterviewPanelModel { ScheduledDate = DateTime.UtcNow.AddDays(7) })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# CancelInterviewPanel test:
$cancelInterviewPanelPattern = @"
    [Fact]
    public async Task CancelInterviewPanel_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<InterviewPanelModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CancelInterviewSchedulingCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath).Add(Guid.NewGuid()).Add(TicketController.CancelPath),
                null)
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# GetInterviewSlotOffers test:
$getInterviewSlotOffersPattern = @"
    [Fact]
    public async Task GetInterviewSlotOffers_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<List<InterviewSlotOfferModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<ListInterviewSlotOfferQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewSlotOffersPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# CreateInterviewSlotOffer test:
$createInterviewSlotOfferPattern = @"
    [Fact]
    public async Task CreateInterviewSlotOffer_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<InterviewSlotOfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateInterviewSlotOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewSlotOffersPath),
                new SaveInterviewSlotOfferModel { StartTime = DateTime.UtcNow.AddDays(1), EndTime = DateTime.UtcNow.AddDays(1).AddHours(1) })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# CancelInterviewSlotOffer test:
$cancelInterviewSlotOfferPattern = @"
    [Fact]
    public async Task CancelInterviewSlotOffer_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<InterviewSlotOfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CancelInterviewSlotOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewSlotOffersPath).Add(Guid.NewGuid()).Add(TicketController.CancelPath),
                null)
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# GetScorecardAttributeCoverage test:
$getScorecardAttributeCoveragePattern = @"
    [Fact]
    public async Task GetScorecardAttributeCoverage_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<List<ScorecardAttributeCoverageModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<GetAttributeCoverageInterviewKitQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.ScorecardAttributeCoveragePath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# GetOffers test:
$getOffersPattern = @"
    [Fact]
    public async Task GetOffers_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<List<OfferModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<ListOfferQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# GetOffer test:
$getOfferPattern = @"
    [Fact]
    public async Task GetOffer_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<GetOfferQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# CreateOffer test:
$createOfferPattern = @"
    [Fact]
    public async Task CreateOffer_WithExtendOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath),
                new SaveOfferModel { OfferedPosition = "Test Position", OfferedSalary = 100000 })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# UpdateOffer test:
$updateOfferPattern = @"
    [Fact]
    public async Task UpdateOffer_WithExtendOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<UpdateOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePutRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()),
                new SaveOfferModel { OfferedPosition = "Test Position", OfferedSalary = 100000 })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# SubmitOfferForApproval test:
$submitOfferForApprovalPattern = @"
    [Fact]
    public async Task SubmitOfferForApproval_WithExtendOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<SubmitForApprovalOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.SubmitPath),
                null)
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# ApproveOffer test:
$approveOfferPattern = @"
    [Fact]
    public async Task ApproveOffer_WithApproveOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<ApproveOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.ApprovePath),
                null)
            .WithPermission(PermissionConstants.ApproveOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# RejectOffer test:
$rejectOfferPattern = @"
    [Fact]
    public async Task RejectOffer_WithApproveOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<RejectOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.RejectPath),
                new RejectOfferModel { ReasonForRejection = "Test rejection reason" })
            .WithPermission(PermissionConstants.ApproveOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# ExtendOffer test:
$extendOfferPattern = @"
    [Fact]
    public async Task ExtendOffer_WithExtendOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<ExtendOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.ExtendPath),
                null)
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# RescindOffer test:
$rescindOfferPattern = @"
    [Fact]
    public async Task RescindOffer_WithExtendOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<RescindOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.RescindPath),
                new RescindOfferModel { ReasonForRescission = "Test rescission reason" })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

# BulkMoveStage test:
$bulkMoveStagePattern = @"
    [Fact]
    public async Task BulkMoveStage_AuthenticatedWithNoPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<List<BulkActionResultModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<BulkMoveStageTicketCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(TicketController.BulkPath).Add(TicketController.MoveStagePath),
                new BulkMoveStageModel { TicketIds = new[] { Guid.NewGuid() }, StageId = Guid.NewGuid() })
            .WithPermission("fake-permission-no-access")
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
"@

Write-Host "Patterns documented above. Apply each replacement manually in Visual Studio or via additional scripts."
