import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * Stroke icons for the public marketing site. 20x20 viewBox, drawn with currentColor so they
 * pick up whatever colour the surrounding text/tile uses in either theme. Kept as one small
 * lookup table rather than an icon-font dependency -- the app has no icon library and the
 * marketing pages only need a couple of dozen glyphs.
 */
const PATHS: Record<string, string[]> = {
  board: ['M3 3.5h4v13H3z', 'M8.5 3.5h4v8.5h-4z', 'M14 3.5h3v10.5h-3z'],
  users: [
    'M7.2 9.2a2.7 2.7 0 1 0 0-5.4 2.7 2.7 0 0 0 0 5.4z',
    'M2.5 16.5c0-2.9 2.1-4.8 4.7-4.8s4.7 1.9 4.7 4.8',
    'M13.8 9a2.1 2.1 0 1 0 0-4.2',
    'M14.2 11.8c1.9.3 3.3 1.8 3.3 4.2',
  ],
  calendar: ['M3.5 5h13v11.5h-13z', 'M3.5 8.5h13', 'M7 3v3.5', 'M13 3v3.5', 'M7 12h2', 'M11 12h2'],
  chat: ['M3.5 4.5h13v9h-7.5l-3.5 3v-3h-2z', 'M7 8.2h6', 'M7 10.5h4'],
  chart: ['M3.5 16.5h13', 'M5.5 13.5v-3', 'M9 13.5V6', 'M12.5 13.5v-5', 'M16 13.5V4'],
  bolt: ['M11 2.5L4.5 11h5l-1 6.5 6.5-8.5h-5z'],
  shield: ['M10 2.8l6 2.3v4.6c0 3.7-2.6 6.4-6 7.5-3.4-1.1-6-3.8-6-7.5V5.1z', 'M7.3 10l1.9 1.9 3.6-3.8'],
  clock: ['M10 17a7 7 0 1 0 0-14 7 7 0 0 0 0 14z', 'M10 6v4.3l2.8 1.7'],
  doc: ['M5 2.8h6.5L15 6.3v10.9H5z', 'M11.5 2.8v3.5H15', 'M7.5 10h5', 'M7.5 13h5'],
  mail: ['M3 5h14v10H3z', 'M3.4 5.5L10 10.8l6.6-5.3'],
  check: ['M4.5 10.5l3.5 3.5 7.5-8'],
  arrow: ['M4 10h11.5', 'M11 5.5l4.5 4.5-4.5 4.5'],
  lock: ['M5 9h10v8H5z', 'M7 9V6.5a3 3 0 0 1 6 0V9', 'M10 12v2'],
  globe: [
    'M10 17a7 7 0 1 0 0-14 7 7 0 0 0 0 14z',
    'M3 10h14',
    'M10 3c2 2 2.8 4.4 2.8 7S12 15 10 17c-2-2-2.8-4.4-2.8-7S8 5 10 3z',
  ],
  flow: ['M3 4.5h5v4H3z', 'M12 11.5h5v4h-5z', 'M5.5 8.5v4.5h6.5', 'M14.5 11.5V7H8'],
  star: ['M10 2.8l2.2 4.6 5 .6-3.7 3.4 1 5-4.5-2.5-4.5 2.5 1-5L2.8 8l5-.6z'],
  heart: ['M10 16.5s-6.5-3.8-6.5-8.3A3.5 3.5 0 0 1 10 6.3a3.5 3.5 0 0 1 6.5 1.9c0 4.5-6.5 8.3-6.5 8.3z'],
  building: ['M4 17V3.5h8V17', 'M12 8h4v9', 'M2.5 17h15', 'M6.5 6.5h1', 'M8.8 6.5h1', 'M6.5 9.5h1', 'M8.8 9.5h1', 'M6.5 12.5h1', 'M8.8 12.5h1'],
  health: ['M7.5 3.5h5v4h4v5h-4v4h-5v-4h-4v-5h4z'],
  rocket: [
    'M11.5 3.2c2.6-.6 4.7-.6 5.3 0 .6.6.6 2.7 0 5.3L11 14.3 5.7 9z',
    'M5.7 9L3 9.5l2.2-3.3 3.3-.6',
    'M11 14.3l-.5 2.7 3.3-2.2.6-3.3',
    'M13.2 7.8a1 1 0 1 0 0-2 1 1 0 0 0 0 2z',
  ],
  briefcase: ['M3 6.5h14v10H3z', 'M7.5 6.5V4.5h5v2', 'M3 10.5h14'],
  eye: ['M2.5 10s2.8-5 7.5-5 7.5 5 7.5 5-2.8 5-7.5 5-7.5-5-7.5-5z', 'M10 12.2a2.2 2.2 0 1 0 0-4.4 2.2 2.2 0 0 0 0 4.4z'],
  scale: ['M10 3v14', 'M5.5 17h9', 'M3.5 6.5h13', 'M5 6.5L2.8 11a2.3 2.3 0 0 0 4.4 0z', 'M15 6.5L12.8 11a2.3 2.3 0 0 0 4.4 0z'],
  inbox: ['M3 11.5l2-7h10l2 7v5H3z', 'M3 11.5h4l1 2h4l1-2h4'],
  target: ['M10 17a7 7 0 1 0 0-14 7 7 0 0 0 0 14z', 'M10 13.5a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7z', 'M10 10.5a.5.5 0 1 0 0-1 .5.5 0 0 0 0 1z'],
  code: ['M7 6l-4 4 4 4', 'M13 6l4 4-4 4', 'M11.2 4.5l-2.4 11'],
  sun: [
    'M10 13.2a3.2 3.2 0 1 0 0-6.4 3.2 3.2 0 0 0 0 6.4z',
    'M10 2.5v1.6', 'M10 15.9v1.6', 'M2.5 10h1.6', 'M15.9 10h1.6',
    'M4.7 4.7l1.1 1.1', 'M14.2 14.2l1.1 1.1', 'M4.7 15.3l1.1-1.1', 'M14.2 5.8l1.1-1.1',
  ],
  moon: ['M16 12.3A6.5 6.5 0 0 1 7.7 4a6.5 6.5 0 1 0 8.3 8.3z'],
  menu: ['M3.5 6h13', 'M3.5 10h13', 'M3.5 14h13'],
  close: ['M5 5l10 10', 'M15 5L5 15'],
  chevron: ['M5 8l5 5 5-5'],
  key: ['M7 12.5a3.5 3.5 0 1 1 3.3-4.7L17 8.5v2.5h-2v2h-2.2l-1.2-1.2', 'M6.3 9.7h.01'],
  sparkle: ['M10 3l1.6 4.4L16 9l-4.4 1.6L10 15l-1.6-4.4L4 9l4.4-1.6z'],
};

@Component({
  selector: 'app-mk-icon',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true', style: 'display:inline-flex' },
  template: `
    <svg
      [attr.width]="size()"
      [attr.height]="size()"
      viewBox="0 0 20 20"
      fill="none"
      stroke="currentColor"
      [attr.stroke-width]="stroke()"
      stroke-linecap="round"
      stroke-linejoin="round"
    >
      @for (d of paths(); track $index) {
        <path [attr.d]="d" />
      }
    </svg>
  `,
})
export class MkIconComponent {
  readonly name = input.required<string>();
  readonly size = input(20);
  readonly stroke = input(1.6);
  readonly paths = computed(() => PATHS[this.name()] ?? []);
}
