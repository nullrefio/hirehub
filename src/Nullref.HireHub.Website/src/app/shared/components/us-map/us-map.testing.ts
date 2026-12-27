import { Provider } from '@angular/core';
import { Observable, of } from 'rxjs';
import { US_TILE_GRID } from '../us-state-map/us-state-map-model';
import { UsAtlasService, UsAtlasShapes } from './us-atlas.service';

/** Test fixture (not the real outline): every state and DC as a 40 x 40 square at its tile-grid cell, so a caller's spec can select `[data-state="XX"]` without downloading anything. */
export function squareShapes(codes: readonly string[] = US_TILE_GRID.map((t) => t.code)): UsAtlasShapes {
  return {
    states: US_TILE_GRID.filter((t) => codes.includes(t.code)).map((t) => {
      const x = 20 + t.col * 70;
      const y = 20 + t.row * 70;
      return { code: t.code, path: `M${x},${y}h40v40h-40Z`, centroid: [x + 20, y + 20] as [number, number], area: 1600 };
    }),
    borders: 'M60,20v40',
  };
}

export const TEST_SHAPES: UsAtlasShapes = squareShapes();

/** Replaces the outline download with a fixed result (default: the square fixture). */
export function provideUsAtlasStub(states: () => Observable<UsAtlasShapes> = () => of(TEST_SHAPES)): Provider {
  return { provide: UsAtlasService, useValue: { states } };
}
