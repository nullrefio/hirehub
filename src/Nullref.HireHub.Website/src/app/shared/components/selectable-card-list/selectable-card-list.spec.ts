import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { SelectableCardItem, SelectableCardListComponent } from './selectable-card-list';

const items: SelectableCardItem[] = [
  { key: 'admin', title: 'Admin', badge: 'Built in', locked: true },
  { key: 'a', title: 'Alpha', description: 'First one', detail: [{ label: 'One' }, { label: 'Two', emphasis: true }] },
  { key: 'b', title: 'Beta' },
];

@Component({
  standalone: true,
  imports: [SelectableCardListComponent],
  template: `<app-selectable-card-list [items]="items" [mode]="mode()" [detailMode]="detailMode()" label="Things" [(selected)]="selected" />`,
})
class HostComponent {
  items = items;
  mode = signal<'checkbox' | 'radio'>('checkbox');
  detailMode = signal<'always' | 'expandable'>('always');
  selected = signal<readonly string[]>(['a']);
}

describe('SelectableCardListComponent', () => {
  function create() {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const inputs = () => Array.from(el.querySelectorAll<HTMLInputElement>('input'));
    return { fixture, host: fixture.componentInstance, el, inputs };
  }

  it('ticks the selected items and shows a locked item ticked and disabled', () => {
    const { inputs } = create();
    expect(inputs().map((i) => i.checked)).toEqual([true, true, false]);
    expect(inputs()[0].disabled).toBe(true);
    expect(inputs()[1].disabled).toBe(false);
  });

  it('adds and removes keys in checkbox mode, never touching a locked item', () => {
    const { fixture, host, inputs } = create();
    inputs()[2].click();
    fixture.detectChanges();
    expect(host.selected()).toEqual(['a', 'b']);
    inputs()[1].click();
    fixture.detectChanges();
    expect(host.selected()).toEqual(['b']);
    inputs()[0].click();
    expect(host.selected()).toEqual(['b']);
  });

  it('keeps one key in radio mode', () => {
    const { fixture, host, inputs, el } = create();
    host.mode.set('radio');
    fixture.detectChanges();
    expect(el.querySelector('[role="radiogroup"]')).not.toBeNull();
    inputs()[2].click();
    fixture.detectChanges();
    expect(host.selected()).toEqual(['b']);
    expect(inputs()[1].checked).toBe(false);
  });

  it('shows the chips, either always or behind a disclosure', () => {
    const { fixture, host, el } = create();
    expect(el.querySelectorAll('.sel-chips__chip').length).toBe(2);
    expect(el.querySelector('details')).toBeNull();
    host.detailMode.set('expandable');
    fixture.detectChanges();
    expect(el.querySelector('details summary')?.textContent).toContain('Show details (2)');
    expect(el.querySelector('.is-emphasis')?.textContent).toContain('Two');
  });
});
