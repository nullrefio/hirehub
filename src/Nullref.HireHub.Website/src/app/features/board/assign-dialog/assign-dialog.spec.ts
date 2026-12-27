import { TestBed } from '@angular/core/testing';
import { AssignDialogComponent } from './assign-dialog';

describe('AssignDialogComponent', () => {
  function make(current: string | null) {
    TestBed.configureTestingModule({ imports: [AssignDialogComponent] });
    const fixture = TestBed.createComponent(AssignDialogComponent);
    fixture.componentRef.setInput('candidateName', 'Alice');
    fixture.componentRef.setInput('options', [{ id: 'u1', name: 'Uma' }, { id: 'u2', name: 'Ben' }]);
    fixture.componentRef.setInput('currentUserId', current);
    fixture.detectChanges();
    return fixture;
  }

  it('starts on the current assignee and confirms the chosen one', () => {
    const fixture = make('u1');
    const out: (string | null)[] = [];
    fixture.componentInstance.confirmed.subscribe((v) => out.push(v));
    expect(fixture.componentInstance.selected()).toBe('u1');
    fixture.componentInstance.selected.set('u2');
    fixture.componentInstance.submit();
    expect(out).toEqual(['u2']);
  });

  it('confirms null for Unassigned and blocks a double submit while saving', () => {
    const fixture = make(null);
    const out: (string | null)[] = [];
    fixture.componentInstance.confirmed.subscribe((v) => out.push(v));
    fixture.componentInstance.submit();
    fixture.componentRef.setInput('saving', true);
    fixture.componentInstance.submit();
    expect(out).toEqual([null]);
  });
});
