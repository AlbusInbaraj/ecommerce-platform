import { Routes } from '@angular/router';
import { StorefrontShell } from './layout/storefront-shell';

export const STOREFRONT_ROUTES: Routes = [
  {
    path: '',
    component: StorefrontShell,
    children: [
      { path: '', title: 'Store', loadComponent: () => import('./home/home-page').then((m) => m.HomePage) },
      // P2: c/:categorySlug, search, p/:productSlug · P3: cart, wishlist · P4: checkout, orders · P1: account
    ],
  },
];
