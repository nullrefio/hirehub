using System.Text.RegularExpressions;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// Post-processes the NSwag output written to <c>Nullref.HireHub.IntegrationApi.ApiClient/model.g.cs</c> (via the generator's <c>BeforeWrite</c> event),
/// for the two things <c>Nullref.Common.SwaggerGeneration.ClientConfig</c> cannot configure:
/// <list type="bullet">
/// <item>Dates: the generator maps <c>date-time</c> to <c>NodaTime.LocalDateTime</c> and <c>date</c> to <c>NodaTime.LocalDate</c>. The boards should not need NodaTime, so they become
/// <see cref="DateTimeOffset"/> (every wire timestamp is UTC ISO-8601 with a Z) and <see cref="DateOnly"/>, and the <c>updatedSince</c> query value is always sent as UTC ("o").</item>
/// <item>Method names: the generator names operations from the path ("JobsGetAsync" for both the single get and the list, which makes overloads with different meanings), and it ignores
/// <c>operationId</c>. The table below gives every operation a clear name (<c>JobClient.UpsertBatchAsync</c>, <c>ListAsync</c>, <c>GetAsync</c>); the rules that tell a single get from a list look at the first
/// argument. Writes are batch-only, and a path like <c>/users:batch</c> or <c>/candidates:resumes</c> comes out of the generator as <c>Users:batchAsync</c> / <c>Candidates:resumesAsync</c> (the tag, a colon and the verb),
/// which is not a C# name, so every such operation needs a rule here (<c>UpsertBatchAsync</c>, <c>DeactivateBatchAsync</c>, <c>UnlinkBatchAsync</c>, <c>UploadResumesAsync</c>, <c>WithdrawBatchAsync</c>, ...). Adding an operation whose generated name is not in the table keeps its generated name; the ApiClient tests fail when two methods of one client end up with the same name.</item>
/// </list>
/// The output must not contain NodaTime afterwards; the processor throws if it does.
/// </summary>
internal static class ApiClientPostProcessor
{
    // (generated name, what follows "Name(" - a declaration or a call - to pick this rule, new name)
    private static readonly (string Old, string FirstArgument, string New)[] Renames =
    [
        ("ApplicationsGetAsync", @"(string externalId|externalId,)", "GetAsync"),
        ("ApplicationsGetAsync", @"(IntegrationApplicationStatusConstants\? status|status,)", "ListAsync"),
        ("Applications:batchAsync", "", "UpsertBatchAsync"),
        ("Applications:withdrawAsync", "", "WithdrawBatchAsync"),
        // GET /candidates/{externalId} is the only operation on that path now: the generator drops the verb from a name nothing else shares ("CandidatesAsync", like "CompanyAsync"); the verb form stays for a future second operation.
        ("CandidatesAsync", "", "GetAsync"),
        ("CandidatesGetAsync", "", "GetAsync"),
        ("Candidates:batchAsync", "", "UpsertBatchAsync"),
        ("Candidates:unlinkAsync", "", "UnlinkBatchAsync"),
        ("Candidates:resumesAsync", "", "UploadResumesAsync"),
        ("CompanyAsync", "", "GetAsync"),
        ("JobsGetAsync", @"(string externalId|externalId,)", "GetAsync"),
        ("JobsGetAsync", @"(IntegrationJobStatusConstants\? status|status,)", "ListAsync"),
        ("Jobs:batchAsync", "", "UpsertBatchAsync"),
        ("PostingsGetAsync", @"(System\.DateTimeOffset\? updatedSince|updatedSince,)", "ListAsync"),
        ("PostingsGetAsync", @"(System\.Guid id|id,)", "GetAsync"),
        ("QuestionsAsync", "", "GetQuestionsAsync"),
        ("UsersGetAsync", @"(string externalId|externalId,)", "GetAsync"),
        ("UsersGetAsync", @"(bool\? isActive|isActive,)", "ListAsync"),
        ("Users:batchAsync", "", "UpsertBatchAsync"),
        ("Users:deactivateAsync", "", "DeactivateBatchAsync"),
        ("Users:reactivateAsync", "", "ReactivateBatchAsync"),
        ("Users:inviteAsync", "", "InviteBatchAsync"),
    ];

    public static string Apply(string contents)
    {
        contents = contents
            .Replace("NodaTime.LocalDateTime", "System.DateTimeOffset", StringComparison.Ordinal)
            .Replace("NodaTime.LocalDate", "System.DateOnly", StringComparison.Ordinal)
            .Replace("updatedSince.Value.ToString(\"s\", System.Globalization.CultureInfo.InvariantCulture)",
                     "updatedSince.Value.UtcDateTime.ToString(\"o\", System.Globalization.CultureInfo.InvariantCulture)", StringComparison.Ordinal);

        foreach (var (oldName, firstArgument, newName) in Renames)
            contents = Regex.Replace(contents, $@"\b{oldName}\((?={firstArgument})", $"{newName}(", RegexOptions.CultureInvariant);

        if (contents.Contains("NodaTime", StringComparison.Ordinal) || contents.Contains(".ToString(\"s\"", StringComparison.Ordinal))
            throw new InvalidOperationException("The generated client still contains NodaTime types or a non-UTC date format: extend ApiClientPostProcessor.");
        return contents;
    }
}
