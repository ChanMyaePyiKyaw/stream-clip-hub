import { CommonModule, DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ClipItemDto, CompanionStatusDto } from '../../core/models/clip.models';
import { StreamClipApiService } from '../../core/services/stream-clip-api.service';
import { StreamHubService } from '../../core/services/stream-hub.service';

@Component({
  selector: 'app-mod-remote',
  standalone: true,
  imports: [CommonModule, FormsModule, DatePipe],
  template: `
    <div class="card" style="max-width: 560px; margin: 0 auto">
      <h2 style="margin-top: 0">Moderator Quick-Clip Remote</h2>
      <p class="muted">
        Tap once while watching the stream to mark a highlight timestamp and trigger OBS Replay Buffer.
      </p>

      <div style="display: grid; gap: 12px">
        <div>
          <label class="muted">Channel Companion Key</label>
          <input
            class="input"
            [(ngModel)]="companionKey"
            (ngModelChange)="refreshCompanionStatus()"
            placeholder="demo-obs-key-001"
          />
          @if (companionStatus(); as status) {
            <div class="row" style="margin-top: 8px">
              <span
                class="badge"
                [style.borderColor]="status.isOnline ? 'var(--success)' : 'var(--border)'"
              >
                Companion: {{ status.isOnline ? 'Online' : 'Offline' }}
              </span>
              @if (status.isOnline) {
                <span
                  class="badge"
                  [style.borderColor]="status.obsConnected ? 'var(--success)' : 'var(--warning)'"
                >
                  OBS: {{ status.obsConnected ? 'Connected' : 'Waiting / Simulated' }}
                </span>
              }
            </div>
          }
        </div>

        <div>
          <label class="muted">Quick Note / Label (optional)</label>
          <input
            class="input"
            [(ngModel)]="clipTitle"
            placeholder="e.g. Funny fail / Savage moment"
          />
        </div>

        <div>
          <label class="muted">Stream Elapsed Seconds (optional)</label>
          <input class="input" type="number" min="0" [(ngModel)]="offsetSeconds" />
        </div>

        <button
          class="btn btn-primary"
          style="justify-content: center; padding: 16px; font-size: 16px"
          (click)="markClip()"
          [disabled]="busy() || !companionKey.trim()"
        >
          {{ busy() ? 'Marking...' : 'MARK HIGHLIGHT CLIP' }}
        </button>

        @if (feedback()) {
          <div class="card" style="background: var(--bg); margin: 0">
            {{ feedback() }}
          </div>
        }
      </div>

      <h4 style="margin-top: 22px">Recent Marked Highlights</h4>
      @for (c of recentMarks(); track c.id) {
        <div class="row" style="justify-content: space-between; padding: 8px 0; border-bottom: 1px solid var(--border)">
          <span>{{ c.title }}</span>
          <span class="muted">{{ c.createdAt | date: 'shortTime' }}</span>
        </div>
      }
    </div>
  `,
})
export class ModRemoteComponent implements OnInit {
  private readonly api = inject(StreamClipApiService);
  private readonly hub = inject(StreamHubService);
  private readonly destroyRef = inject(DestroyRef);

  companionKey = 'demo-obs-key-001';
  clipTitle = '';
  offsetSeconds = 0;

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
      })
      .subscribe({
        next: (created) => {
          this.busy.set(false);
          this.clipTitle = '';
          this.feedback.set(`Marked: "${created.title}" (SignalR TriggerClip sent)`);
          this.loadRecent();
        },
        error: () => {
          this.busy.set(false);
          this.feedback.set('Failed to mark clip. Verify Companion Key and backend API.');
        },
      });
  }
}
