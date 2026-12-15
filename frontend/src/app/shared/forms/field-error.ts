import { AbstractControl, ValidationErrors } from '@angular/forms';

/** Texto del primer error de un control, en español. `server` lo pone la respuesta de la API. */
export function fieldError(control: AbstractControl | null, show: boolean): string | null {
  if (!control || !show || control.valid) return null;
  return describe(control.errors);
}

function describe(errors: ValidationErrors | null): string | null {
  if (!errors) return null;
  if (errors['server']) return errors['server'] as string;
  if (errors['required']) return 'Este campo es obligatorio.';
  if (errors['email']) return 'Escribe una dirección de correo válida.';
  if (errors['minlength']) {
    return `Usa al menos ${(errors['minlength'] as { requiredLength: number }).requiredLength} caracteres.`;
  }
  if (errors['maxlength']) {
    return `Usa como máximo ${(errors['maxlength'] as { requiredLength: number }).requiredLength} caracteres.`;
  }
  return 'Revisa este campo.';
}

/** Lleva los errores por campo de un ValidationProblemDetails a los controles del formulario. */
export function applyServerErrors(
  controls: Record<string, AbstractControl>,
  errors: Record<string, string[]> | undefined,
): boolean {
  let applied = false;
  for (const [field, messages] of Object.entries(errors ?? {})) {
    const control = controls[field];
    if (control && messages.length > 0) {
      control.setErrors({ server: messages.join(' ') });
      control.markAsTouched();
      applied = true;
    }
  }
  return applied;
}
