/** The parts of SavedViewModel the app reads. The filter itself is applied on the server. */
export interface SavedView {
  id: string;
  name: string;
  ownerUserId: string;
  /** "Private" or "Tenant" (shared with the whole company). */
  shareScope: 'Private' | 'Tenant';
  subject: string;
  /** Chunk 59a: the grid's chosen columns in order (built-in keys and `cf:<custom field id>`), or null/absent for the default set. */
  gridColumns?: string[] | null;
  /** Chunk 59a: the grid's sort as `column` or `column:asc|desc`, or null/absent for the default (longest in stage first). */
  gridSort?: string | null;
  /** Chunk 60b: the owner pinned the view into the Queues page's rail as a custom queue. */
  queuePinned?: boolean;
}
