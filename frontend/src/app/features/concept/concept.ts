import { ChangeDetectionStrategy, Component } from '@angular/core';

import { SectorDial } from '../../shared/ui/sector-dial/sector-dial';

@Component({
  selector: 'mb-concept',
  imports: [SectorDial],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './concept.html',
  styleUrls: ['../../shared/ui/prose.css', './concept.css'],
})
export class Concept {}
