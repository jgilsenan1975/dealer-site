import { Pipe, PipeTransform } from '@angular/core';

const gbp = new Intl.NumberFormat('en-GB', { style: 'currency', currency: 'GBP', maximumFractionDigits: 0 });
const num = new Intl.NumberFormat('en-GB');

@Pipe({ name: 'gbp' })
export class GbpPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return value == null ? 'Call for price' : gbp.format(value);
  }
}

@Pipe({ name: 'miles' })
export class MilesPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return value == null ? '' : `${num.format(value)} miles`;
  }
}
