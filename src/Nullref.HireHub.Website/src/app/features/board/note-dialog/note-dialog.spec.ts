import { TestBed } from '@angular/core/testing';
import { NoteDialogComponent } from './note-dialog';

describe('NoteDialogComponent', () => {
  function make() {
    TestBed.configureTestingModule({ imports: [NoteDialogComponent] });
    const fixture = TestBed.createComponent(NoteDialogComponent);
    fixture.componentRef.setInput('candidateName', 'Alice');
    fixture.detectChanges();
    return fixture;
  }

  it('rejects an empty note and confirms a trimmed one', () => {
    const fixture = make();
    const out: string[] = [];
    fixture.componentInstance.confirmed.subscribe((v) => out.push(v));
    fixture.componentInstance.body.set('   ');
    fixture.componentInstance.submit();
    expect(out).toEqual([]);
    expect(fixture.componentInstance.error()).toBe('Write a note first.');
    fixture.componentInstance.body.set('  Called back  ');
    fixture.componentInstance.submit();
    expect(out).toEqual(['Called back']);
  });
});
