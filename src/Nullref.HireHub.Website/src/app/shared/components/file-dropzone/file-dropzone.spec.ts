import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FileDropzoneComponent, formatFileSize } from './file-dropzone';

const makeFile = (name = 'people.csv', size = 2048, type = ''): File =>
  ({ name, size, type }) as unknown as File;

const dropEvent = (files: File[]) =>
  Object.assign(new Event('drop', { bubbles: true, cancelable: true }), { dataTransfer: { files } });

@Component({
  standalone: true,
  imports: [FileDropzoneComponent],
  template: `
    <app-file-dropzone
      [accept]="accept()"
      [disabled]="disabled()"
      [maxSizeBytes]="maxSize()"
      [multiple]="multiple()"
      [hint]="hint()"
      [invalidTypeMessage]="typeMessage()"
      [inputId]="'resume-input'"
      [file]="file()"
      [files]="files()"
      (fileChange)="file.set($event); changes.push($event)"
      (filesChange)="files.set($event)"
      (rejected)="rejections.push($event)"
    />
  `,
})
class HostComponent {
  readonly accept = signal('.csv,text/csv');
  readonly disabled = signal(false);
  readonly maxSize = signal<number | null>(null);
  readonly multiple = signal(false);
  readonly typeMessage = signal<string | null>(null);
  readonly hint = signal<string | null>('.csv files only');
  readonly file = signal<File | null>(null);
  readonly files = signal<File[]>([]);
  readonly changes: (File | null)[] = [];
  readonly rejections: string[] = [];
}

describe('FileDropzoneComponent', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const el = () => fixture.nativeElement as HTMLElement;
  const zone = () => el().querySelector('.dropzone') as HTMLElement;
  const nativeInput = () => el().querySelector('input[type="file"]') as HTMLInputElement;
  const cards = () => Array.from(el().querySelectorAll('[data-testid="dropzone-file"]')) as HTMLElement[];
  const drop = (...files: File[]) => {
    zone().dispatchEvent(dropEvent(files));
    fixture.detectChanges();
  };

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [HostComponent] });
    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('renders a focusable, labelled dropzone plus a hidden native input, no file card yet', () => {
    expect(zone().getAttribute('role')).toBe('button');
    expect(zone().getAttribute('tabindex')).toBe('0');
    expect(zone().getAttribute('aria-label')).toContain('drag and drop');
    expect(zone().textContent).toContain('Drag and drop a file here, or browse');
    expect(zone().textContent).toContain('.csv files only');
    expect(nativeInput().hidden).toBe(true);
    expect(nativeInput().accept).toBe('.csv,text/csv');
    expect(nativeInput().id).toBe('resume-input');
    expect(cards().length).toBe(0);
  });

  it('highlights on dragover and clears on dragleave', () => {
    zone().dispatchEvent(new Event('dragover', { bubbles: true, cancelable: true }));
    fixture.detectChanges();
    expect(zone().classList.contains('dropzone--active')).toBe(true);
    zone().dispatchEvent(new Event('dragleave', { bubbles: true }));
    fixture.detectChanges();
    expect(zone().classList.contains('dropzone--active')).toBe(false);
  });

  it('accepts a dropped file (extension match is case-insensitive), showing name and size', () => {
    drop(makeFile('candidates.CSV', 2048));
    expect(host.file()?.name).toBe('candidates.CSV');
    expect(cards()[0].textContent).toContain('candidates.CSV');
    expect(cards()[0].textContent).toContain('2.0 KB');
    expect(el().querySelector('.dropzone')).toBeNull();
  });

  it('accepts a file by mime type when the extension does not match', () => {
    drop(makeFile('export', 10, 'text/csv'));
    expect(host.file()?.name).toBe('export');
  });

  it('supports wildcard mime tokens', () => {
    host.accept.set('image/*');
    fixture.detectChanges();
    drop(makeFile('a.png', 1, 'image/png'));
    expect(host.file()?.name).toBe('a.png');
  });

  it('accepts anything when accept is empty', () => {
    host.accept.set('');
    fixture.detectChanges();
    drop(makeFile('whatever.bin'));
    expect(host.file()?.name).toBe('whatever.bin');
  });

  it('rejects a wrong type with a message, emits rejected, and stays empty', () => {
    drop(makeFile('cv.pdf'));
    expect(host.file()).toBeNull();
    expect(host.rejections).toEqual(['Only .csv files can be selected.']);
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('Only .csv files can be selected.');
    expect(el().querySelector('.dropzone')).not.toBeNull();
  });

  it('uses a custom type message when provided', () => {
    host.typeMessage.set('Only .csv files can be imported.');
    fixture.detectChanges();
    drop(makeFile('cv.pdf'));
    expect(host.rejections).toEqual(['Only .csv files can be imported.']);
  });

  it('rejects a file over maxSizeBytes', () => {
    host.maxSize.set(1024);
    fixture.detectChanges();
    drop(makeFile('big.csv', 2048));
    expect(host.file()).toBeNull();
    expect(host.rejections).toEqual(['File must be 1.0 KB or smaller.']);
  });

  it('clears a previous error on the next valid drop', () => {
    drop(makeFile('cv.pdf'));
    expect(el().querySelector('[role="alert"]')).not.toBeNull();
    drop(makeFile('ok.csv'));
    expect(el().querySelector('[role="alert"]')).toBeNull();
  });

  it('remove (x) clears the file, the native input value, and brings the dropzone back', () => {
    const picked = makeFile('a.csv');
    // Simulate a real pick through the native input.
    Object.defineProperty(nativeInput(), 'files', { value: [picked], configurable: true });
    nativeInput().dispatchEvent(new Event('change', { bubbles: true }));
    fixture.detectChanges();
    expect(host.file()).toBe(picked);
    const remove = cards()[0].querySelector('button') as HTMLButtonElement;
    expect(remove.getAttribute('aria-label')).toBe('Remove selected file');
    remove.click();
    fixture.detectChanges();
    expect(host.file()).toBeNull();
    expect(host.changes.at(-1)).toBeNull();
    expect(nativeInput().value).toBe('');
    expect(cards().length).toBe(0);
    expect(el().querySelector('.dropzone')).not.toBeNull();
  });

  it('a parent resetting file to null brings the empty dropzone back', () => {
    drop(makeFile());
    expect(cards().length).toBe(1);
    host.file.set(null);
    fixture.detectChanges();
    expect(cards().length).toBe(0);
    expect(el().querySelector('.dropzone')).not.toBeNull();
  });

  it('public clear() empties the selection and the error', () => {
    const dz = fixture.debugElement.children[0].componentInstance as FileDropzoneComponent;
    drop(makeFile());
    dz.clear();
    fixture.detectChanges();
    expect(host.file()).toBeNull();
    expect(cards().length).toBe(0);
    drop(makeFile('x.pdf'));
    dz.clear();
    fixture.detectChanges();
    expect(el().querySelector('[role="alert"]')).toBeNull();
  });

  it('Enter, Space and click on the zone open the native picker', () => {
    const click = vi.spyOn(nativeInput(), 'click').mockImplementation(() => undefined);
    const enter = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
    const space = new KeyboardEvent('keydown', { key: ' ', bubbles: true, cancelable: true });
    zone().dispatchEvent(enter);
    zone().dispatchEvent(space);
    expect(click).toHaveBeenCalledTimes(2);
    expect(space.defaultPrevented).toBe(true); // no page scroll
    zone().click();
    expect(click).toHaveBeenCalledTimes(3);
  });

  describe('disabled', () => {
    beforeEach(() => {
      host.disabled.set(true);
      fixture.detectChanges();
    });

    it('is not focusable, is flagged aria-disabled and ignores clicks and keys', () => {
      const click = vi.spyOn(nativeInput(), 'click').mockImplementation(() => undefined);
      expect(zone().getAttribute('tabindex')).toBe('-1');
      expect(zone().getAttribute('aria-disabled')).toBe('true');
      expect(zone().classList.contains('dropzone--disabled')).toBe(true);
      zone().click();
      zone().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
      expect(click).not.toHaveBeenCalled();
    });

    it('ignores drops and does not highlight on dragover', () => {
      zone().dispatchEvent(new Event('dragover', { bubbles: true, cancelable: true }));
      fixture.detectChanges();
      expect(zone().classList.contains('dropzone--active')).toBe(false);
      drop(makeFile());
      expect(host.file()).toBeNull();
    });

    it('locks the remove button of an already selected file', () => {
      host.disabled.set(false);
      fixture.detectChanges();
      drop(makeFile());
      host.disabled.set(true);
      fixture.detectChanges();
      const remove = cards()[0].querySelector('button') as HTMLButtonElement;
      expect(remove.disabled).toBe(true);
    });
  });

  describe('multiple', () => {
    beforeEach(() => {
      host.multiple.set(true);
      fixture.detectChanges();
    });

    it('keeps the zone visible, lists every valid file and reports rejections', () => {
      expect(nativeInput().multiple).toBe(true);
      drop(makeFile('a.csv'), makeFile('b.pdf'), makeFile('c.csv'));
      expect(host.files().map((f) => f.name)).toEqual(['a.csv', 'c.csv']);
      expect(cards().length).toBe(2);
      expect(el().querySelector('.dropzone')).not.toBeNull();
      expect(host.rejections.length).toBe(1);
    });

    it('removes files one at a time', () => {
      drop(makeFile('a.csv'), makeFile('c.csv'));
      (cards()[0].querySelector('button') as HTMLButtonElement).click();
      fixture.detectChanges();
      expect(host.files().map((f) => f.name)).toEqual(['c.csv']);
    });
  });

  it('formatFileSize', () => {
    expect(formatFileSize(12)).toBe('12 B');
    expect(formatFileSize(1536)).toBe('1.5 KB');
    expect(formatFileSize(3 * 1024 * 1024)).toBe('3.0 MB');
  });
});
