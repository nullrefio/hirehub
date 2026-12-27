import { NO_CLIENT_SCOPE, clientScopeParams, describeClientScope, isClientScopeActive, readClientScope } from './client-scope';

describe('client scope', () => {
  const from = (params: Record<string, string>) => readClientScope((name) => params[name] ?? null);

  it('reads nothing from an empty or missing query', () => {
    expect(from({})).toEqual(NO_CLIENT_SCOPE);
    expect(from({ clientId: '  ', facilityId: '' })).toEqual(NO_CLIENT_SCOPE);
    expect(readClientScope(null)).toEqual(NO_CLIENT_SCOPE);
    expect(readClientScope(undefined)).toEqual(NO_CLIENT_SCOPE);
    expect(isClientScopeActive(NO_CLIENT_SCOPE)).toBe(false);
  });

  it('reads the ids and the name, trimmed', () => {
    const scope = from({ clientId: ' c1 ', facilityId: 'f1', clientName: ' Mercy Health ' });
    expect(scope).toEqual({ clientId: 'c1', facilityId: 'f1', name: 'Mercy Health' });
    expect(isClientScopeActive(scope)).toBe(true);
  });

  it('is not active on a name alone', () => {
    expect(isClientScopeActive(from({ clientName: 'Mercy' }))).toBe(false);
  });

  it('writes back only what is set', () => {
    expect(clientScopeParams({})).toEqual({});
    expect(clientScopeParams({ clientId: 'c1', name: 'Mercy' })).toEqual({ clientId: 'c1', clientName: 'Mercy' });
    expect(clientScopeParams(from({ clientId: 'c1', facilityId: 'f1' }))).toEqual({ clientId: 'c1', facilityId: 'f1' });
  });

  it('describes the scope in words', () => {
    expect(describeClientScope(from({ clientId: 'c1', clientName: 'Mercy Health' }))).toBe('Mercy Health');
    expect(describeClientScope(from({ clientId: 'c1' }))).toBe('one client');
    expect(describeClientScope(from({ facilityId: 'f1' }))).toBe('one facility');
  });
});
