import { CommonModule, DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { I18nService } from '../../core/i18n/i18n.service';
import { ClipItemDto, ClipStatus } from '../../core/models/clip.models';
import { StreamClipApiService } from '../../core/services/stream-clip-api.service';
import { StreamHubService } from '../../core/services/stream-hub.service';
import { statusBadgeClass } from '../../core/utils/clip-ui.utils';

@Component({
  selector: 'app-editor-dashboard',
  standalone: true,
  imports: [CommonModule, FormsModule, DatePipe],
  template: `
    <div style="margin-bottom: 18px">
      <div class="row" style="justify-content: space-between">
        <div>
          <h2 style="margin: 0 0 4px; font-size: 22px">{{ i18n.t().editorTitle }}</h2>
          <div class="muted">{{ i18n.t().editorSub }}</div>
        </div>
        <button type="button" class="btn btn-sm" (click)="loadClips()">{{ i18n.t().refresh }}</button>
      </div>
    </div>

    <div class="card">
      <div class="filter-pills" style="margin-bottom: 16px">
        <button
          type="button"
          class="pill"
          [class.active]="filterStatus() === ''"
          (click)="filterStatus.set('')"
        >
          {{ i18n.t().filterAll }} ({{ allClips().length }})
        </button>
        @for (status of filterOptions; track status) {
          <button
            type="button"
            class="pill"
            [class.active]="filterStatus() === status"
            (click)="filterStatus.set(status)"
          >
            {{ i18n.statusLabel(status) }} ({{ countByStatus(status) }})
          </button>
        }
      </div>

      <div class="stack">
        @for (clip of visibleClips(); track clip.id) {
          <div class="card-subtle">
            <div class="row" style="justify-content: space-between; margin-bottom: 12px">
              <div>
                <strong style="font-size: 16px">{{ clip.title }}</strong>
                <div class="muted">
                  {{ clip.channelName }} ({{ clip.platform }}) · {{ i18n.sourceLabel(clip.source) }} ·
                  {{ (clip.fileSizeBytes / (1024 * 1024)) | number: '1.1-1' }} MB ·
                  @if (clip.delaySeconds > 0) {
                    {{ i18n.t().delayBadge.replace('{sec}', clip.delaySeconds.toString()) }} ·
                  }
                  {{ clip.createdAt | date: 'short' }}
                </div>
              </div>
              <span class="badge" [ngClass]="statusBadgeClass(clip.status)">
                {{ i18n.statusLabel(clip.status) }}
              </span>
            </div>

            @if (clip.hasRawClip || clip.aiTitle) {
              <div
                class="card-subtle"
                style="margin-bottom: 12px; border-color: rgba(139, 92, 246, 0.45)"
              >
                <div class="row" style="justify-content: space-between; margin-bottom: 8px">
                  <div class="row" style="gap: 8px">
                    <span class="badge badge-editing">✨ {{ i18n.t().aiSectionTitle }}</span>
                    @if (clip.aiStatus) {
                      <span class="badge">
                        {{ clip.aiStatus === 'Demo' ? i18n.t().aiBadgeDemo : i18n.t().aiBadgeLive }}
                      </span>
                    }
                    @if (clip.aiTrimStartSeconds !== null && clip.aiTrimStartSeconds !== undefined && clip.aiTrimEndSeconds !== null && clip.aiTrimEndSeconds !== undefined) {
                      <span class="badge badge-new">
                        ✂️ {{ i18n.t().aiBestTrim }}: {{ formatTime(clip.aiTrimStartSeconds) }} – {{ formatTime(clip.aiTrimEndSeconds) }}
                      </span>
                    }
                  </div>
                  <div class="row" style="gap: 8px">
                    @if (clip.hasSubtitles) {
                      <a
                        class="btn btn-sm"
                        [href]="api.subtitlesUrl(clip.id)"
                        target="_blank"
                        download
                      >
                        📝 {{ i18n.t().downloadSrtBtn }}
                      </a>
                    }
                    @if (clip.hasRawClip) {
                      <button
                        type="button"
                        class="btn btn-sm"
                        (click)="analyzeRaw(clip.id, !!clip.aiTitle)"
                        [disabled]="analyzingRawId() === clip.id"
                      >
                        {{
                          analyzingRawId() === clip.id
                            ? i18n.t().aiAnalyzing
                            : clip.aiTitle
                              ? i18n.t().aiReanalyzeBtn
                              : i18n.t().aiAnalyzeBtn
                        }}
                      </button>
                    }
                  </div>
                </div>

                @if (clip.aiTitle) {
                  <div style="font-weight: 600; margin-bottom: 4px">
                    {{ i18n.t().aiSuggestedTitle }}: {{ clip.aiTitle }}
                  </div>
                }
                @if (clip.aiHookSummary) {
                  <div class="muted" style="white-space: pre-line; color: var(--text); margin-bottom: 6px">
                    {{ clip.aiHookSummary }}
                  </div>
                }
                @if (clip.aiCutOffWarning) {
                  <div
                    class="badge badge-changes"
                    style="border-radius: 8px; padding: 6px 10px; display: block; margin-top: 6px"
                  >
                    {{ clip.aiCutOffWarning }}
                  </div>
                }
              </div>
            }

            <div class="grid-2">
              <div>
                <div class="field-label">{{ i18n.t().editorStep1 }}</div>
                @if (clip.hasRawClip) {
                  <video
                    class="clip-player"
                    controls
                    [src]="api.mediaUrl(clip.id, 'raw')"
                  ></video>
                  <div class="row" style="margin-top: 10px">
                    <a
                      class="btn"
                      [href]="api.mediaUrl(clip.id, 'raw')"
                      target="_blank"
                      download
                    >
                      {{ i18n.t().downloadRawBtn }}
                    </a>
                    <button
                      type="button"
                      class="btn btn-primary"
                      (click)="markEditing(clip.id)"
                      [disabled]="clip.status === 'Editing'"
                    >
                      {{ clip.status === 'Editing' ? i18n.t().editingInProgress : i18n.t().startEditingBtn }}
                    </button>
                  </div>
                } @else {
                  <div class="empty-box muted">
                    {{ i18n.t().waitingForRawOnly.replace('{sec}', clip.offsetSeconds.toString()) }}
                  </div>
                }
              </div>

              <div>
                <div class="field-label">{{ i18n.t().editorStep2 }}</div>
                <div class="file-picker">
                  <input
                    type="file"
                    accept=".mp4,.mov,.mkv,.webm"
                    (change)="onEditedFileSelected(clip.id, $event)"
                  />
                </div>
                <div class="row" style="margin-top: 10px">
                  <button
                    type="button"
                    class="btn btn-success"
                    (click)="uploadEdited(clip.id)"
                    [disabled]="!selectedFiles[clip.id] || uploadingId() === clip.id"
                  >
                    {{
                      uploadingId() === clip.id
                        ? (uploadProgress() !== null
                            ? i18n.t().uploadingPercent.replace('{pct}', uploadProgress()!.toString())
                            : i18n.t().finalizingUpload)
                        : i18n.t().submitReviewBtn
                    }}
                  </button>
                  @if (clip.hasEditedClip) {
                    <button
                      type="button"
                      class="btn btn-sm"
                      (click)="analyzeEdited(clip.id)"
                      [disabled]="analyzingEditedId() === clip.id"
                    >
                      {{ analyzingEditedId() === clip.id ? i18n.t().aiAnalyzing : i18n.t().aiRunPreCheckBtn }}
                    </button>
                  }
                </div>

                @if (clip.aiReviewCheck; as check) {
                  <div
                    class="card-subtle"
                    style="margin-top: 12px; border-color: rgba(16, 185, 129, 0.45)"
                  >
                    <div class="row" style="justify-content: space-between; margin-bottom: 6px">
                      <span class="field-label" style="margin: 0; color: #6ee7b7">
                        🤖 {{ i18n.t().aiPreCheckTitle }}
                      </span>
                      <span class="badge">
                        {{ check.isDemoMode ? i18n.t().aiBadgeDemo : i18n.t().aiBadgeLive }}
                      </span>
                    </div>
                    <div class="row" style="gap: 6px; margin-bottom: 6px">
                      <span class="badge">{{ i18n.t().aiSafeZone }}: {{ check.safeZoneStatus }}</span>
                      <span class="badge">{{ i18n.t().aiHookStrength }}: {{ check.hookStrength }}</span>
                      <span class="badge">{{ i18n.t().aiAudioClarity }}: {{ check.audioClarity }}</span>
                    </div>
                    <div class="muted" style="color: var(--text); font-size: 12.5px">
                      <div>{{ check.safeZoneNote }}</div>
                      <div>{{ check.hookNote }}</div>
                      <div>{{ check.audioNote }}</div>
                    </div>
                  </div>
                }

                @if (clip.comments.length > 0) {
                  <div
                    class="card-subtle"
                    style="margin-top: 12px; border-color: rgba(245, 158, 11, 0.45)"
                  >
                    <div class="field-label" style="color: #fcd34d">
                      {{ i18n.t().streamerFeedback }}
                    </div>
                    @for (c of clip.comments; track c.id) {
                      <div class="muted" style="margin-top: 4px; color: var(--text)">
                        <span class="badge" style="margin-right: 6px">{{ formatTime(c.videoTimestampSeconds) }}</span>
                        {{ c.body }}
                      </div>
                    }
                  </div>
                }
              </div>
            </div>
          </div>
        } @empty {
          <div class="empty-box muted">{{ i18n.t().noClipsEditor }}</div>
        }
      </div>
    </div>
  `,
})
export class EditorDashboardComponent implements OnInit {
  readonly api = inject(StreamClipApiService);
  readonly i18n = inject(I18nService);
  private readonly hub = inject(StreamHubService);
  private readonly destroyRef = inject(DestroyRef);

  readonly statusBadgeClass = statusBadgeClass;
  readonly filterOptions: ClipStatus[] = [
    'New',
    'Editing',
    'ChangesRequested',
    'PendingReview',
    'Approved',
  ];

  readonly allClips = signal<ClipItemDto[]>([]);
  readonly filterStatus = signal<ClipStatus | ''>('');
  readonly uploadingId = signal<string | null>(null);
  readonly uploadProgress = signal<number | null>(null);
  readonly analyzingRawId = signal<string | null>(null);
  readonly analyzingEditedId = signal<string | null>(null);
  selectedFiles: Record<string, File | undefined> = {};

  readonly visibleClips = computed(() => {
    const status = this.filterStatus();
    const list = this.allClips();
    return status ? list.filter((c) => c.status === status) : list;
  });

  ngOnInit(): void {
    this.loadClips();

    this.hub.clipsChanged$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.loadClips());
  }

  countByStatus(status: ClipStatus): number {
    return this.allClips().filter((c) => c.status === status).length;
  }

  loadClips(): void {
    this.api.getClips().subscribe((clips) => this.allClips.set(clips));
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
    this.uploadProgress.set(0);
    this.api
      .uploadEditedClip(clipId, file, (pct) => this.uploadProgress.set(pct))
      .subscribe({
        next: () => {
          this.uploadingId.set(null);
          this.uploadProgress.set(null);
          delete this.selectedFiles[clipId];
          this.loadClips();
        },
        error: () => {
          this.uploadingId.set(null);
          this.uploadProgress.set(null);
        },
      });
  }

  analyzeRaw(clipId: string, force: boolean): void {
    this.analyzingRawId.set(clipId);
    this.api.analyzeRawClip(clipId, force).subscribe({
      next: () => {
        this.analyzingRawId.set(null);
        this.loadClips();
      },
      error: () => this.analyzingRawId.set(null),
    });
  }

  analyzeEdited(clipId: string): void {
    this.analyzingEditedId.set(clipId);
    this.api.analyzeEditedClip(clipId, true).subscribe({
      next: () => {
        this.analyzingEditedId.set(null);
        this.loadClips();
      },
      error: () => this.analyzingEditedId.set(null),
    });
  }

  formatTime(totalSeconds: number): string {
    const mins = Math.floor(totalSeconds / 60);
    const secs = totalSeconds % 60;
    return `${mins}:${secs.toString().padStart(2, '0')}`;
  }
}
