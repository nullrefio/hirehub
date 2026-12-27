/**
 * Best-effort extraction of a server-supplied validation message from a failed HttpClient
 * call's error body, for surfacing in a toast.
 *
 * This app's existing catchError handlers (e.g. features/careers/apply/apply.ts,
 * features/offers/offer-acceptance.ts, features/scheduling/scheduling.ts) all assume a flat
 * `{ message: string }` body. That shape does not match every validation error this chunk's own
 * new screens can hit, though: a SaveEmailTemplateModel/SaveOutcomeReasonModel failing its
 * IValidatableObject.Validate() (e.g. TIER0-CHUNK9-SPEC.md §0 Decision 5's disallowed-token
 * check) is surfaced by ASP.NET's own model-validation response, whose shape (a `errors`
 * dictionary keyed by field, each value either a plain string array or an array of
 * `{ message }` objects depending on which validation path produced it — see
 * Nullref.HireHub.Infrastructure/ValidatableObjectExtensions.cs and
 * Nullref.HireHub.RestApi/Exceptions/ValidationResponseModels.cs) was not fully pinned down
 * from the client side. Rather than guess wrong and silently swallow the real message, this
 * tries every shape this app is known to produce, in order, and only falls back to a generic
 * message when nothing usable is present.
 */
export function extractServerErrorMessage(err: unknown, fallback: string): string {
  const body = (err as { error?: unknown } | null | undefined)?.error;
  if (body === null || body === undefined) return fallback;

  if (typeof body === 'string') {
    return body.trim().length > 0 ? body : fallback;
  }

  if (typeof body !== 'object') return fallback;
  const record = body as Record<string, unknown>;

  const message = record['message'];
  if (typeof message === 'string' && message.trim().length > 0) return message;

  // A bare `{ error: "..." }` body (e.g. 400/409 responses from a few controllers).
  const bareError = record['error'];
  if (typeof bareError === 'string' && bareError.trim().length > 0) return bareError;

  const errors = record['errors'];
  if (errors && typeof errors === 'object') {
    const messages: string[] = [];
    for (const value of Object.values(errors as Record<string, unknown>)) {
      if (!Array.isArray(value)) continue;
      for (const item of value) {
        if (typeof item === 'string' && item.trim().length > 0) {
          messages.push(item);
        } else if (
          item &&
          typeof item === 'object' &&
          typeof (item as Record<string, unknown>)['message'] === 'string'
        ) {
          messages.push((item as Record<string, unknown>)['message'] as string);
        }
      }
    }
    if (messages.length > 0) return messages.join(' ');
  }

  const errorMessage = record['errorMessage'];
  if (typeof errorMessage === 'string' && errorMessage.trim().length > 0) return errorMessage;

  // ProblemDetails from typed service exceptions (403/409/422): `detail` carries the real reason.
  const detail = record['detail'];
  if (typeof detail === 'string' && detail.trim().length > 0) return detail;

  const title = record['title'];
  if (typeof title === 'string' && title.trim().length > 0) return title;

  return fallback;
}
