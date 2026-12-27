import { ComponentFixture, TestBed } from '@angular/core/testing';
import { LicenceKindConstants } from '../../../api/models/licence-kind-constants';
import { LicenceStatusConstants } from '../../../api/models/licence-status-constants';
import { UsMapLayout, buildCountMap, buildLicenceMap } from './us-state-map-model';
import { UsStateMapComponent } from './us-state-map';

const licences = (): UsMapLayout =>
  buildLicenceMap([
    { state: 'OR', kind: LicenceKindConstants.Single, status: LicenceStatusConstants.Valid, expiresOn: '2027-01-02' },
    { state: 'TX', kind: LicenceKindConstants.Compact, status: LicenceStatusConstants.Valid, expiresOn: null },
    { state: 'CA', kind: LicenceKindConstants.Single, status: LicenceStatusConstants.Expired, expiresOn: '2026-08-01' },
  ]);

describe('UsStateMapComponent', () => {
  let fixture: ComponentFixture<UsStateMapComponent>;
  let selected: string[];
  const el = () => fixture.nativeElement as HTMLElement;
  const tile = (code: string) => el().querySelector(`[data-state="${code}"]`) as SVGGElement;
  const key = (target: Element, name: string) => {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: name, cancelable: true, bubbles: true }));
    fixture.detectChanges();
  };

  function create(map: UsMapLayout = licences(), label = 'Licensed in') {
    TestBed.configureTestingModule({ imports: [UsStateMapComponent] });
    fixture = TestBed.createComponent(UsStateMapComponent);
    fixture.componentRef.setInput('map', map);
    fixture.componentRef.setInput('mapLabel', label);
    selected = [];
    fixture.componentInstance.stateSelected.subscribe((s) => selected.push(s));
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  it('draws one tile per state, labelled for assistive technology, with the map itself named', () => {
    create();

    expect(el().querySelectorAll('[data-state]').length).toBe(51);
    expect(el().querySelector('svg.usm__svg')?.getAttribute('aria-label')).toBe('Licensed in');
    expect(tile('OR').getAttribute('aria-label')).toBe('Oregon (OR): licensed, single-state licence, valid until 2 Jan 2027');
    expect(tile('NY').getAttribute('aria-label')).toBe('New York (NY): no verified licence on file');
  });

  it('tells licensed, compact, expired and none apart by pattern, mark and text, not colour', () => {
    create();

    expect(tile('OR').getAttribute('data-style')).toBe('solid');
    expect(tile('TX').getAttribute('data-style')).toBe('hatch');
    expect(tile('CA').getAttribute('data-style')).toBe('outline');
    expect(tile('NY').getAttribute('data-style')).toBe('none');
    // the hatch fill refers to a pattern defined inside this instance's svg
    const fill = tile('TX').querySelector('rect')?.getAttribute('fill') ?? '';
    const id = /url\(#(.+)\)/.exec(fill)?.[1] ?? '';
    expect(id).toContain(fixture.componentInstance.uid);
    expect(el().querySelector(`pattern[id="${id}"]`)).toBeTruthy();
    // letter marks
    expect(tile('OR').querySelector('.usm__mark')?.textContent?.trim()).toBe('L');
    expect(tile('TX').querySelector('.usm__mark')?.textContent?.trim()).toBe('C');
    expect(tile('CA').querySelector('.usm__mark')?.textContent?.trim()).toBe('E');
    expect(tile('NY').querySelector('.usm__mark')).toBeNull();
  });

  it('shows the summary, a legend that names every pattern in words, and a text table of the states that have a licence', () => {
    create();

    expect(el().querySelector('[data-testid="us-map-summary"]')?.textContent).toContain('Can work in 2 states');
    const legend = Array.from(el().querySelectorAll('[data-testid="us-map-legend"] li')).map((li) => li.textContent?.trim());
    expect(legend.length).toBe(5);
    expect(legend[1]).toContain('Compact');
    expect(legend[2]).toContain('Compact privilege');
    expect(legend[3]).toContain('Expired');
    const rows = Array.from(el().querySelectorAll('[data-testid="us-map-table"] tbody tr')).map((r) => r.textContent?.replace(/\s+/g, ' ').trim());
    expect(rows).toEqual([
      'California (CA) licence expired on 1 Aug 2026 (single-state licence), not cleared to work',
      'Oregon (OR) licensed, single-state licence, valid until 2 Jan 2027',
      'Texas (TX) licensed, compact (NLC) licence, no expiry date',
    ]);
    expect(el().querySelector('details')).toBeTruthy();
  });

  it('says so, in words, when there is nothing and offers no table', () => {
    create(buildLicenceMap([]));

    expect(el().querySelector('[data-testid="us-map-empty"]')?.textContent).toContain('Nothing to show');
    expect(el().querySelector('[data-testid="us-map-table"]')).toBeNull();
    expect(el().querySelector('[data-testid="us-map-summary"]')?.textContent).toContain('No verified state licences on file.');
  });

  it('is a single tab stop (roving tabindex) that moves with focus, and arrow keys move focus between tiles', () => {
    create();

    const stops = () => Array.from(el().querySelectorAll('[data-state]')).filter((n) => n.getAttribute('tabindex') === '0');
    expect(stops().length).toBe(1);

    document.body.appendChild(el());
    try {
      tile('OR').focus();
      fixture.detectChanges();
      expect(stops().map((n) => n.getAttribute('data-state'))).toEqual(['OR']);

      key(tile('OR'), 'ArrowRight');
      expect(stops().map((n) => n.getAttribute('data-state'))).toEqual(['NV']);
      expect(document.activeElement).toBe(tile('NV'));

      key(tile('NV'), 'End');
      expect(document.activeElement).toBe(tile('FL'));
      key(tile('FL'), 'Home');
      expect(document.activeElement).toBe(tile('AK'));
    } finally {
      el().remove();
    }
  });

  it('shows the focused state in a visible line under the map', () => {
    create();
    tile('CA').dispatchEvent(new FocusEvent('focus'));
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="us-map-focus"]')?.textContent).toContain('California (CA): licence expired');
  });

  it('is read-only for a licence map: tiles are images, nothing is emitted on click or Enter', () => {
    create();

    expect(tile('OR').getAttribute('role')).toBe('img');
    tile('OR').dispatchEvent(new MouseEvent('click', { bubbles: true }));
    key(tile('OR'), 'Enter');
    expect(selected).toEqual([]);
  });

  describe('as a count map', () => {
    const counts = () => buildCountMap({ OR: 5, WA: 1 }, { unit: ['open opening', 'open openings'], selectable: true });

    it('makes only the states with a count buttons, prints the number, and starts the tab stop on one of them', () => {
      create(counts(), 'Open openings by state');

      expect(tile('OR').getAttribute('role')).toBe('button');
      expect(tile('NY').getAttribute('role')).toBe('img');
      expect(tile('OR').querySelector('.usm__mark')?.textContent?.trim()).toBe('5');
      expect(el().querySelectorAll('[data-state][tabindex="0"]').length).toBe(1);
      expect(tile('WA').getAttribute('tabindex')).toBe('0');
    });

    it('emits the state on click, Enter and Space, but not for a state with nothing', () => {
      create(counts(), 'Open openings by state');

      tile('OR').dispatchEvent(new MouseEvent('click', { bubbles: true }));
      key(tile('WA'), 'Enter');
      key(tile('OR'), ' ');
      tile('NY').dispatchEvent(new MouseEvent('click', { bubbles: true }));
      key(tile('NY'), 'Enter');

      expect(selected).toEqual(['OR', 'WA', 'OR']);
    });
  });

  it('gives two maps on one page different pattern ids', () => {
    create();
    const first = fixture.componentInstance.uid;
    const second = TestBed.createComponent(UsStateMapComponent).componentInstance.uid;
    expect(first).not.toBe(second);
  });
});
