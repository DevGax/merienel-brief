import { ChangeDetectionStrategy, Component } from '@angular/core';

@Component({
  selector: 'mb-terms',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './terms.html',
  styleUrl: '../../shared/ui/prose.css',
})
export class Terms {}
