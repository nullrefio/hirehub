namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 57a: the staffing clients, their facilities and their business contacts, created through <see cref="ClientService"/> as the administrator before any job exists, so that
/// <see cref="JobStory"/> and <see cref="AssignmentStory"/> can point every job and assignment at a facility record (<see cref="SeedContext.FacilityIdFor"/>).
/// </summary>
public static class ClientStory
{
    public static async Task Run(SeedContext ctx, DateTime at)
    {
        if (ctx.Profile.Clients.Count == 0)
            return;

        await TenantSetup.Step(ctx, at, async () =>
        {
            ctx.As(ctx.AdminKey);
            foreach (var client in ctx.Profile.Clients)
            {
                var created = await ctx.Clients.Create(new SaveClientModel { Name = client.Name, Kind = client.Kind, Website = client.Website, Phone = client.Phone, Notes = client.Notes });

                var facilities = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
                foreach (var facility in client.Facilities)
                {
                    var saved = await ctx.Clients.CreateFacility(created.Id, new SaveFacilityModel
                    {
                        Name = facility.Name, AddressLine1 = facility.AddressLine1, City = facility.City, State = facility.State, PostalCode = facility.PostalCode, Phone = facility.Phone,
                    });
                    facilities[facility.Name] = saved.Id;
                    ctx.FacilityIds[facility.Name] = saved.Id;
                }

                var contactIds = new List<(Guid Id, string? FacilityName, ClientContactRoleConstants Role)>();
                foreach (var contact in client.Contacts)
                {
                    var savedContact = await ctx.Clients.CreateContact(created.Id, new SaveClientContactModel
                    {
                        FacilityId = contact.FacilityName != null ? facilities[contact.FacilityName] : null,
                        FirstName = contact.FirstName, LastName = contact.LastName, Title = contact.Title, Role = contact.Role,
                        Email = contact.Email, Phone = contact.Phone, IsPrimary = contact.IsPrimary, Notes = contact.Notes,
                    });
                    contactIds.Add((savedContact.Id, contact.FacilityName, contact.Role));
                }

                // Chunk 58a: who a submittal at each facility is plausibly sent to. Billing and credentialing contacts are never the recipient of a submittal.
                var recipients = contactIds.Where(x => x.Role is ClientContactRoleConstants.HiringManager or ClientContactRoleConstants.NurseManager or ClientContactRoleConstants.MedicalDirector or ClientContactRoleConstants.MspCoordinator).ToList();
                foreach (var (facilityName, facilityId) in facilities)
                {
                    ctx.SubmittalContactIds[facilityId] = recipients.Where(x => x.FacilityName != null && string.Equals(x.FacilityName, facilityName, StringComparison.OrdinalIgnoreCase)).Select(x => x.Id)
                        .Concat(recipients.Where(x => x.FacilityName == null).Select(x => x.Id)).ToList();
                }
            }
        });
    }
}
