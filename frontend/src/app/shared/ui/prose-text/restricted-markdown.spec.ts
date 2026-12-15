import { describe, expect, it } from 'vitest';

import { inlineSegments, paragraphs } from './restricted-markdown';

describe('restricted markdown', () => {
  it('splits paragraphs on blank lines and joins soft breaks', () => {
    expect(paragraphs('Uno\ncon salto.\n\n  \nDos.\r\n\r\nTres.')).toEqual([
      'Uno con salto.',
      'Dos.',
      'Tres.',
    ]);
  });

  it('recognises bold and italic only', () => {
    expect(inlineSegments('Mide **1642 m** y es *antiguo*.')).toEqual([
      { text: 'Mide ', strong: false, em: false },
      { text: '1642 m', strong: true, em: false },
      { text: ' y es ', strong: false, em: false },
      { text: 'antiguo', strong: false, em: true },
      { text: '.', strong: false, em: false },
    ]);
  });

  it('keeps markup it does not understand as plain text', () => {
    const html = '<script>alert(1)</script> [enlace](https://x.test)';
    expect(inlineSegments(html)).toEqual([{ text: html, strong: false, em: false }]);
  });
});
