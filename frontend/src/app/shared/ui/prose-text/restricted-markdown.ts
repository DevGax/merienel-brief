/**
 * Markdown restringido de los artículos: párrafos separados por línea en blanco, **negrita** y
 * *cursiva*. Nada más. Se convierte en segmentos de texto que la plantilla pinta con interpolación
 * (escapada por Angular): nunca se inyecta HTML.
 */
export interface Segment {
  text: string;
  strong: boolean;
  em: boolean;
}

export function paragraphs(markdown: string): string[] {
  return markdown
    .replace(/\r\n?/g, '\n')
    .split(/\n\s*\n/)
    .map((p) => p.replace(/\s*\n\s*/g, ' ').trim())
    .filter((p) => p.length > 0);
}

export function inlineSegments(paragraph: string): Segment[] {
  const segments: Segment[] = [];
  const pattern = /\*\*([^*]+)\*\*|\*([^*]+)\*/g;
  let last = 0;
  for (const match of paragraph.matchAll(pattern)) {
    const index = match.index ?? 0;
    if (index > last)
      segments.push({ text: paragraph.slice(last, index), strong: false, em: false });
    if (match[1] !== undefined) segments.push({ text: match[1], strong: true, em: false });
    else segments.push({ text: match[2], strong: false, em: true });
    last = index + match[0].length;
  }
  if (last < paragraph.length)
    segments.push({ text: paragraph.slice(last), strong: false, em: false });
  return segments;
}
