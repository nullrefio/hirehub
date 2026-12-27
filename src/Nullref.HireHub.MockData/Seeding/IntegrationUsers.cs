using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using Nullref.HireHub.Services.Core.Features.StaffAction.Services;
using Nullref.HireHub.Services.Core.Features.StaffPassword.Models;
using Nullref.HireHub.Services.Core.Features.StaffPassword.Services;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>An external (job-board) staff user the seeder pushed, as the Integration API reads it back. For the harness output.
/// <see cref="CanSignIn"/> is true only when the account has a password (the one <c>SetKnownPassword</c> user, or a linked native staff member).</summary>
public sealed record SeededIntegrationUser(
    string ClientSlug,
    string ExternalId,
    string Name,
    string Email,
    string? Title,
    string? Phone,
    IReadOnlyList<string> ExternalRoles,
    IReadOnlyList<string> HireHubRoles,
    bool IsActive,
    bool LinkedExistingUser,
    bool CanSignIn);

/// <summary>The RestApi shares this database and sends REAL e-mail (AWS SES), so the seeder must never invite anybody. This is the sender the
/// staff password service gets here: it refuses (it is never reached, because every client has SendUserInvites = false and the seeder never
/// calls the invite route; if that ever changed, the service swallows the failure and nothing is sent).</summary>
internal sealed class SeedNoEmailSender : IEmailSender
{
    public Task Send(string toEmail, string subject, string body) => throw new NotSupportedException("The seeder never sends e-mail to the users it creates.");
}

/// <summary>
/// The job boards' own staff (M20), pushed through the real <see cref="IntegrationUserService"/> exactly as <c>POST users:batch</c> /
/// <c>POST users:deactivate</c> would (the API is batch-only for writes), and their place on the client-owned jobs. Everything the Integration API
/// controllers do is reproduced by composing the same services over the seeder's context (like <see cref="SeedContext.Create"/>), with one
/// difference that matters: the CALLING CLIENT is an <see cref="IntegrationClientContextService"/> built per client (what the API's middleware
/// fills from the bearer token), so every rule (role mapping, privileged roles, linking, ownership by client) fires and the audit entries name the
/// client and its token, not a staff member.
///
/// <para>Safety: no invitation is sent or queued. The clients are saved with SendUserInvites = false, the invite route is never called, and the
/// password service is wired to <see cref="SeedNoEmailSender"/>. Users are created without a password, like the real flow; one user per roster may
/// be given the seeder's staff password through the real set-password flow (a single-use token issued and consumed here, no mail) so a demo
/// can sign in as an external user, and a linked native staff member keeps their own password.</para>
///
/// <para>There is no randomness: the roster is fixed data in the profile, so a re-seed gives the same users.</para>
/// </summary>
public static class IntegrationUsers
{
    /// <summary>A documentation-range address (RFC 5737): the "caller" of the board's requests in the audit trail.</summary>
    private const string BoardIpAddress = "198.51.100.40";

    public static async Task<IReadOnlyList<SeededIntegrationUser>> Run(
        SeedContext ctx, IReadOnlyDictionary<string, IntegrationClientContextService> clients, Func<DateTime> next)
    {
        var seeded = new List<SeededIntegrationUser>();
        var staffPassword = ComposeStaffPassword(ctx);

        foreach (var client in ctx.Profile.IntegrationClients)
        {
            var roster = ctx.Profile.IntegrationUsers.Where(x => x.ClientSlug == client.Slug).ToList();
            if (roster.Count == 0)
                continue;

            var context = clients[client.Slug];
            await TenantSetup.Step(ctx, next(), async () =>
            {
                ctx.AsAnonymous(BoardIpAddress);
                var service = new IntegrationUserService(ctx.ServiceConfig, ctx.AdminContext, context, staffPassword.Service, new AuditService(ctx.ServiceConfig, context));

                // 1. Everyone who gets a new account: one batch, like a board's first sync. A failed item would be an error code the board sees; the
                // seeder's roster must not have one, so any failure aborts with the codes.
                var created = roster.Where(x => x.LinksStaffKey == null).ToList();
                var batch = await service.UpsertBatch(new BatchUpsertIntegrationUsersModel
                {
                    Items = created.Select(x => Fill(new BatchIntegrationUserItemModel { ExternalId = x.ExternalId }, x, x.Email!)).ToList(),
                });
                if (batch.Failed > 0)
                {
                    throw new InvalidOperationException("Integration user batch failed for " + client.Slug + ": "
                        + string.Join("; ", batch.Items.Where(x => x.Error != null).Select(x => $"{x.ExternalId} {x.Error!.Code}")));
                }

                // 2. A native HireHub staff member the board knows too: the client (LinkExistingUsers) adopts the account.
                foreach (var user in roster.Where(x => x.LinksStaffKey != null))
                    await service.Upsert(user.ExternalId, Fill(new UpsertIntegrationUserModel(), user, ctx.Email(user.LinksStaffKey!)));

                // 3. People who left the board: the real deactivate route (never a delete; ends their sessions).
                foreach (var user in roster.Where(x => x.Deactivate))
                    await service.Deactivate(user.ExternalId);

                // 4. The one user that can sign in: the real set-password flow, with a token issued and used on the spot (no e-mail).
                foreach (var user in roster.Where(x => x.SetKnownPassword))
                {
                    var account = await service.Get(user.ExternalId);
                    var token = await staffPassword.Tokens.Issue(StaffActionPurposeConstants.SetPassword, account.UserId, account.UserId, lifetime: StaffPasswordService.LinkLifetime);
                    var result = await staffPassword.Service.SetPassword(new SetStaffPasswordModel { Token = token, Password = ctx.Options.Password });
                    if (!result.Succeeded)
                        ctx.Logger.LogWarning("Could not give integration user {ExternalId} a password ({State}); the user stays without one.", user.ExternalId, result.State);
                }

                // 5. Read everyone back the way the board would (GET), for the harness output.
                foreach (var user in roster)
                {
                    var model = await service.Get(user.ExternalId);
                    seeded.Add(new SeededIntegrationUser(client.Slug, model.ExternalId, $"{model.FirstName} {model.LastName}", model.Email, model.Title, model.Phone,
                        model.ExternalRoles, model.Roles.Select(x => x.Name).ToList(), model.IsActive, user.LinksStaffKey != null, model.IsActive && model.HasPassword));
                }
            });
        }

        return seeded;
    }

    /// <summary>Puts the recruiter and the hiring team on each client-owned job, resolved from the board's own user ids by the real
    /// <see cref="IntegrationUserResolver"/> (a foreign or deactivated id would be refused, as in a job push). Writes them with the
    /// <see cref="JobService"/> calls <c>IntegrationJobService.Upsert</c> makes for people (SetRecruiter, CreateActor): re-pushing the whole job
    /// instead would be a full replace of its fields and a status change, and none of those calls checks that the job is client-owned, so
    /// "read-only for staff" (<c>Job.IntegrationClientId</c>, set just before) is untouched.</summary>
    public static async Task ApplyJobPeople(SeedContext ctx, IReadOnlyDictionary<string, IntegrationClientContextService> clients, Func<DateTime> next)
    {
        foreach (var people in ctx.Profile.IntegrationJobPeople)
        {
            var job = ctx.Jobs.Single(x => x.Definition.ExternalId == people.JobExternalId);
            var context = clients[job.Definition.IntegrationClientSlug!];

            await TenantSetup.Step(ctx, next(), async () =>
            {
                ctx.As(ctx.AdminKey);
                var resolver = new IntegrationUserResolver(ctx.ServiceConfig, context);
                var recruiter = await resolver.ResolveOptional("externalRecruiterUserId", people.RecruiterExternalUserId);
                var actors = await resolver.Resolve("externalActors", people.Actors.Select(x => x.ExternalUserId).ToList());

                if (recruiter != null)
                {
                    await ctx.Job.SetRecruiter(job.JobId, new SetJobRecruiterModel { RecruiterUserId = recruiter });
                    await ctx.Job.CreateActor(job.JobId, new CreateJobRoleActorModel { UserId = recruiter.Value, JobRole = JobRoleConstants.Recruiter });
                }

                for (var i = 0; i < actors.Count; i++)
                    await ctx.Job.CreateActor(job.JobId, new CreateJobRoleActorModel { UserId = actors[i], JobRole = people.Actors[i].Role });
            });
        }
    }

    /// <summary>The body of one push. No sourceUpdatedAt (a board's first sync), roles omitted when the roster user has none (default role).</summary>
    private static T Fill<T>(T model, DemoIntegrationUser user, string email) where T : UpsertIntegrationUserModel
    {
        model.Email = email;
        model.FirstName = user.FirstName;
        model.LastName = user.LastName;
        model.Phone = user.Phone;
        model.Title = user.Title;
        model.ExternalRoles = user.ExternalRoles.Count == 0 ? null : user.ExternalRoles.ToList();
        return model;
    }

    /// <summary>The real set-password service over the seeder's context, with a mail sender that refuses to send. The token service's
    /// service provider is only used by its e-mail-link actions, never by <c>Issue</c>, so an empty one is enough.</summary>
    private static (StaffActionTokenService Tokens, StaffPasswordService Service) ComposeStaffPassword(SeedContext ctx)
    {
        var tokens = new StaffActionTokenService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit, new TransitionRuleEvaluationService(ctx.ServiceConfig),
            new ServiceCollection().BuildServiceProvider());
        return (tokens, new StaffPasswordService(ctx.ServiceConfig, ctx.AdminContext, tokens, new SeedNoEmailSender(), ctx.Audit, ctx.Configuration));
    }
}
