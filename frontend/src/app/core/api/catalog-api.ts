import { httpResource } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { AppConfigService } from '../config/app-config';
import { CategoryNode } from './models/category';

/** Client for the Catalog service. Only core/api talks HTTP (enforced by ESLint). */
@Injectable({ providedIn: 'root' })
export class CatalogApi {
  private readonly config = inject(AppConfigService);

  private url(path: string): string {
    return `${this.config.config().apiBaseUrl}${path}`;
  }

  /** Active category tree, as a signal-based resource. Must be called in an injection context. */
  categoryTree() {
    return httpResource<CategoryNode[]>(() => this.url('/categories'), { defaultValue: [] });
  }
}
