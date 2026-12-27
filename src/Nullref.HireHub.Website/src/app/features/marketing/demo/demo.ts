import { Component } from '@angular/core';
import { DemoPickerComponent } from '../../../shared/demo-picker/demo-picker';

/**
 * '/demo' -- the pick-and-click live demo (MARKETING-PLAN.md section 4, NEW-FEATURES-PLAN.md
 * Chunk 47). Staff persona cards sign the visitor straight in; the candidate group shows the
 * sample magic links. Each group only renders when the server's DemoSite flags are on.
 */
@Component({
  selector: 'app-demo',
  standalone: true,
  imports: [DemoPickerComponent],
  templateUrl: './demo.html',
  styleUrl: './demo.scss',
})
export class DemoComponent {}
