import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatToolbarModule } from '@angular/material/toolbar';

/** Back-office layout. Navigation entries become role-filtered in P1 (staffGuard + roles). */
@Component({
  selector: 'app-admin-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MatSidenavModule, MatListModule, MatToolbarModule, MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-toolbar class="bar">
      <mat-icon aria-hidden="true">admin_panel_settings</mat-icon>
      <span>Store admin</span>
      <span class="spacer"></span>
      <a class="back" routerLink="/">Back to store</a>
    </mat-toolbar>
    <mat-sidenav-container class="container">
      <mat-sidenav mode="side" opened>
        <mat-nav-list aria-label="Admin sections">
          <a mat-list-item routerLink="/admin" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }">Dashboard</a>
        </mat-nav-list>
      </mat-sidenav>
      <mat-sidenav-content class="content"><router-outlet /></mat-sidenav-content>
    </mat-sidenav-container>
  `,
  styles: `
    :host { display: flex; flex-direction: column; height: 100%; }
    .bar { gap: 8px; background: var(--mat-sys-surface-container-high); }
    .spacer { flex: 1; }
    .back { color: inherit; font: var(--mat-sys-label-large); }
    .container { flex: 1; }
    mat-sidenav { width: 220px; }
    .content { padding: 24px; }
    .active { background: var(--mat-sys-secondary-container); }
  `,
})
export class AdminShell {}
