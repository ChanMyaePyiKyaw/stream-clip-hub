import { CommonModule, DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { ClipItemDto, CompanionStatusDto } from '../../core/models/clip.models';
import { StreamClipApiService } from '../../core/services/stream-clip-api.service';
import { StreamHubService } from '../../core/services/stream-hub.service';
import { statusBadgeClass } from '../../core/utils/clip-ui.utils';

@Component({
  selector: 'app-mod-remote',
  standalone: true,
  imports: [CommonModule, FormsModule, DatePipe, RouterLink],
  template: `
    <div class="card" style="max-width: 600px; margin: 0 auto">
      <div class="row" style="justify-content: space-between; align-items: flex-start">
        <div>
          <h2 style="margin: 0 0 6px; font-size: 22px">{{ i18n.t().modTitle }}</h2>
          <p class="muted" style="margin-top: 0">{{ i18n.t().modSub }}</p>
        </div>
        <a routerLink="/streamer" class="btn btn-sm">{{ i18n.t().openVodFinderLink }}</a>
      </div>

      <div class="stack">
        <div>
          <label class="field-label">{{ i18n.t().companionKeyLabel }}</label>
          <input
            class="input"
            [(ngModel)]="companionKey"
            (ngModelChange)="refreshCompanionStatus()"
            placeholder="demo-obs-key-001"
          />
          @if (companionStatus(); as status) {
            <div class="row" style="margin-top: 10px">
              <span
                class="badge"
                [style.borderColor]="status.isOnline ? 'rgba(16, 185, 129, 0.5)' : 'var(--border)'"
              >
                <span class="dot" [class.dot-online]="status.isOnline"></span>
                {{ status.isOnline ? i18n.t().companionOnline : i18n.t().companionOffline }}
              </span>
              @if (status.isOnline) {
                <span
                  class="badge"
                  [style.borderColor]="status.obsConnected ? 'rgba(16, 185, 129, 0.5)' : 'rgba(245, 158, 11, 0.5)'"
                >
                  <span
                    class="dot"
                    [class.dot-online]="status.obsConnected"
                    [class.dot-warn]="!status.obsConnected"
                  ></span>
                  {{ status.obsConnected ? i18n.t().obsConnected : i18n.t().obsSimulated }}
                </span>
              }
            </div>
          }
        </div>

        <div>
          <label class="field-label">{{ i18n.t().quickPresetsLabel }}</label>
          <div class="filter-pills">
            @for (preset of quickPresets; track preset) {
              <button
                type="button"
                class="pill"
                [class.active]="clipTitle === preset"
                (click)="clipTitle = preset"
              >
                {{ preset }}
              </button>
            }
          </div>
        </div>

        <div>
          <label class="field-label">{{ i18n.t().noteLabel }}</label>
          <input
            class="input"
            [(ngModel)]="clipTitle"
            [placeholder]="i18n.t().noteInputPlaceholder"
          />
        </div>

        <div>
          <label class="field-label">{{ i18n.t().captureDelayLabel }}</label>
          <div class="filter-pills">
            @for (sec of delayPresets; track sec) {
              <button
                type="button"
                class="pill"
                [class.active]="delaySeconds() === sec"
                (click)="delaySeconds.set(sec)"
              >
                {{ sec }}s
              </button>
            }
          </div>
          <div class="muted" style="margin-top: 6px; font-size: 12px">
            {{ i18n.t().captureDelayHint }}
          </div>
        </div>

        <div>
          <label class="field-label">{{ i18n.t().elapsedLabel }}</label>
          <input class="input" type="number" min="0" [(ngModel)]="offsetSeconds" />
        </div>

        <button
          type="button"
          class="btn btn-primary"
          style="justify-content: center; padding: 16px; font-size: 16px; font-weight: 700"
          (click)="markClip()"
          [disabled]="busy() || !companionKey.trim()"
        >
          {{ busy() ? i18n.t().markingBtn : i18n.t().markBtn }}
        </button>

        @if (feedback()) {
          <div class="card-subtle" style="border-color: rgba(59, 130, 246, 0.5)">
            {{ feedback() }}
          </div>
        }
      </div>

      <h4 style="margin: 24px 0 10px">{{ i18n.t().recentMarksTitle }}</h4>
      @for (c of recentMarks(); track c.id) {
        <div
          class="row"
          style="justify-content: space-between; padding: 10px 0; border-bottom: 1px solid var(--border)"
        >
          <div class="row" style="gap: 8px">
            <span>{{ c.title }}</span>
            @if (c.delaySeconds > 0) {
              <span class="badge">{{ i18n.t().delayBadge.replace('{sec}', c.delaySeconds.toString()) }}</span>
            }
            <span class="badge" [ngClass]="statusBadgeClass(c.status)">
              {{ i18n.statusLabel(c.status) }}
            </span>
          </div>
          <span class="muted">{{ c.createdAt | date: 'shortTime' }}</span>
        </div>
      } @empty {
        <div class="empty-box muted">{{ i18n.t().noRecentMarks }}</div>
      }
    </div>
  `,
})
export class ModRemoteComponent implements OnInit {
  readonly i18n = inject(I18nService);
  private readonly api = inject(StreamClipApiService);
  private readonly hub = inject(StreamHubService);
  private readonly destroyRef = inject(DestroyRef);

  readonly statusBadgeClass = statusBadgeClass;
  readonly quickPresets = ['Savage / Clutch', 'Funny Fail', 'Epic Moment', 'Q&A Highlight'];
  readonly delayPresets = [0, 10, 15];

  companionKey = 'demo-obs-key-001';
  clipTitle = '';
  offsetSeconds = 0;

  readonly delaySeconds = signal(10);
  readonly busy = signal(false);
  readonly feedback = signal('');
  readonly recentMarks = signal<ClipItemDto[]>([]);
  readonly companionStatus = signal<CompanionStatusDto | null>(null);

  ngOnInit(): void {
    this.loadRecent();
    this.refreshCompanionStatus();

    this.hub.clipsChanged$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.loadRecent());

    this.hub.companionStatus$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((status) => {
        if (status.companionKey.toLowerCase() === this.companionKey.trim().toLowerCase()) {
          this.companionStatus.set(status);
        }
      });
  }

  refreshCompanionStatus(): void {
    const key = this.companionKey.trim();
    if (!key) {
      this.companionStatus.set(null);
      return;
    }
    this.api.getCompanionStatus(key).subscribe({
      next: (status) => this.companionStatus.set(status),
      error: () => this.companionStatus.set(null),
    });
  }

  loadRecent(): void {
    this.api.getClips().subscribe((clips) => this.recentMarks.set(clips.slice(0, 8)));
  }

  markClip(): void {
    this.busy.set(true);
    this.feedback.set('');
    this.api
      .markHighlight({
        companionKey: this.companionKey.trim(),
        title: this.clipTitle.trim() || undefined,
        source: 'ModButton',
        offsetSeconds: Number(this.offsetSeconds) || 0,
        delaySeconds: this.delaySeconds(),
        preBufferSeconds: 90,
        postBufferSeconds: Math.max(15, this.delaySeconds()),
      })
      .subscribe({
        next: (created) => {
          this.busy.set(false);
          this.clipTitle = '';
          this.feedback.set(this.i18n.t().markSuccess.replace('{title}', created.title));
          this.loadRecent();
        },
        error: () => {
          this.busy.set(false);
          this.feedback.set(this.i18n.t().markFailed);
        },
      });
  }
}
