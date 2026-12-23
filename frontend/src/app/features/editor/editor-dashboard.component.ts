import { CommonModule, DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ClipItemDto, ClipStatus } from '../../core/models/clip.models';
import { StreamClipApiService } from '../../core/services/stream-clip-api.service';
import { StreamHubService } from '../../core/services/stream-hub.service';

@Component({
  selector: 'app-editor-dashboard',
  standalone: true,
  imports: [CommonModule, FormsModule, DatePipe],
  template: `
    <div class="card">
      <div class="row" style="justify-content: space-between; margin-bottom: 12px">
        <div>
          <h3 style="margin: 0">Editor Clip Queue</h3>
          <span class="muted">Preview 60s highlights, download raw clips, and upload edited 9:16 reels.</span>
        </div>
        <div class="row">
          <select class="select" style="width: auto" [(ngModel)]="filterStatus" (change)="loadClips()">
            <option value="">All Statuses</option>
            <option value="New">New</option>
            <option value="Editing">Editing</option>
            <option value="PendingReview">PendingReview</option>
            <option value="ChangesRequested">ChangesRequested</option>
            <option value="Approved">Approved</option>
          </select>
          <button class="btn" (click)="loadClips()">Refresh</button>
        </div>
      </div>

      @for (clip of clips(); track clip.id) {
        <div class="card" style="background: var(--bg)">
          <div class="row" style="justify-content: space-between; margin-bottom: 10px">
            <div>
              <strong>{{ clip.title }}</strong>
              <div class="muted">
                {{ clip.channelName }} ({{ clip.platform }}) · Trigger: {{ clip.source }} ·
                {{ (clip.fileSizeBytes / (1024 * 1024)) | number: '1.1-1' }} MB ·
                {{ clip.createdAt | date: 'short' }}
              </div>
            </div>
            <span class="badge">{{ clip.status }}</span>
          </div>

          <div class="grid-2">
            <div>
              @if (clip.hasRawClip) {
                <video
                  class="clip-player"
                  controls
                  [src]="api.mediaUrl(clip.id, 'raw')"
                ></video>
                <div class="row" style="margin-top: 8px">
                  <a
                    class="btn"
                    [href]="api.mediaUrl(clip.id, 'raw')"
                    target="_blank"
                    download
                  >
                    Download Raw Clip
                  </a>
                  <button
                    class="btn btn-primary"
                    (click)="markEditing(clip.id)"
                    [disabled]="clip.status === 'Editing'"
                  >
                    Start Editing
                  </button>
                </div>
              } @else {
                <p class="muted">
                  Timestamp marker only (Offset: {{ clip.offsetSeconds }}s). Waiting for raw clip upload.
                </p>
              }
            </div>

            <div>
              <div style="font-weight: 600; margin-bottom: 6px">Upload Finished 9:16 Edit</div>
              <input
                type="file"
                accept=".mp4,.mov,.mkv,.webm"
                (change)="onEditedFileSelected(clip.id, $event)"
              />
              <div class="row" style="margin-top: 10px">
                <button
                  class="btn btn-success"
                  (click)="uploadEdited(clip.id)"
                  [disabled]="!selectedFiles[clip.id] || uploadingId() === clip.id"
                >
                  {{ uploadingId() === clip.id ? 'Uploading...' : 'Submit for Review' }}
                </button>
              </div>

              @if (clip.comments.length > 0) {
                <div style="margin-top: 12px">
                  <div class="muted">Streamer Feedback:</div>
                  @for (c of clip.comments; track c.id) {
                    <div class="muted" style="margin-top: 4px">
                      [{{ c.videoTimestampSeconds }}s] {{ c.body }}
                    </div>
                  }
                </div>
              }
            </div>
          </div>
        </div>
      } @empty {
        <p class="muted">No clips in the queue.</p>
      }
    </div>
  `,
})
export class EditorDashboardComponent implements OnInit {
  readonly api = inject(StreamClipApiService);
  private readonly hub = inject(StreamHubService);
  private readonly destroyRef = inject(DestroyRef);

  readonly clips = signal<ClipItemDto[]>([]);
  readonly uploadingId = signal<string | null>(null);
  filterStatus: ClipStatus | '' = '';
  selectedFiles: Record<string, File | undefined> = {};

  ngOnInit(): void {
    this.loadClips();

    this.hub.clipsChanged$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.loadClips());
  }

  loadClips(): void {
    const status = this.filterStatus || undefined;
    this.api.getClips(status).subscribe((clips) => this.clips.set(clips));
  }

  markEditing(clipId: string): void {
    this.api.updateStatus(clipId, 'Editing').subscribe(() => this.loadClips());
  }

  onEditedFileSelected(clipId: string, event: Event): void {
    const input = event.target as HTMLInputElement;
    this.selectedFiles[clipId] = input.files?.[0];
  }

  uploadEdited(clipId: string): void {
    const file = this.selectedFiles[clipId];
    if (!file) {
      return;
    }
    this.uploadingId.set(clipId);
    this.api.uploadEditedClip(clipId, file).subscribe({
      next: () => {
        this.uploadingId.set(null);
        delete this.selectedFiles[clipId];
        this.loadClips();
      },
      error: () => this.uploadingId.set(null),
    });
  }
}
