/** Matches OfferLetterTemplateModel (Nullref.HireHub.Services.Core.Features.Offer.Models,
 * TIER0-CHUNK11B-SPEC.md §7). Subject/Body may only contain the fixed six-token allow-list —
 * {{candidate.first_name}}, {{candidate.last_name}}, {{job.title}}, {{company.name}},
 * {{offer.compensation}}, {{offer.start_date}} — an unrecognized token is rejected server-side,
 * naming the offending token. This is a separate, larger allow-list than Chunk 9's
 * EmailTemplate one (four tokens, no offer.* members) — don't conflate the two. */
export interface OfferLetterTemplate {
  id: string;
  name: string;
  subject: string;
  body: string;
  /** Server-assigned, bumped on every update. Display-only — never send it in a save payload. */
  version: number;
}

/** Body for POST /offer-letter-templates and PUT /offer-letter-templates/{id} — full replace on
 * update, same as every other Save/Update model in this app. No id, no version. */
export interface SaveOfferLetterTemplatePayload {
  name: string;
  subject: string;
  body: string;
}
