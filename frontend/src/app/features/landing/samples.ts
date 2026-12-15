import { StoryCardData } from '../../shared/ui/story-card/story-card';

/**
 * Piezas de MUESTRA para la landing: ilustran el tono y el formato, se muestran marcadas como
 * «Muestra» y nunca forman parte de una edición. Hechos comprobados el 2026-12-15 contra la fuente indicada.
 */
export const SAMPLE_STORIES: readonly StoryCardData[] = [
  {
    categoryName: 'Geografía y culturas',
    accentToken: 'cat-geografia-culturas',
    headline: 'La isla que cambia de país cada seis meses',
    deck: 'En el Bidasoa, entre Irún y Hendaya, se firmó la Paz de los Pirineos en 1659. Desde finales del siglo XIX, España la administra del 1 de febrero al 31 de julio y Francia, el resto del año.',
    minutes: 3,
    source: 'Wikipedia, «Isla de los Faisanes»',
    sourceUrl: 'https://es.wikipedia.org/wiki/Isla_de_los_Faisanes',
  },
  {
    categoryName: 'Ciencia y descubrimientos',
    accentToken: 'cat-ciencia',
    headline: 'Hace veinte años, Plutón dejó de ser un planeta',
    deck: 'El 24 de agosto de 2006, la Unión Astronómica Internacional aprobó en Praga una definición de planeta con tres condiciones. Plutón no cumple la tercera: no ha despejado su órbita.',
    minutes: 2,
    source: 'Wikipedia, «Definición de planeta»',
    sourceUrl: 'https://es.wikipedia.org/wiki/Definici%C3%B3n_de_planeta',
  },
  {
    categoryName: 'Curiosidades y conocimientos generales',
    accentToken: 'cat-curiosidades',
    headline: '¿Por qué el cielo es azul?',
    deck: 'El aire dispersa la luz de onda corta, azul y violeta, mucho más que la roja: la dispersión crece con la inversa de la cuarta potencia de la longitud de onda. Mires donde mires, el cielo te devuelve esa luz.',
    minutes: 2,
    source: 'Wikipedia, «Dispersión de Rayleigh»',
    sourceUrl: 'https://es.wikipedia.org/wiki/Dispersi%C3%B3n_de_Rayleigh',
  },
];
