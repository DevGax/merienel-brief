import { ThemePreference } from '../theme/theme.service';

export interface Profile {
  id: string;
  email: string;
  displayName: string | null;
  timeZone: string;
  pendingTimeZone: string | null;
  pendingTimeZoneEffectiveAt: string | null;
  timeZoneChangeAvailableAt: string | null;
  roles: string[];
  createdAt: string;
}

export interface Preferences {
  theme: ThemePreference;
  fontScalePercent: number;
  reducedMotion: boolean;
  preferredCategoryIds: string[];
}

export const FONT_SCALE = { min: 90, max: 150, step: 10 } as const;
