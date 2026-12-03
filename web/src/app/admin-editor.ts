import { Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { AdminApiService, errorMessage, VehicleInput } from './admin-api.service';
import { Vehicle } from './api.service';

const MAX_PHOTO_SIDE = 1600;
const MAX_PHOTOS = 30;

/** Add or edit one car, including uploading and ordering its photos. */
@Component({
  selector: 'app-admin-editor',
  imports: [FormsModule],
  template: `
    <form class="editor" (ngSubmit)="save()">
      <h2>{{ vehicle() ? 'Edit ' + vehicle()!.title : 'Add a car' }}</h2>

      <div class="grid">
        <label>Make * <input name="make" [(ngModel)]="draft.make" required maxlength="50" placeholder="e.g. Ford" /></label>
        <label>Model * <input name="model" [(ngModel)]="draft.model" required maxlength="50" placeholder="e.g. Focus" /></label>
        <label class="wide">Variant <input name="variant" [(ngModel)]="draft.variant" maxlength="100" placeholder="e.g. 1.0 EcoBoost Titanium" /></label>
        <label>Year <input name="year" type="number" inputmode="numeric" [(ngModel)]="draft.year" min="1900" /></label>
        <label>Price (£) <input name="price" type="number" inputmode="decimal" [(ngModel)]="draft.price" min="0" placeholder="Blank = call for price" /></label>
        <label>Mileage <input name="mileage" type="number" inputmode="numeric" [(ngModel)]="draft.mileage" min="0" /></label>
        <label>Fuel
          <input name="fuel" [(ngModel)]="draft.fuel" maxlength="40" list="fuels" />
          <datalist id="fuels"><option value="Petrol"></option><option value="Diesel"></option><option value="Hybrid"></option><option value="Electric"></option></datalist>
        </label>
        <label>Gearbox
          <input name="transmission" [(ngModel)]="draft.transmission" maxlength="40" list="gearboxes" />
          <datalist id="gearboxes"><option value="Manual"></option><option value="Automatic"></option></datalist>
        </label>
        <label>Colour <input name="colour" [(ngModel)]="draft.colour" maxlength="40" /></label>
        <label>Status
          <select name="status" [(ngModel)]="draft.status">
            <option>Available</option>
            <option>Reserved</option>
            <option>Sold</option>
          </select>
        </label>
        <label class="full">Description <textarea name="description" rows="5" [(ngModel)]="draft.description" maxlength="5000"></textarea></label>
      </div>

      <fieldset class="photos">
        <legend>Photos <span class="hint">The first photo is the main one.</span></legend>
        @if (photos().length) {
          <ul>
            @for (url of photos(); track url; let i = $index; let first = $first; let last = $last) {
              <li [class.main]="first">
                <img [src]="url" alt="" />
                <div class="photo-actions">
                  <button type="button" (click)="movePhoto(i, -1)" [disabled]="first" aria-label="Move earlier">←</button>
                  <button type="button" (click)="movePhoto(i, 1)" [disabled]="last" aria-label="Move later">→</button>
                  <button type="button" class="danger" (click)="removePhoto(i)" aria-label="Remove photo">✕</button>
                </div>
              </li>
            }
          </ul>
        }
        <div class="drop" [class.over]="dragOver()"
             (dragover)="$event.preventDefault(); dragOver.set(true)" (dragleave)="dragOver.set(false)" (drop)="dropped($event)">
          <label class="button secondary">
            {{ uploading() ? 'Uploading ' + uploading() + '…' : 'Add photos' }}
            <input type="file" accept="image/*" multiple hidden (change)="picked($event)" [disabled]="!!uploading()" />
          </label>
          <span class="hint">or drag them here. Large photos are shrunk before upload.</span>
        </div>
      </fieldset>

      @if (error()) { <p class="error" role="alert">{{ error() }}</p> }

      <div class="actions">
        <button type="submit" [disabled]="saving() || !!uploading()">{{ saving() ? 'Saving…' : 'Save' }}</button>
        <button type="button" class="secondary" (click)="cancelled.emit()">Cancel</button>
      </div>
    </form>
  `,
  styles: `
    .editor { background: var(--surface); border: 1px solid var(--border); border-radius: 14px; padding: 1.25rem; margin-bottom: 2rem; }
    h2 { margin: 0 0 1rem; font-size: 1.3rem; }
    .grid { display: grid; gap: .9rem; grid-template-columns: repeat(auto-fill, minmax(180px, 1fr)); }
    .wide { grid-column: span 2; }
    .full { grid-column: 1 / -1; }
    @media (max-width: 480px) { .wide { grid-column: 1 / -1; } }
    label { display: grid; gap: .3rem; font-weight: 600; font-size: .9rem; }
    input, select, textarea { font: inherit; font-weight: 400; padding: .55rem .65rem; border: 1px solid var(--border); border-radius: 8px; background: var(--bg); color: var(--ink); width: 100%; }
    .photos { border: 0; padding: 0; margin: 1.25rem 0 0; }
    legend { font-weight: 600; margin-bottom: .6rem; }
    .hint { color: var(--muted); font-weight: 400; font-size: .85rem; }
    ul { list-style: none; padding: 0; margin: 0 0 .8rem; display: grid; gap: .7rem; grid-template-columns: repeat(auto-fill, minmax(140px, 1fr)); }
    li { position: relative; border-radius: 10px; overflow: hidden; border: 2px solid transparent; background: var(--surface-2); }
    li.main { border-color: var(--accent); }
    li img { display: block; width: 100%; aspect-ratio: 4 / 3; object-fit: cover; }
    .photo-actions { display: flex; justify-content: space-between; padding: .3rem; gap: .3rem; }
    .photo-actions button { flex: 1; padding: .3rem; font-size: .9rem; }
    .drop { display: flex; align-items: center; gap: .8rem; flex-wrap: wrap; padding: .9rem; border: 2px dashed var(--border); border-radius: 10px; }
    .drop.over { border-color: var(--accent); background: var(--accent-soft); }
    .actions { display: flex; gap: .7rem; margin-top: 1.25rem; }
    button, .button { font: inherit; font-weight: 600; padding: .55rem 1.1rem; border-radius: 8px; border: 1px solid var(--accent); background: var(--accent); color: var(--on-accent); cursor: pointer; }
    .secondary { background: transparent; color: var(--accent-ink); }
    .photo-actions button { background: var(--surface); color: var(--ink); border-color: var(--border); }
    .photo-actions .danger { color: var(--danger); }
    button:disabled { opacity: .5; cursor: default; }
    .error { color: var(--danger); margin: 1rem 0 0; }
  `,
})
export class AdminEditor {
  private readonly api = inject(AdminApiService);

  /** The car to edit, or null to add a new one. */
  readonly vehicle = input<Vehicle | null>(null);
  readonly saved = output<Vehicle>();
  readonly cancelled = output<void>();

  protected draft: VehicleInput = blankCar();
  protected readonly photos = signal<string[]>([]);
  protected readonly saving = signal(false);
  protected readonly uploading = signal('');
  protected readonly dragOver = signal(false);
  protected readonly error = signal('');

  constructor() {
    // Fill the form from the chosen car, and start again if a different car is chosen.
    effect(() => {
      const v = this.vehicle();
      untracked(() => {
        if (v) {
          const { id: _id, title: _title, ...rest } = v;
          this.draft = { ...rest };
        } else {
          this.draft = blankCar();
        }
        this.photos.set(v ? [...v.photoUrls] : []);
        this.error.set('');
      });
    });
  }

  protected async save() {
    this.error.set('');
    if (!this.draft.make?.trim() || !this.draft.model?.trim()) {
      this.error.set('Make and model are required.');
      return;
    }
    const car: VehicleInput = { ...this.draft, photoUrls: this.photos(), ...numbers(this.draft) };
    const v = this.vehicle();
    this.saving.set(true);
    try {
      const result = await firstValueFrom(v ? this.api.update(v.id, car) : this.api.create(car));
      this.saved.emit(result);
    } catch (err) {
      this.error.set(errorMessage(err, "Couldn't save the car."));
    } finally {
      this.saving.set(false);
    }
  }

  protected movePhoto(i: number, by: number) {
    this.photos.update(list => {
      const next = [...list];
      [next[i], next[i + by]] = [next[i + by], next[i]];
      return next;
    });
  }

  protected removePhoto(i: number) {
    this.photos.update(list => list.filter((_, n) => n !== i));
  }

  protected picked(event: Event) {
    const inputEl = event.target as HTMLInputElement;
    void this.upload(Array.from(inputEl.files ?? []));
    inputEl.value = '';
  }

  protected dropped(event: DragEvent) {
    event.preventDefault();
    this.dragOver.set(false);
    void this.upload(Array.from(event.dataTransfer?.files ?? []).filter(f => f.type.startsWith('image/')));
  }

  private async upload(files: File[]) {
    if (!files.length || this.uploading()) return;
    this.error.set('');
    const room = MAX_PHOTOS - this.photos().length;
    if (files.length > room) {
      this.error.set(`A car can have up to ${MAX_PHOTOS} photos.`);
      files = files.slice(0, Math.max(0, room));
    }
    for (const [i, file] of files.entries()) {
      this.uploading.set(`${i + 1} of ${files.length}`);
      try {
        const { url } = await firstValueFrom(this.api.uploadPhoto(await shrink(file)));
        this.photos.update(list => [...list, url]);
      } catch (err) {
        this.error.set(`${file.name}: ${errorMessage(err, "couldn't upload this photo.")}`);
        break;
      }
    }
    this.uploading.set('');
  }
}

function blankCar(): VehicleInput {
  return {
    make: '', model: '', variant: '', year: null, price: null, mileage: null,
    fuel: '', transmission: '', colour: '', description: '', photoUrls: [], status: 'Available',
  };
}

/** Number boxes give '' when cleared; the API wants null. */
function numbers(d: VehicleInput): Pick<VehicleInput, 'year' | 'price' | 'mileage'> {
  const n = (v: unknown) => (typeof v === 'number' && Number.isFinite(v) ? v : null);
  return { year: n(d.year), price: n(d.price), mileage: n(d.mileage) };
}

/**
 * Re-draws the photo at no more than 1600px on its longest side as a JPEG. That makes phone photos
 * small enough to upload quickly, and drops hidden details such as the GPS location they were taken at.
 */
async function shrink(file: File): Promise<Blob> {
  let bitmap: ImageBitmap;
  try {
    bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' });
  } catch {
    throw new Error(`${file.name} isn't an image this browser can read.`);
  }
  const scale = Math.min(1, MAX_PHOTO_SIDE / Math.max(bitmap.width, bitmap.height));
  const canvas = document.createElement('canvas');
  canvas.width = Math.round(bitmap.width * scale);
  canvas.height = Math.round(bitmap.height * scale);
  canvas.getContext('2d')!.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
  bitmap.close();
  return new Promise((resolve, reject) =>
    canvas.toBlob(b => (b ? resolve(b) : reject(new Error('Could not process the photo.'))), 'image/jpeg', 0.85),
  );
}
