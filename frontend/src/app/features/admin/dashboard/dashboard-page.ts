import { ChangeDetectionStrategy, Component } from '@angular/core';
import { EmptyState } from '../../../shared/ui/empty-state/empty-state';

@Component({
  selector: 'app-dashboard-page',
  imports: [EmptyState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Dashboard</h1>
    <app-empty-state icon="insights" title="KPIs arrive in P6" message="Catalog management arrives in P2." />
  `,
  styles: `h1 { font: var(--mat-sys-headline-medium); margin: 0 0 16px; }`,
})
export class DashboardPage {}
