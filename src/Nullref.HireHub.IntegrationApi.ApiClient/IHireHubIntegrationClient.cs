namespace Nullref.HireHub.IntegrationApi.ApiClient
{
    /// <summary>The whole Integration API, one property per API tag. Inject this (or a member) and fake it in your own tests.</summary>
    public interface IHireHubIntegrationClient
    {
        /// <summary>Checks the token and shows which integration client it acts as.</summary>
        IPingClient Ping { get; }

        /// <summary>The HireHub company profile.</summary>
        ICompanyClient Company { get; }

        /// <summary>The staff users of your company that you push FIRST (batch upsert, get, change feed, batch deactivate, reactivate and invite); needs the user-management opt-in.</summary>
        IUserClient Users { get; }

        /// <summary>The jobs you push (batch upsert, get, change feed).</summary>
        IJobClient Jobs { get; }

        /// <summary>HireHub's public postings and their screener questions (needs the postings opt-in).</summary>
        IPostingClient Postings { get; }

        /// <summary>The candidates you push (batch upsert), their resumes (batch upload) and unlinking (batch).</summary>
        ICandidateClient Candidates { get; }

        /// <summary>The applications you push (batch upsert), their status feed and withdrawal (batch).</summary>
        IApplicationClient Applications { get; }
    }
}
