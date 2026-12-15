import { ChangeDetectionStrategy, Component } from '@angular/core';

@Component({
  selector: 'mb-privacy',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './privacy.html',
  styleUrl: '../../shared/ui/prose.css',
})
export class Privacy {}
