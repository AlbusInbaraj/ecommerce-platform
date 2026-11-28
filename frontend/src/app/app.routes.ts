import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: 'admin', loadChildren: () => import('./features/admin/admin.routes').then((m) => m.ADMIN_ROUTES) },
  { path: '', loadChildren: () => import('./features/storefront/storefront.routes').then((m) => m.STOREFRONT_ROUTES) },
  { path: '**', title: 'Not found | Store', loadComponent: () => import('./features/errors/not-found-page').then((m) => m.NotFoundPage) },
];
