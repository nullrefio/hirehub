/** Matches EmailTemplateModel (Nullref.HireHub.Services.Core.Features.Email.Models,
 * TIER0-CHUNK9-SPEC.md §8). Subject/Body may only contain the fixed four-token allow-list —
 * {{candidate.first_name}}, {{candidate.last_name}}, {{job.title}}, {{company.name}} — an
 * unrecognized token is rejected server-side, naming the offending token. */
export interface EmailTemplate {
  id: string;
  name: string;
  subject: string;
  body: string;
}

/** Body for POST /email-templates and PUT /email-templates/{id} — full replace on update. */
export interface SaveEmailTemplatePayload {
  name: string;
  subject: string;
  body: string;
}
