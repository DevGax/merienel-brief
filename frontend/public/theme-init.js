// Aplica el tema elegido antes del primer pintado (evita el destello en páginas prerenderizadas).
// Externo y no en línea por la CSP (ADR-018). Debe coincidir con ThemeService (clave 'mb-theme').
try {
  var t = localStorage.getItem('mb-theme');
  if (t === 'light' || t === 'dark') document.documentElement.setAttribute('data-theme', t);
} catch (e) {}
