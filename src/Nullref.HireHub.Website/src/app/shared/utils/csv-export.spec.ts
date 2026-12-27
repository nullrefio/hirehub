import { exportFallbackName, filenameFromDisposition, readBlobError, toHttpParams } from './csv-export';

describe('toHttpParams', () => {
  it('leaves out blank, null, undefined and false values', () => {
    const params = toHttpParams({ A: 'x', B: '', C: null, D: undefined, E: false, F: 0, G: true });
    expect(params.keys().sort()).toEqual(['A', 'F', 'G']);
    expect(params.get('F')).toBe('0');
    expect(params.get('G')).toBe('true');
  });

  it('repeats the name for an array and skips empty items', () => {
    const params = toHttpParams({ Ids: ['a', '', 'b'] });
    expect(params.getAll('Ids')).toEqual(['a', 'b']);
  });
});

describe('exportFallbackName', () => {
  it('uses the local date, zero padded', () => {
    expect(exportFallbackName('candidates', new Date(2026, 0, 5))).toBe('candidates-2026-01-05.csv');
  });
});

describe('filenameFromDisposition', () => {
  const fb = 'fallback.csv';

  it('reads a quoted file name', () => {
    expect(filenameFromDisposition('attachment; filename="pipeline-grid-2026-10-09.csv"', fb)).toBe('pipeline-grid-2026-10-09.csv');
  });

  it('prefers the UTF-8 form', () => {
    expect(filenameFromDisposition(`attachment; filename=x.csv; filename*=UTF-8''funnel%202026.csv`, fb)).toBe('funnel 2026.csv');
  });

  it('uses the fallback when there is no header or no csv name', () => {
    expect(filenameFromDisposition(null, fb)).toBe(fb);
    expect(filenameFromDisposition('attachment', fb)).toBe(fb);
    expect(filenameFromDisposition('attachment; filename="report.exe"', fb)).toBe(fb);
  });

  it('refuses a name with folders', () => {
    expect(filenameFromDisposition('attachment; filename="../evil.csv"', fb)).toBe(fb);
    expect(filenameFromDisposition(`attachment; filename*=UTF-8''..%2Fevil.csv`, fb)).toBe(fb);
  });

  it('falls back to the plain name when the encoded one is malformed', () => {
    expect(filenameFromDisposition(`attachment; filename="ok.csv"; filename*=UTF-8''%E0%A4%A.csv`, fb)).toBe('ok.csv');
  });
});

describe('readBlobError', () => {
  it('parses a JSON blob body', async () => {
    const err = { status: 422, error: new Blob([JSON.stringify({ message: 'Too many rows.' })], { type: 'application/json' }) };
    const read = (await readBlobError(err)) as { status: number; error: { message: string } };
    expect(read.status).toBe(422);
    expect(read.error.message).toBe('Too many rows.');
  });

  it('gives a null body when the blob is not JSON', async () => {
    const read = (await readBlobError({ error: new Blob(['<html>']) })) as { error: unknown };
    expect(read.error).toBeNull();
  });

  it('passes anything else through', async () => {
    const err = { error: { message: 'x' } };
    expect(await readBlobError(err)).toBe(err);
    expect(await readBlobError(null)).toBeNull();
  });
});
