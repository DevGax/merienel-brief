import { TestBed } from '@angular/core/testing';
import { describe, expect, it } from 'vitest';

import { ProseText } from './prose-text';

describe('ProseText', () => {
  it('renders paragraphs with inline emphasis and no stray spaces, never as HTML', async () => {
    const fixture = TestBed.createComponent(ProseText);
    fixture.componentRef.setInput(
      'markdown',
      'Es **grande** y *antiguo*.\n\n<img src=x onerror=alert(1)>',
    );
    await fixture.whenStable();
    const host = fixture.nativeElement as HTMLElement;
    const paragraphs = host.querySelectorAll('p');

    expect(paragraphs).toHaveLength(2);
    expect(paragraphs[0].textContent).toBe('Es grande y antiguo.');
    expect(paragraphs[0].querySelector('strong')?.textContent).toBe('grande');
    expect(paragraphs[0].querySelector('em')?.textContent).toBe('antiguo');
    expect(host.querySelector('img')).toBeNull();
    expect(paragraphs[1].textContent).toBe('<img src=x onerror=alert(1)>');
  });
});
