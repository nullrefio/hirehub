import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { geoPath } from 'd3-geo';
import { Observable, map, shareReplay } from 'rxjs';
import { feature, mesh } from 'topojson-client';
import type { GeometryCollection, Topology } from 'topojson-specification';
import { US_FIPS_TO_CODE } from './us-map-model';

/** One state of the outline file, ready to draw: an svg path in the 975 x 610 viewport, its centre and its area in square pixels. */
export interface UsAtlasState {
  code: string;
  path: string;
  centroid: [number, number];
  area: number;
}

/** The outline data the map draws: the states and one path of the borders they share. */
export interface UsAtlasShapes {
  states: UsAtlasState[];
  borders: string;
}

/** Where the outline file is served (a static asset, copied from `us-atlas` into `public/geo`; never imported, so it is not in a JavaScript chunk). Relative to the site root. */
export const US_ATLAS_URL = '/geo/states-albers-10m.json';

/**
 * Chunk 68b: loads the US outline once (`shareReplay`, so every map on the page shares one download) and turns the TopoJSON into plain path strings. The file is pre-projected, so `geoPath()` has no projection.
 * Not the API: no base URL and no auth header, so it also works on the kiosk page. A failed load errors the stream and the map shows its grid instead; the next subscriber tries again.
 */
@Injectable({ providedIn: 'root' })
export class UsAtlasService {
  private readonly http = inject(HttpClient);
  private shapes$: Observable<UsAtlasShapes> | null = null;

  states(): Observable<UsAtlasShapes> {
    // shareReplay resets after an error, so the next map to subscribe tries the download again
    this.shapes$ ??= this.http.get<Topology>(US_ATLAS_URL).pipe(
      map((topology) => toShapes(topology)),
      shareReplay({ bufferSize: 1, refCount: false }),
    );
    return this.shapes$;
  }
}

/** TopoJSON of the us-atlas states file to drawable paths. Exported for the spec. */
export function toShapes(topology: Topology): UsAtlasShapes {
  const states = topology.objects['states'] as GeometryCollection;
  const path = geoPath();
  const collection = feature(topology, states);
  const out: UsAtlasState[] = [];
  for (const f of collection.features) {
    const code = US_FIPS_TO_CODE[String(f.id ?? '')];
    const d = path(f);
    if (!code || !d) continue;
    const c = path.centroid(f);
    out.push({ code, path: d, centroid: [c[0], c[1]], area: path.area(f) });
  }
  return { states: out, borders: path(mesh(topology, states, (a, b) => a !== b)) ?? '' };
}
