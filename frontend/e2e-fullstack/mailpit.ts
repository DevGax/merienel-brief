import { APIRequestContext, expect } from '@playwright/test';

const MAILPIT = process.env['MAILPIT_URL'] ?? 'http://localhost:8025';

interface MailpitSummary {
  ID: string;
  Subject: string;
}

/** Espera el correo más reciente para `to` cuyo asunto contenga `subject` y devuelve su texto. */
export async function waitForEmail(
  request: APIRequestContext,
  to: string,
  subject: string,
): Promise<string> {
  let id: string | undefined;
  await expect
    .poll(
      async () => {
        const response = await request.get(`${MAILPIT}/api/v1/search`, {
          params: { query: `to:"${to}"` },
        });
        const { messages } = (await response.json()) as { messages: MailpitSummary[] };
        id = messages.find((m) => m.Subject.includes(subject))?.ID;
        return id;
      },
      { timeout: 20_000, message: `correo «${subject}» para ${to}` },
    )
    .toBeTruthy();
  const message = await request.get(`${MAILPIT}/api/v1/message/${id}`);
  return ((await message.json()) as { Text: string }).Text;
}

export function linkFrom(text: string, path: string): string {
  const match = new RegExp(`https?://[^\\s]+${path}\\?u=[^\\s&]+&t=[A-Za-z0-9_-]+`).exec(text);
  expect(match, `enlace ${path} en el correo`).not.toBeNull();
  return match![0];
}
