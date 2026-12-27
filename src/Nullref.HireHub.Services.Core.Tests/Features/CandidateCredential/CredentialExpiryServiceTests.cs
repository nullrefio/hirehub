using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>The daily reminder job: the schedule of each type, idempotence, push and email, who is not reminded (rejected, renewed, long expired, no expiry), and the recruiter digest.</summary>
public class CredentialExpiryServiceTests : CredentialTestBase
{
    private static readonly DateOnly Day = new(2026, 10, 1);

    private async Task<Guid> Credential(DateOnly expires, string type = StateLicence)
    {
        var created = await BuildWallet().Create(NewCredential(TypeId(type), "RN-1", "TX", expires, issued: Day.AddYears(-1)));
        return created.Id;
    }

    private List<TenantEntity.Notification> Reminders() => Rows().Where(x => x.Type == NotificationTypeConstants.DocumentExpiring).ToList();

    [Theory]
    [InlineData(61, false)]
    [InlineData(60, true)]
    [InlineData(31, true)]
    [InlineData(1, true)]
    [InlineData(0, true)]
    [InlineData(-3, true)]
    [InlineData(-8, false)]
    public async Task ACredential_IsRemindedOnceItsDaysLeftReachTheSchedule(int daysLeft, bool reminded)
    {
        SeedTicket();
        await Credential(Day.AddDays(daysLeft));

        var run = await BuildExpiry().SendDueRemindersOn(Day);

        Assert.Equal(reminded ? 1 : 0, run.RemindersSent);
        Assert.Equal(reminded ? 1 : 0, Reminders().Count);
    }

    [Fact]
    public async Task TheReminders_FollowTheScheduleDownToTheDayItExpires_AndNeverRepeat()
    {
        SeedTicket();
        var id = await Credential(Day.AddDays(60));
        var service = BuildExpiry();

        Assert.Equal(1, (await service.SendDueRemindersOn(Day)).RemindersSent);
        Assert.Equal(0, (await service.SendDueRemindersOn(Day)).RemindersSent);
        Assert.Equal(0, (await service.SendDueRemindersOn(Day.AddDays(10))).RemindersSent);
        Assert.Equal(1, (await service.SendDueRemindersOn(Day.AddDays(30))).RemindersSent);
        Assert.Equal(0, (await service.SendDueRemindersOn(Day.AddDays(31))).RemindersSent);
        Assert.Equal(1, (await service.SendDueRemindersOn(Day.AddDays(46))).RemindersSent);
        Assert.Equal(1, (await service.SendDueRemindersOn(Day.AddDays(53))).RemindersSent);
        Assert.Equal(1, (await service.SendDueRemindersOn(Day.AddDays(60))).RemindersSent);
        Assert.Equal(0, (await service.SendDueRemindersOn(Day.AddDays(61))).RemindersSent);

        Assert.Equal(5, Reminders().Count);
        Assert.Equal(0, Row(id).LastReminderDays);
    }

    [Fact]
    public async Task ACredentialThatWasMissedForADay_StillGetsTheSmallestThresholdItReached_NotEveryOneItSkipped()
    {
        SeedTicket();
        await Credential(Day.AddDays(20));

        var run = await BuildExpiry().SendDueRemindersOn(Day);

        Assert.Equal(1, run.RemindersSent);
        Assert.Equal(30, Row(OnlyCredentialId()).LastReminderDays);
    }

    private Guid OnlyCredentialId()
    {
        using var context = OpenTenantContext();
        return context.CandidateCredential.Single().Id;
    }

    [Fact]
    public async Task TheNotification_CarriesTheTypeAndTheDays_NotNames_AndOpensTheDocument()
    {
        SeedTicket();
        var id = await Credential(Day.AddDays(7), Bls);

        await BuildExpiry().SendDueRemindersOn(Day);

        var note = Assert.Single(Reminders());
        Assert.Equal(PartyOf(CandidateEmail), note.PartyId);
        Assert.Equal("Document expiring soon", note.Title);
        Assert.Equal("Your BLS expires in 7 days. Upload the renewed one.", note.Body);
        Assert.Equal($"/candidate/credentials/{id}", note.DataJson["route"]);
        Assert.Equal("7", note.DataJson["daysLeft"]);
        AssertGeneric(note);
    }

    [Theory]
    [InlineData(1, "Document expires tomorrow")]
    [InlineData(0, "Document expires today")]
    [InlineData(-2, "Document expired")]
    public async Task TheTitle_SaysTomorrowTodayOrExpired(int daysLeft, string title)
    {
        SeedTicket();
        await Credential(Day.AddDays(daysLeft), Bls);

        await BuildExpiry().SendDueRemindersOn(Day);

        Assert.Equal(title, Assert.Single(Reminders()).Title);
    }

    [Fact]
    public async Task ACandidateWithoutPush_IsEmailedToo_WithALinkToTheirPortal_AndACandidateWithPushIsNot()
    {
        SeedTicket();
        await Credential(Day.AddDays(14), Bls);

        var run = await BuildExpiry().SendDueRemindersOn(Day);

        Assert.Equal(1, run.EmailsSent);
        var (to, subject, body) = Assert.Single(Emails.Sent);
        Assert.Equal(CandidateEmail, to);
        Assert.Contains("BLS", subject);
        Assert.Contains("expires in 14 days", body);
        Assert.Contains("https://careers.example.com/careers/acme/my", body);

        Emails.Sent.Clear();
        GivePush(PartyOf(CandidateEmail));
        await Credential(Day.AddDays(7), "ACLS");
        var second = await BuildExpiry().SendDueRemindersOn(Day);

        Assert.Equal(1, second.RemindersSent);
        Assert.Equal(0, second.EmailsSent);
        Assert.Empty(Emails.Sent);
    }

    [Fact]
    public async Task ACandidateWhoSwitchedTheEmailOff_IsNotEmailed_ButStillGetsTheInAppReminder()
    {
        SeedTicket();
        await Credential(Day.AddDays(14), Bls);
        var party = PartyOf(CandidateEmail);
        using (var context = OpenTenantContext())
        {
            context.NotificationPreference.Add(new TenantEntity.NotificationPreference { PartyId = party, Type = NotificationTypeConstants.DocumentExpiring, PushEnabled = false, EmailEnabled = false });
            context.SaveChanges();
        }

        var run = await BuildExpiry().SendDueRemindersOn(Day);

        Assert.Equal(1, run.RemindersSent);
        Assert.Equal(0, run.EmailsSent);
        Assert.Equal(NotificationPushStatusConstants.Skipped, Assert.Single(Reminders()).PushStatus);
    }

    [Fact]
    public async Task RejectedCredentials_CredentialsWithoutExpiry_AndRetiredTypes_AreNotRemindedAbout()
    {
        SeedTicket();
        var rejected = await Credential(Day.AddDays(5), Bls);
        using (var context = OpenTenantContext())
        {
            context.CandidateCredential.Single(x => x.Id == rejected).Status = CandidateCredentialStatusConstants.Rejected;
            context.SaveChanges();
        }

        await BuildWallet().Create(NewCredential(TypeId(Mmr), null, null, null));
        var retired = await Credential(Day.AddDays(5), "ACLS");
        using (var context = OpenTenantContext())
        {
            context.CredentialType.Single(x => x.Name == "ACLS").IsActive = false;
            context.SaveChanges();
        }

        var run = await BuildExpiry().SendDueRemindersOn(Day);

        Assert.Equal(0, run.RemindersSent);
        Assert.Null(Row(retired).LastReminderDays);
    }

    [Fact]
    public async Task ARenewal_UploadedAsANewCredentialOfTheSameType_StopsTheOldOnesReminders()
    {
        SeedTicket();
        await Credential(Day.AddDays(5), Bls);
        await Credential(Day.AddDays(700), Bls);

        var run = await BuildExpiry().SendDueRemindersOn(Day);

        Assert.Equal(0, run.RemindersSent);
    }

    [Fact]
    public async Task ChangingTheExpiryDate_RestartsTheSchedule()
    {
        SeedTicket();
        var id = await Credential(Day.AddDays(5), Bls);
        var service = BuildExpiry();
        await service.SendDueRemindersOn(Day);
        Assert.Equal(7, Row(id).LastReminderDays);

        await BuildWallet().Update(id, new UpdateCandidateCredentialModel { Details = new CredentialDetailsModel { ExpiresOn = Day.AddDays(40) } });
        Assert.Null(Row(id).LastReminderDays);

        Assert.Equal(1, (await service.SendDueRemindersOn(Day)).RemindersSent);
        Assert.Equal(60, Row(id).LastReminderDays);
    }

    [Fact]
    public async Task TheRecruitersOfTheCandidatesOpenApplications_GetOneDigestEach_AndSomeoneElsesCandidatesAreLeftOut()
    {
        var recruiter = NewUser(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates);
        SeedTicket(jobRecruiter: recruiter);
        SeedTicket(jobRecruiter: recruiter);
        SeedTicket(Other, jobRecruiter: UserId);
        await Credential(Day.AddDays(5), Bls);
        await Credential(Day.AddDays(3), "ACLS");
        SignInCandidate(Other);
        await BuildWallet().Create(NewCredential(TypeId(Bls), null, null, Day.AddDays(2)));

        var run = await BuildExpiry().SendDueRemindersOn(Day);

        Assert.Equal(3, run.RemindersSent);
        Assert.Equal(2, run.RecruiterDigests);
        var digest = Assert.Single(RowsOf(StaffParty(recruiter)), x => x.Type == NotificationTypeConstants.CredentialsExpiring);
        Assert.Equal("2 candidate documents are expiring or expired.", digest.Body);
        Assert.Equal("/recruiter/today", digest.DataJson["route"]);
        var janes = Assert.Single(RowsOf(StaffParty(UserId)), x => x.Type == NotificationTypeConstants.CredentialsExpiring);
        Assert.Equal("1 candidate document is expiring or expired.", janes.Body);
    }

    [Fact]
    public async Task ANoOpRun_AndAnEmptyTenant_DoNothing()
    {
        Assert.Equal(new CredentialExpiryRun(0, 0, 0), await BuildExpiry().SendDueRemindersOn(Day));
        SeedTicket();
        await Credential(Day.AddDays(300));
        Assert.Equal(new CredentialExpiryRun(0, 0, 0), await BuildExpiry().SendDueRemindersOn(Day));
    }

    [Fact]
    public async Task ATypesOwnSchedule_IsHonoured()
    {
        SeedTicket();
        using (var context = OpenTenantContext())
        {
            context.CredentialType.Single(x => x.Name == Bls).ReminderDays = [90, 3];
            context.SaveChanges();
        }

        var id = await Credential(Day.AddDays(89), Bls);

        var service = BuildExpiry();
        Assert.Equal(1, (await service.SendDueRemindersOn(Day)).RemindersSent);
        Assert.Equal(90, Row(id).LastReminderDays);
        Assert.Equal(0, (await service.SendDueRemindersOn(Day.AddDays(80))).RemindersSent);
        Assert.Equal(1, (await service.SendDueRemindersOn(Day.AddDays(87))).RemindersSent);
        Assert.Equal(3, Row(id).LastReminderDays);
    }
}
