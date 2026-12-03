import { Routes } from '@angular/router';
import { StockList } from './stock-list';
import { VehicleDetail } from './vehicle-detail';

export const routes: Routes = [
  { path: '', component: StockList, title: 'Used cars for sale' },
  { path: 'cars/:id', component: VehicleDetail },
  // Loaded only when visited, so the admin page adds nothing to the public site's download.
  { path: 'admin', loadComponent: () => import('./admin').then(m => m.Admin), title: 'Stock admin' },
  { path: '**', redirectTo: '' },
];
