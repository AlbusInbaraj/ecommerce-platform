/** Mirrors Catalog's CategoryNodeResponse (generated from OpenAPI from P7 on). */
export interface CategoryNode {
  id: string;
  name: string;
  slug: string;
  children: CategoryNode[];
}
