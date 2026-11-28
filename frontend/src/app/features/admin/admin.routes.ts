import { Routes } from '@angular/router';
import { AdminShell } from './layout/admin-shell';

/** Lazy-loaded admin area. P1 adds canMatch: [staffGuard] in app.routes.ts, so customers never download it. */
export const ADMIN_ROUTES: Routes = [
  {
    path: '',
    component: AdminShell,
    children: [
      { path: '', title: 'Dashboard | Store admin', loadComponent: () => import('./dashboard/dashboard-page').then((m) => m.DashboardPage) },
    ],
  },
];
