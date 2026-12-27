using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 53b: the radar's "Send renewal reminder". It sends the daily job's reminder (in-app notification, the same e-mail when there is no push) at once, records LastReminderAt
/// and leaves the automatic schedule's LastReminderDays alone; it refuses what the daily job would not remind about, and a second reminder inside 24 hours.</summary>
public class CredentialRenewalReminderTests : CredentialTestBase
{
    private static readonly DateOnly Day = new(2026, 10, 1);
    private static readonly DateTime Noon = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    private async Task<Guid> Credential(DateOnly? expires, string type = Bls)
        => (await BuildWallet().Create(NewCredential(TypeId(type), "RN-1", "TX", expires, issued: Day.AddYears(-1)))).Id;

    private List<TenantEntity.Notification> Reminders() => Rows().Where(x => x.Type == NotificationTypeConstants.DocumentExpiring).ToList();

    private static async Task<string> Refused(Func<Task> action) => (await Assert.ThrowsAsync<CodedUnprocessableException>(action)).Code;

    [Fact]
    public async Task ItNotifiesAndEmailsTheCandidate_RecordsWhen_AndKeepsTheAutomaticSchedule()
    {
        SeedTicket();
        var id = await Credential(Day.AddDays(20));
        SetExpiry(id, Day.AddDays(20), lastReminder: 60);

        var result = await BuildExpiry().SendRenewalReminderOn(Day, Noon, id);

        Assert.Equal(id, result.CredentialId);
        Assert.Equal(Noon, result.LastReminderAt);
        Assert.True(result.EmailSent);
        var note = Assert.Single(Reminders());
        Assert.Equal("Document expiring soon", note.Title);
        Assert.Equal("Your BLS expires in 20 days. Upload the renewed one.", note.Body);
        var (to, subject, body) = Assert.Single(Emails.Sent);
        Assert.Equal(CandidateEmail, to);
        Assert.Contains("BLS", subject);
        Assert.Contains("expires in 20 days", body);
        var row = Row(id);
        Assert.Equal(Noon, row.LastReminderAt);
        Assert.Equal(60, row.LastReminderDays);
    }

    [Fact]
    public async Task ACandidateWithPush_GetsTheNotification_ButNoEmail()
    {
        SeedTicket();
        var id = await Credential(Day.AddDays(20));
        GivePush(PartyOf(CandidateEmail));

        var result = await BuildExpiry().SendRenewalReminderOn(Day, Noon, id);

        Assert.False(result.EmailSent);
        Assert.Empty(Emails.Sent);
        Assert.Single(Reminders());
        Assert.Equal(Noon, Row(id).LastReminderAt);
    }

    [Fact]
    public async Task AnExpiredCredential_IsStillRemindedAbout_WithTheExpiredWording()
    {
        SeedTicket();
        var id = await Credential(Day.AddDays(-40));

        await BuildExpiry().SendRenewalReminderOn(Day, Noon, id);

        Assert.Equal("Document expired", Assert.Single(Reminders()).Title);
        Assert.Contains("has expired", Assert.Single(Emails.Sent).Body);
    }

    [Fact]
    public async Task ASecondReminderWithin24Hours_IsRefused_AndOneAfterwardsIsNot()
    {
        SeedTicket();
        var id = await Credential(Day.AddDays(20));
        var service = BuildExpiry();
        await service.SendRenewalReminderOn(Day, Noon, id);

        Assert.Equal("reminded_recently", await Refused(() => service.SendRenewalReminderOn(Day, Noon.AddHours(23), id)));
        Assert.Single(Reminders());

        await service.SendRenewalReminderOn(Day.AddDays(1), Noon.AddHours(24), id);

        Assert.Equal(2, Reminders().Count);
        Assert.Equal(Noon.AddHours(24), Row(id).LastReminderAt);
    }

    [Fact]
    public async Task AReminderTheDailyJobSentJustNow_CountsForTheCooldown()
    {
        SeedTicket();
        var id = await Credential(Day.AddDays(20));
        SetExpiry(id, Day.AddDays(20));
        using (var context = OpenTenantContext())
        {
            context.CandidateCredential.Single(x => x.Id == id).LastReminderAt = Noon.AddHours(-2);
            context.SaveChanges();
        }

        Assert.Equal("reminded_recently", await Refused(() => BuildExpiry().SendRenewalReminderOn(Day, Noon, id)));
        Assert.Empty(Reminders());
    }

    [Fact]
    public async Task ARejectedCredential_ACredentialWithoutExpiry_AndARenewedOne_AreRefused()
    {
        SeedTicket();
        var rejected = await Credential(Day.AddDays(5), Bls);
        using (var context = OpenTenantContext())
        {
            context.CandidateCredential.Single(x => x.Id == rejected).Status = CandidateCredentialStatusConstants.Rejected;
            context.SaveChanges();
        }

        var noExpiry = (await BuildWallet().Create(NewCredential(TypeId(Mmr), null, null, null))).Id;
        var old = await Credential(Day.AddDays(5), "ACLS");
        await Credential(Day.AddDays(700), "ACLS");
        var service = BuildExpiry();

        Assert.Equal("rejected", await Refused(() => service.SendRenewalReminderOn(Day, Noon, rejected)));
        Assert.Equal("no_expiry", await Refused(() => service.SendRenewalReminderOn(Day, Noon, noExpiry)));
        Assert.Equal("already_renewed", await Refused(() => service.SendRenewalReminderOn(Day, Noon, old)));
        Assert.Empty(Reminders());
        Assert.Empty(Emails.Sent);
    }

    [Fact]
    public async Task AnUnknownCredential_IsNotFound()
    {
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildExpiry().SendRenewalReminderOn(Day, Noon, Guid.NewGuid()));
    }
}
