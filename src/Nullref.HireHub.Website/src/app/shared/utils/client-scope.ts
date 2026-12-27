/**
 * Chunk 57b: the "only this client / facility" narrowing a link from the client page puts in the query string (`/board?clientId=...&clientName=Mercy%20Health`). The board, the assignment timeline,
 * the ending-soon queue and the job list read it; the ids filter on the server (or in the browser for the job list), and `clientName` is only the words of the banner. Pure functions, no Angular.
 */
export interface ClientScope {
  clientId: string | null;
  facilityId: string | null;
  /** The client's name, for the banner only. Never filters. */
  name: string | null;
}

export const NO_CLIENT_SCOPE: ClientScope = { clientId: null, facilityId: null, name: null };

/** Reads the scope from query parameters (a `ParamMap`-like getter, which may be missing in a test). Blank values mean "no scope". */
export function readClientScope(get: ((name: string) => string | null) | null | undefined): ClientScope {
  const text = (name: string) => {
    const value = get?.(name)?.trim();
    return value ? value : null;
  };
  return { clientId: text('clientId'), facilityId: text('facilityId'), name: text('clientName') };
}

export function isClientScopeActive(scope: ClientScope): boolean {
  return scope.clientId !== null || scope.facilityId !== null;
}

/** The query parameters that produce the scope, omitting the parts that are not set. */
export function clientScopeParams(scope: Partial<ClientScope>): Record<string, string> {
  const params: Record<string, string> = {};
  if (scope.clientId) params['clientId'] = scope.clientId;
  if (scope.facilityId) params['facilityId'] = scope.facilityId;
  if (scope.name) params['clientName'] = scope.name;
  return params;
}

/** What the banner says the page is narrowed to: "Mercy Health", or "one client" / "one facility" when the link carried no name. */
export function describeClientScope(scope: ClientScope): string {
  if (scope.name) return scope.name;
  return scope.facilityId && !scope.clientId ? 'one facility' : 'one client';
}
