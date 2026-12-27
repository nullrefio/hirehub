import { HttpParams } from '@angular/common/http';

/**
 * Chunk 59c: the pure parts of a server CSV export (the grid, the candidates list, the submittals list and every analytics table download a
 * `text/csv` file from the API). No Angular services here, so the rules are unit tested on their own.
 */

/** Query values an export sends: blank, null, undefined and false are left out; an array is sent as a repeated name; everything else as text. */
export type ExportParamValue = string | number | boolean | readonly string[] | null | undefined;
export type ExportParams = Record<string, ExportParamValue>;

export function toHttpParams(values: ExportParams): HttpParams {
  let params = new HttpParams();
  for (const [name, value] of Object.entries(values)) {
    if (value === null || value === undefined || value === '' || value === false) continue;
    if (Array.isArray(value)) {
      for (const item of value) if (item !== '') params = params.append(name, item);
      continue;
    }
    params = params.set(name, String(value));
  }
  return params;
}

/** `candidates-2026-10-09.csv`, from the viewer's local date: used when the response does not name the file. */
export function exportFallbackName(base: string, now: Date = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${base}-${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}.csv`;
}

/** The file name in a `Content-Disposition` header (`filename*=UTF-8''...` first, then `filename="..."`), or the fallback when there is none or it is not a plain file name. */
export function filenameFromDisposition(header: string | null | undefined, fallback: string): string {
  if (!header) return fallback;
  const star = /filename\*\s*=\s*(?:UTF-8|utf-8)''([^;]+)/.exec(header);
  const plain = /filename\s*=\s*"?([^";]+)"?/.exec(header);
  let name: string | undefined;
  try {
    name = star ? decodeURIComponent(star[1].trim()) : plain?.[1]?.trim();
  } catch {
    name = plain?.[1]?.trim();
  }
  // Only a plain file name is trusted: no folders, nothing that is not a .csv.
  return name && /^[\w][\w .()-]*\.csv$/i.test(name) ? name : fallback;
}

/** The message of an error whose body came back as a blob (the export asks for a blob, so a 422's JSON arrives as one). Anything unreadable gives the fallback through the caller's own extraction. */
export async function readBlobError(err: unknown): Promise<unknown> {
  const body = (err as { error?: unknown } | null | undefined)?.error;
  if (typeof Blob === 'undefined' || !(body instanceof Blob)) return err;
  try {
    const text = await body.text();
    return { ...(err as object), error: JSON.parse(text) as unknown };
  } catch {
    return { ...(err as object), error: null };
  }
}
