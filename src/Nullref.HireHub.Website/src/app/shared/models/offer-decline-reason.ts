/** Matches OfferDeclineReasonModel (Nullref.HireHub.Services.Core.Features.Offer.Models,
 * TIER0-CHUNK11B-SPEC.md §7) — a plain name catalog, no stageKind or default-template nuance
 * like Chunk 9's OutcomeReason. */
export interface OfferDeclineReason {
  id: string;
  name: string;
}

/** Body for POST /offer-decline-reasons and PUT /offer-decline-reasons/{id} — full replace on
 * update, same as every other Save/Update model in this app. */
export interface SaveOfferDeclineReasonPayload {
  name: string;
}
