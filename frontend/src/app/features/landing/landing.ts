import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';

import { SectorDial } from '../../shared/ui/sector-dial/sector-dial';
import { StoryCard } from '../../shared/ui/story-card/story-card';
import { Wordmark } from '../../shared/ui/wordmark/wordmark';
import { LandingCategories } from './landing-categories';
import { SAMPLE_STORIES } from './samples';

@Component({
  selector: 'mb-landing',
  imports: [RouterLink, Wordmark, SectorDial, StoryCard, LandingCategories],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './landing.html',
  styleUrl: './landing.css',
})
export class Landing {
  protected readonly lead = SAMPLE_STORIES[0];
  protected readonly side = SAMPLE_STORIES.slice(1);
}
