/** Categoría editorial tal como la expone `GET /api/v1/categories`. */
export interface Category {
  id: string;
  slug: string;
  name: string;
  description: string;
  sortOrder: number;
  accentToken: string;
}
