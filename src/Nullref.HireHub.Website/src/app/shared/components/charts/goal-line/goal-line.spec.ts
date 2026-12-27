import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { GoalLine, horizontalGoalLine, verticalGoalLine } from '../goal-line-model';
import { GoalLineComponent } from './goal-line';

@Component({
  standalone: true,
  imports: [GoalLineComponent],
  template: `<svg><g appGoalLine [goal]="goal" [compact]="compact" testId="my-goal" /></svg>`,
})
class HostComponent {
  goal: GoalLine | null = null;
  compact = false;
}

describe('GoalLineComponent', () => {
  function create(goal: GoalLine | null, compact = false) {
    TestBed.configureTestingModule({ imports: [HostComponent] });
    const fixture = TestBed.createComponent(HostComponent);
    fixture.componentInstance.goal = goal;
    fixture.componentInstance.compact = compact;
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }
  const horizontal = () => horizontalGoalLine({ value: 5, label: 'Target 5 d', toY: () => 100, left: 40, right: 700, top: 12, bottom: 272 });

  it('draws a dashed line and its words inside the chart', () => {
    const el = create(horizontal());
    const line = el.querySelector('[data-testid="my-goal"]')!;
    expect(line.namespaceURI).toBe('http://www.w3.org/2000/svg');
    expect(line.getAttribute('y1')).toBe('100');
    expect(line.getAttribute('x2')).toBe('700');
    expect(line.classList.contains('goal-line')).toBe(true);
    expect(el.querySelector('[data-testid="my-goal-label"]')?.textContent?.trim()).toBe('Target 5 d');
  });

  it('draws nothing for a null goal', () => {
    const el = create(null);
    expect(el.querySelector('line')).toBeNull();
    expect(el.querySelector('text')).toBeNull();
  });

  it('leaves the words out when the chart prints them itself', () => {
    const g = verticalGoalLine({ value: 4, label: 'target 4', toX: () => 90, left: 40, right: 700, top: 10, bottom: 22, showLabel: false });
    const el = create(g, true);
    expect(el.querySelector('[data-testid="my-goal"]')?.classList.contains('goal-line--compact')).toBe(true);
    expect(el.querySelector('text')).toBeNull();
  });
});
