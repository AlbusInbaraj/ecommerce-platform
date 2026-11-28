import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { CatalogApi } from '../../../core/api/catalog-api';
import { EmptyState } from '../../../shared/ui/empty-state/empty-state';

/** Home page. In P0 it proves the walking skeleton: browser → gateway → Catalog → PostgreSQL. */
@Component({
  selector: 'app-home-page',
  imports: [MatCardModule, MatProgressBarModule, EmptyState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Shop by category</h1>

    @if (categories.isLoading()) {
      <mat-progress-bar mode="indeterminate" aria-label="Loading categories" />
    } @else if (categories.error()) {
      <app-empty-state icon="cloud_off" title="Categories could not be loaded" message="Please try again in a moment." />
    } @else if (categories.value().length === 0) {
      <app-empty-state title="No categories yet" />
    } @else {
      <ul class="grid">
        @for (category of categories.value(); track category.id) {
          <li>
            <mat-card appearance="outlined">
              <mat-card-header><mat-card-title>{{ category.name }}</mat-card-title></mat-card-header>
              <mat-card-content>
                <p>{{ category.children.length }} subcategories</p>
                <p class="children">{{ childNames(category.children) }}</p>
              </mat-card-content>
            </mat-card>
          </li>
        }
      </ul>
    }
  `,
  styles: `
    h1 { font: var(--mat-sys-headline-medium); margin: 0 0 24px; }
    .grid { list-style: none; padding: 0; margin: 0; display: grid; gap: 16px; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); }
    .children { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class HomePage {
  protected readonly categories = inject(CatalogApi).categoryTree();

  protected childNames(children: { name: string }[]): string {
    return children.map((c) => c.name).join(' · ');
  }
}
