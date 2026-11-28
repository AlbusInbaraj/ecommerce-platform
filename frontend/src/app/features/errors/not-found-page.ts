import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';

@Component({
  selector: 'app-not-found-page',
  imports: [RouterLink, MatButtonModule, EmptyState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-empty-state icon="search_off" title="Page not found" message="The page you are looking for does not exist." />
    <p class="actions"><a mat-flat-button routerLink="/">Go to the store</a></p>
  `,
  styles: `.actions { text-align: center; }`,
})
export class NotFoundPage {}
