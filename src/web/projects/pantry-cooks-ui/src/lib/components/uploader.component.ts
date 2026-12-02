import { ChangeDetectionStrategy, Component, ElementRef, input, output, signal, viewChild } from '@angular/core';
import { PcStatusPillComponent } from './status-pill.component';
import { PcProgressComponent } from './progress.component';
import { PcButtonComponent } from './button.component';

export type PcUploadItemStatus = 'queued' | 'uploading' | 'success' | 'error';

export interface PcUploadItem {
  id: string;
  name: string;
  status: PcUploadItemStatus;
  progress?: number;
  errorMessage?: string;
}

@Component({
  selector: 'pc-uploader',
  standalone: true,
  imports: [PcStatusPillComponent, PcProgressComponent, PcButtonComponent],
  template: `<div
      class="dropzone"
      [class.dragging]="isDragging()"
      (dragenter)="onDragEnter($event)"
      (dragover)="onDragOver($event)"
      (dragleave)="onDragLeave($event)"
      (drop)="onDrop($event)"
      ><p class="label">{{ label() }}</p>
      @if (hint()) {
        <p class="hint">{{ hint() }}</p>
      }
      <button pcButton type="button" variant="secondary" size="sm" (click)="browse()">Browse files</button
      ><input
        #fileInput
        type="file"
        class="visually-hidden"
        [attr.accept]="accept()"
        [attr.multiple]="multiple() || null"
        (change)="onFileInputChange($event)" /></div
    ><div class="visually-hidden" role="status" aria-live="polite">{{ liveMessage() }}</div>
    @if (items().length) {
      <ul class="items">
        @for (item of items(); track item.id) {
          <li class="item"
            ><span class="name">{{ item.name }}</span
            ><div class="item-body">
              @switch (item.status) {
                @case ('queued') {
                  <pc-status-pill tone="neutral">Queued</pc-status-pill
                  ><button pcButton type="button" variant="ghost" size="sm" (click)="cancel.emit(item.id)"
                    >Cancel</button
                  >
                }
                @case ('uploading') {
                  <pc-progress [value]="item.progress ?? 0" [label]="item.name" /><button
                    pcButton
                    type="button"
                    variant="ghost"
                    size="sm"
                    (click)="cancel.emit(item.id)"
                    >Cancel</button
                  >
                }
                @case ('success') {
                  <pc-status-pill tone="success">Uploaded</pc-status-pill
                  ><button pcButton type="button" variant="ghost" size="sm" (click)="remove.emit(item.id)"
                    >Remove</button
                  >
                }
                @case ('error') {
                  <pc-status-pill tone="error">{{ errorText(item) }}</pc-status-pill><button
                    pcButton
                    type="button"
                    variant="ghost"
                    size="sm"
                    (click)="retry.emit(item.id)"
                    >Retry</button
                  ><button pcButton type="button" variant="ghost" size="sm" (click)="remove.emit(item.id)"
                    >Remove</button
                  >
                }
              }
            </div></li
          >
        }
      </ul>
    }`,
  styles: [
    `
      :host {
        display: block;
      }
      .dropzone {
        display: flex;
        flex-direction: column;
        align-items: center;
        gap: var(--pc-space-2);
        padding: var(--pc-space-6);
        border: 2px dashed var(--pc-border);
        border-radius: var(--pc-radius-lg);
        background: var(--pc-surface-subtle);
        text-align: center;
        transition:
          border-color var(--pc-duration-fast) var(--pc-ease),
          background var(--pc-duration-fast) var(--pc-ease);
      }
      .dropzone.dragging {
        border-color: var(--pc-primary);
        background: var(--pc-primary-soft);
      }
      .label {
        margin: 0;
        font-weight: 700;
        color: var(--pc-text);
      }
      .hint {
        margin: 0;
        font-size: var(--pc-font-size-xs);
        color: var(--pc-text-muted);
      }
      .visually-hidden {
        position: absolute;
        width: 1px;
        height: 1px;
        padding: 0;
        margin: -1px;
        overflow: hidden;
        clip: rect(0, 0, 0, 0);
        white-space: nowrap;
        border: 0;
      }
      .items {
        list-style: none;
        margin: var(--pc-space-4) 0 0;
        padding: 0;
        display: grid;
        gap: var(--pc-space-2);
      }
      .item {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: var(--pc-space-3);
        padding: var(--pc-space-3);
        border: 1px solid var(--pc-border);
        border-radius: var(--pc-radius-md);
        background: var(--pc-surface);
      }
      .name {
        flex: 0 0 auto;
        max-width: 40%;
        overflow: hidden;
        text-overflow: ellipsis;
        white-space: nowrap;
        font-size: var(--pc-font-size-sm);
        color: var(--pc-text);
      }
      .item-body {
        display: flex;
        align-items: center;
        gap: var(--pc-space-2);
        flex: 1 1 auto;
        justify-content: flex-end;
      }
      .item-body pc-progress {
        flex: 1 1 auto;
        max-width: 14rem;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcUploaderComponent {
  readonly label = input.required<string>();
  readonly hint = input('');
  readonly accept = input('');
  readonly multiple = input(false);
  readonly items = input<PcUploadItem[]>([]);

  readonly filesSelected = output<FileList>();
  readonly retry = output<string>();
  readonly cancel = output<string>();
  readonly remove = output<string>();

  readonly isDragging = signal(false);
  readonly liveMessage = signal('');

  private readonly fileInput = viewChild<ElementRef<HTMLInputElement>>('fileInput');

  browse(): void {
    this.fileInput()?.nativeElement.click();
  }

  onFileInputChange(event: Event): void {
    const target = event.target as HTMLInputElement;
    const files = target.files;
    if (files && files.length > 0) {
      this.filesSelected.emit(files);
      this.liveMessage.set('Files added');
    }
    target.value = '';
  }

  onDragEnter(event: DragEvent): void {
    event.preventDefault();
    this.isDragging.set(true);
    this.liveMessage.set('Drop files to upload');
  }

  onDragOver(event: DragEvent): void {
    event.preventDefault();
    this.isDragging.set(true);
  }

  onDragLeave(event: DragEvent): void {
    this.isDragging.set(false);
    this.liveMessage.set('');
  }

  onDrop(event: DragEvent): void {
    event.preventDefault();
    this.isDragging.set(false);
    const files = event.dataTransfer?.files;
    if (files && files.length > 0) {
      this.filesSelected.emit(files);
      this.liveMessage.set('Files added');
    }
  }

  errorText(item: PcUploadItem): string {
    return item.errorMessage || 'Upload failed';
  }
}
