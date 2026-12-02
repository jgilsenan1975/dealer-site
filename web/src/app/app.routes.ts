import { Routes } from '@angular/router';
import { StockList } from './stock-list';
import { VehicleDetail } from './vehicle-detail';

export const routes: Routes = [
  { path: '', component: StockList, title: 'Used cars for sale' },
  { path: 'cars/:id', component: VehicleDetail },
  { path: '**', redirectTo: '' },
];
