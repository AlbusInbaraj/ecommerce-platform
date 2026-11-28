import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatToolbarModule } from '@angular/material/toolbar';
import { CatalogApi } from '../../../core/api/catalog-api';

/** Customer-facing layout: header with category navigation, content, footer. */
@Component({
  selector: 'app-storefront-shell',
  imports: [RouterOutlet, RouterLink, MatToolbarModule, MatButtonModule, MatIconModule, MatMenuModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './storefront-shell.html',
  styleUrl: './storefront-shell.scss',
})
export class StorefrontShell {
  protected readonly categories = inject(CatalogApi).categoryTree();
  protected readonly year = new Date().getFullYear();
}
