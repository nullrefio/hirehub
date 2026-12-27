/** Chunk 68b: the pattern fill of a tile style (the hatch, privilege, surplus and unmet patterns are defined in the map's svg under `<uid>-...`), or null when CSS fills the style. Shared by the tile grid, the outline map and the legend. */
export function usMapFill(uid: string, style: string): string | null {
  switch (style) {
    case 'hatch':
      return `url(#${uid}-hatch)`;
    case 'privilege':
      return `url(#${uid}-privilege)`;
    case 'gap-surplus':
      return `url(#${uid}-surplus)`;
    case 'gap-unmet':
      return `url(#${uid}-unmet)`;
    default:
      return null;
  }
}
