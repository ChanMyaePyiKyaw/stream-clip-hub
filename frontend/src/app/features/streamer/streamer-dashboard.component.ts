import { CommonModule, DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { forkJoin, map } from 'rxjs';
import {
  ChannelDto,
  ClipItemDto,
  ClipStatus,
  SessionDto,
  StreamPlatform,
} from '../../core/models/clip.models';
import { StreamClipApiService } from '../../core/services/stream-clip-api.service';
import { StreamHubService } from '../../core/services/stream-hub.service';

@Component({
  selector: 'app-streamer-dashboard',
  standalone: true,
  imports: [CommonModule, FormsModule, DatePipe],
  template: `
    <div class="grid-2">
      <div class="card">
        <h3>Your Stream Channels</h3>
        @if (channels().length === 0) {
          <p class="muted">No channels yet. Create one to get your Companion Key.</p>
        } @else {
          @for (ch of channels(); track ch.id) {
            <div class="card" style="margin-bottom: 10px; background: var(--bg)">
              <div class="row" style="justify-content: space-between">
                <strong>{{ ch.channelName }}</strong>
                <span class="badge">{{ ch.platform }}</span>
              </div>
              <div class="row muted" style="margin-top: 6px; gap: 8px">
                <span>Companion Key: <code>{{ ch.companionKey }}</code></span>
                <button
                  class="btn"
                  style="padding: 2px 8px; font-size: 12px"
                  (click)="copyKey(ch.companionKey)"
                >
                  {{ copiedKey() === ch.companionKey ? 'Copied!' : 'Copy' }}
                </button>
              </div>
              <div class="row" style="margin-top: 8px">
                <span
                  class="badge"
                  [style.borderColor]="ch.isCompanionOnline ? 'var(--success)' : 'var(--border)'"
                >
                  Companion: {{ ch.isCompanionOnline ? 'Online' : 'Offline' }}
                </span>
                @if (ch.isCompanionOnline) {
                  <span
                    class="badge"
                    [style.borderColor]="ch.obsConnected ? 'var(--success)' : 'var(--warning)'"
                  >
                    OBS: {{ ch.obsConnected ? 'Connected' : 'Waiting / Simulated' }}
                  </span>
                }
              </div>
            </div>
          }
        }

        <h4 style="margin-top: 16px">Add Channel</h4>
        <div class="row">
          <input
            class="input"
            placeholder="Channel Name (e.g. MLBB Pro Live)"
            [(ngModel)]="newChannelName"
          />
          <select class="select" [(ngModel)]="newChannelPlatform">
            <option value="YouTube">YouTube</option>
            <option value="Facebook">Facebook</option>
          </select>
          <button class="btn btn-primary" (click)="createChannel()" [disabled]="busy()">
            + Add Channel
          </button>
        </div>
      </div>

      <div class="card">
        <h3>Phase 0 Pilot: Upload 60s OBS Replay Clip</h3>
        <p class="muted">
          Save a 60s clip using OBS Replay Buffer (Hotkey) and drop it here for your editor.
        </p>

        <div style="display: grid; gap: 10px">
          <select class="select" [(ngModel)]="selectedSessionId">
            @for (s of sessions(); track s.id) {
              <option [value]="s.id">{{ s.label }}</option>
            }
          </select>

          <input
            class="input"
            placeholder="Clip title (optional, e.g. 1v4 Clutch)"
            [(ngModel)]="uploadTitle"
          />

          <input
            type="file"
            accept=".mp4,.mov,.mkv,.webm"
            (change)="onRawFileSelected($event)"
          />

          <button
            class="btn btn-primary"
            (click)="uploadRawClip()"
            [disabled]="!selectedRawFile || !selectedSessionId || busy()"
          >
            Upload 60s Raw Clip
          </button>
        </div>

        @if (statusMessage()) {
          <p class="muted" style="margin-top: 10px">{{ statusMessage() }}</p>
        }
      </div>
    </div>

    <div class="card">
      <div class="row" style="justify-content: space-between; margin-bottom: 12px">
        <h3 style="margin: 0">Clips &amp; Streamer Review</h3>
        <button class="btn" (click)="loadAll()">Refresh</button>
      </div>

      @for (clip of clips(); track clip.id) {
        <div class="card" style="background: var(--bg)">
          <div class="row" style="justify-content: space-between; margin-bottom: 8px">
            <div>
              <strong>{{ clip.title }}</strong>
              <div class="muted">
                {{ clip.channelName }} ({{ clip.platform }}) · {{ clip.source }} ·
                {{ clip.createdAt | date: 'short' }}
              </div>
            </div>
            <span class="badge">{{ clip.status }}</span>
          </div>

          <div class="grid-2">
            <div>
              <div class="muted" style="margin-bottom: 4px">Raw Clip (OBS)</div>
              @if (clip.hasRawClip) {
                <video
                  #rawVideo
                  class="clip-player"
                  controls
                  [src]="api.mediaUrl(clip.id, 'raw')"
                ></video>
              } @else {
                <p class="muted">Timestamp marked (waiting for OBS companion or manual attach).</p>
                <div class="row">
                  <input
                    type="file"
                    accept=".mp4,.mov,.mkv,.webm"
                    (change)="onAttachFileSelected(clip.id, $event)"
                  />
                  <button
                    class="btn btn-primary"
                    (click)="attachRawClip(clip.id)"
                    [disabled]="!attachFiles[clip.id] || attachingId() === clip.id"
                  >
                    {{ attachingId() === clip.id ? 'Attaching...' : 'Attach Raw Clip' }}
                  </button>
                </div>
              }
            </div>

            <div>
              <div class="muted" style="margin-bottom: 4px">Edited Reel/Short (Review)</div>
              @if (clip.hasEditedClip) {
                <video
                  #editedVideo
                  class="clip-player"
                  controls
                  [src]="api.mediaUrl(clip.id, 'edited')"
                ></video>
                <div class="row" style="margin-top: 8px">
                  <button
                    class="btn btn-success"
                    (click)="setStatus(clip.id, 'Approved')"
                  >
                    Approve
                  </button>
                  <button
                    class="btn btn-warning"
                    (click)="setStatus(clip.id, 'ChangesRequested')"
                  >
                    Request Changes
                  </button>
                </div>
              } @else {
                <p class="muted">Waiting for editor to upload final 9:16 edit.</p>
              }
            </div>
          </div>

          <div style="margin-top: 12px">
            <div class="muted">Timestamped Review Notes ({{ clip.comments.length }})</div>
            @for (c of clip.comments; track c.id) {
              <div class="muted" style="margin-top: 4px">
                [{{ formatTime(c.videoTimestampSeconds) }}]
                <strong>{{ c.authorName }}:</strong> {{ c.body }}
              </div>
            }
            <div class="row" style="margin-top: 8px">
              <input
                class="input"
                style="max-width: 110px"
                type="number"
                min="0"
                placeholder="Sec"
                [(ngModel)]="commentSeconds[clip.id]"
              />
              <input
                class="input"
                style="flex: 1; min-width: 200px"
                placeholder="Add review feedback (e.g. Make subtitle bigger at 0:12)"
                [(ngModel)]="commentDrafts[clip.id]"
              />
              <button class="btn" (click)="addComment(clip.id)">Add Note</button>
            </div>
          </div>
        </div>
      } @empty {
        <p class="muted">No clips yet. Upload a clip or mark a highlight from the Mod page.</p>
      }
    </div>
  `,
})
export class StreamerDashboardComponent implements OnInit {
  readonly api = inject(StreamClipApiService);
  private readonly hub = inject(StreamHubService);
  private readonly destroyRef = inject(DestroyRef);

  readonly channels = signal<ChannelDto[]>([]);
  readonly sessions = signal<Array<SessionDto & { label: string }>>([]);
  readonly clips = signal<ClipItemDto[]>([]);
  readonly busy = signal(false);
  readonly attachingId = signal<string | null>(null);
  readonly copiedKey = signal<string | null>(null);
  readonly statusMessage = signal('');

  newChannelName = '';
  newChannelPlatform: StreamPlatform = 'YouTube';
  selectedSessionId = '';
  uploadTitle = '';
  selectedRawFile: File | null = null;
  attachFiles: Record<string, File | undefined> = {};

  commentDrafts: Record<string, string> = {};
  commentSeconds: Record<string, number> = {};

  ngOnInit(): void {
    this.loadAll();

    this.hub.clipsChanged$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        this.api.getClips().subscribe((clips) => this.clips.set(clips));
      });

    this.hub.companionStatus$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((status) => {
        this.channels.update((list) =>
          list.map((ch) =>
            ch.companionKey.toLowerCase() === status.companionKey.toLowerCase()
              ? {
                  ...ch,
                  isCompanionOnline: status.isOnline,
                  obsConnected: status.obsConnected,
                }
              : ch
          )
        );
      });
  }

  loadAll(): void {
    this.api.getChannels().subscribe((channels) => {
      this.channels.set(channels);
      if (channels.length === 0) {
        this.sessions.set([]);
        this.selectedSessionId = '';
        return;
      }

      forkJoin(
        channels.map((ch) =>
          this.api.getSessions(ch.id).pipe(
            map((list) =>
              list.map((s) => ({
                ...s,
                label: `${ch.channelName} — ${s.title}`,
              }))
            )
          )
        )
      ).subscribe((grouped) => {
        const allSessions = grouped.flat();
        this.sessions.set(allSessions);
        if (
          allSessions.length > 0 &&
          !allSessions.some((s) => s.id === this.selectedSessionId)
        ) {
          this.selectedSessionId = allSessions[0].id;
        }
      });
    });

    this.api.getClips().subscribe((clips) => this.clips.set(clips));
  }

  createChannel(): void {
    if (!this.newChannelName.trim()) {
      return;
    }
    this.busy.set(true);
    this.api
      .createChannel({
        channelName: this.newChannelName,
        platform: this.newChannelPlatform,
      })
      .subscribe({
        next: (channel) => {
          this.newChannelName = '';
          this.api
            .createSession({
              channelId: channel.id,
              title: `${channel.channelName} Stream`,
              isLive: true,
            })
            .subscribe(() => {
              this.busy.set(false);
              this.loadAll();
            });
        },
        error: () => this.busy.set(false),
      });
  }

  onRawFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.selectedRawFile = input.files?.[0] ?? null;
  }

  onAttachFileSelected(clipId: string, event: Event): void {
    const input = event.target as HTMLInputElement;
    this.attachFiles[clipId] = input.files?.[0];
  }

  attachRawClip(clipId: string): void {
    const file = this.attachFiles[clipId];
    if (!file) {
      return;
    }
    this.attachingId.set(clipId);
    this.api.attachRawClip(clipId, file).subscribe({
      next: () => {
        this.attachingId.set(null);
        delete this.attachFiles[clipId];
        this.loadAll();
      },
      error: () => this.attachingId.set(null),
    });
  }

  uploadRawClip(): void {
    if (!this.selectedRawFile || !this.selectedSessionId) {
      return;
    }
    this.busy.set(true);
    this.statusMessage.set('Uploading raw clip...');
    this.api
      .uploadRawClip(this.selectedSessionId, this.selectedRawFile, this.uploadTitle)
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.uploadTitle = '';
          this.selectedRawFile = null;
          this.statusMessage.set('Uploaded! Editor can now preview and download it.');
          this.loadAll();
        },
        error: () => {
          this.busy.set(false);
          this.statusMessage.set('Upload failed. Check file size/format and API connection.');
        },
      });
  }

  setStatus(clipId: string, status: ClipStatus): void {
    this.api.updateStatus(clipId, status).subscribe(() => this.loadAll());
  }

  addComment(clipId: string): void {
    const body = (this.commentDrafts[clipId] ?? '').trim();
    if (!body) {
      return;
    }
    const seconds = Number(this.commentSeconds[clipId] ?? 0);
    this.api
      .addComment(clipId, {
        videoTimestampSeconds: Number.isFinite(seconds) ? seconds : 0,
        body,
        authorName: 'Streamer',
      })
      .subscribe(() => {
        this.commentDrafts[clipId] = '';
        this.loadAll();
      });
  }

  copyKey(key: string): void {
    void navigator.clipboard?.writeText(key);
    this.copiedKey.set(key);
    setTimeout(() => {
      if (this.copiedKey() === key) {
        this.copiedKey.set(null);
      }
    }, 1500);
  }

  formatTime(totalSeconds: number): string {
    const mins = Math.floor(totalSeconds / 60);
    const secs = totalSeconds % 60;
    return `${mins}:${secs.toString().padStart(2, '0')}`;
  }
}
