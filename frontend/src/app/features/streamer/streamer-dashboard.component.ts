import { CommonModule, DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { forkJoin, map } from 'rxjs';
import { I18nService } from '../../core/i18n/i18n.service';
import {
  AiStatusDto,
  AnalyzeVodResponseDto,
  ChannelDto,
  ClipItemDto,
  ClipStatus,
  SessionDto,
  StreamPlatform,
  VodHighlightSuggestionDto,
} from '../../core/models/clip.models';
import { StreamClipApiService } from '../../core/services/stream-clip-api.service';
import { StreamHubService } from '../../core/services/stream-hub.service';
import { statusBadgeClass } from '../../core/utils/clip-ui.utils';

type StreamerFilter = 'ALL' | 'PendingReview' | 'ChangesRequested' | 'Approved' | 'IN_PROGRESS';

@Component({
  selector: 'app-streamer-dashboard',
  standalone: true,
  imports: [CommonModule, FormsModule, DatePipe],
  template: `
    <div style="margin-bottom: 18px">
      <h2 style="margin: 0 0 4px; font-size: 22px">{{ i18n.t().streamerHeader }}</h2>
      <div class="muted">{{ i18n.t().streamerSub }}</div>
    </div>

    <div class="grid-2">
      <div class="card">
        <div class="row" style="justify-content: space-between; margin-bottom: 12px">
          <h3 class="section-title">{{ i18n.t().channelsTitle }}</h3>
          <button
            type="button"
            class="btn btn-sm"
            (click)="showAddChannel.set(!showAddChannel())"
          >
            {{ showAddChannel() ? i18n.t().hideForm : i18n.t().addChannelToggle }}
          </button>
        </div>

        @if (showAddChannel()) {
          <div class="card-subtle stack" style="margin-bottom: 14px">
            <input
              class="input"
              [placeholder]="i18n.t().channelNamePlaceholder"
              [(ngModel)]="newChannelName"
            />
            <div class="row">
              <select class="select" style="flex: 1" [(ngModel)]="newChannelPlatform">
                <option value="YouTube">YouTube</option>
                <option value="Facebook">Facebook</option>
              </select>
              <button
                type="button"
                class="btn btn-primary"
                (click)="createChannel()"
                [disabled]="busy() || !newChannelName.trim()"
              >
                {{ i18n.t().createChannelBtn }}
              </button>
            </div>
          </div>
        }

        @if (channels().length === 0) {
          <div class="empty-box muted">{{ i18n.t().noChannels }}</div>
        } @else {
          <div class="stack">
            @for (ch of channels(); track ch.id) {
              <div class="card-subtle">
                <div class="row" style="justify-content: space-between">
                  <strong>{{ ch.channelName }}</strong>
                  <span class="badge">{{ ch.platform }}</span>
                </div>

                <div class="row muted" style="margin-top: 8px; gap: 8px">
                  <span>{{ i18n.t().companionKeyLabel }}: <code>{{ ch.companionKey }}</code></span>
                  <button
                    type="button"
                    class="btn btn-sm"
                    (click)="copyKey(ch.companionKey)"
                  >
                    {{ copiedKey() === ch.companionKey ? i18n.t().copied : i18n.t().copy }}
                  </button>
                </div>

                <div class="row" style="margin-top: 10px; justify-content: space-between">
                  <div class="row">
                    <span
                      class="badge"
                      [style.borderColor]="ch.isCompanionOnline ? 'rgba(16, 185, 129, 0.5)' : 'var(--border)'"
                    >
                      <span class="dot" [class.dot-online]="ch.isCompanionOnline"></span>
                      {{ ch.isCompanionOnline ? i18n.t().companionOnline : i18n.t().companionOffline }}
                    </span>
                    @if (ch.isCompanionOnline) {
                      <span
                        class="badge"
                        [style.borderColor]="ch.obsConnected ? 'rgba(16, 185, 129, 0.5)' : 'rgba(245, 158, 11, 0.5)'"
                      >
                        <span
                          class="dot"
                          [class.dot-online]="ch.obsConnected"
                          [class.dot-warn]="!ch.obsConnected"
                        ></span>
                        {{ ch.obsConnected ? i18n.t().obsConnected : i18n.t().obsSimulated }}
                      </span>
                    }
                  </div>
                  <button
                    type="button"
                    class="btn btn-sm"
                    (click)="toggleCompanionSetup(ch.id)"
                  >
                    {{
                      openSetupChannelId() === ch.id
                        ? i18n.t().companionSetupHide
                        : i18n.t().companionSetupBtn
                    }}
                  </button>
                </div>

                @if (openSetupChannelId() === ch.id) {
                  <div
                    class="card-subtle stack"
                    style="margin-top: 12px; border-color: rgba(59, 130, 246, 0.45); font-size: 13px"
                  >
                    <strong>{{ i18n.t().companionSetupTitle }}</strong>

                    <div>
                      <div style="font-weight: 600; color: #93c5fd; margin-bottom: 4px">
                        {{ i18n.t().companionObsStepTitle }}
                      </div>
                      <ul style="margin: 0; padding-left: 18px; display: grid; gap: 4px">
                        <li>{{ i18n.t().companionObsStep1 }}</li>
                        <li>{{ i18n.t().companionObsStep2 }}</li>
                        <li>{{ i18n.t().companionObsStep3 }}</li>
                      </ul>
                    </div>

                    <div>
                      <div style="font-weight: 600; color: #c4b5fd; margin-bottom: 4px">
                        {{ i18n.t().companionConfigStepTitle }}
                      </div>
                      <div class="muted" style="margin-bottom: 8px; color: var(--text)">
                        {{ i18n.t().companionConfigHint }}
                      </div>
                      <div class="row" style="gap: 8px; margin-bottom: 8px">
                        <button
                          type="button"
                          class="btn btn-sm btn-primary"
                          (click)="downloadCompanionConfig(ch.companionKey)"
                        >
                          {{ i18n.t().downloadConfigBtn }}
                        </button>
                        <button
                          type="button"
                          class="btn btn-sm"
                          (click)="copyKey(buildCompanionConfigJson(ch.companionKey), 'cfg-' + ch.id)"
                        >
                          {{ copiedKey() === 'cfg-' + ch.id ? i18n.t().copied : i18n.t().copyConfigBtn }}
                        </button>
                      </div>
                      <pre
                        style="margin: 0; padding: 10px; border-radius: 8px; background: rgba(0, 0, 0, 0.3); overflow-x: auto; font-size: 11.5px; line-height: 1.45"
                      >{{ buildCompanionConfigJson(ch.companionKey) }}</pre>
                    </div>

                    <div>
                      <div style="font-weight: 600; color: #6ee7b7; margin-bottom: 4px">
                        {{ i18n.t().companionRunStepTitle }}
                      </div>
                      <div style="margin-bottom: 6px">{{ i18n.t().companionRunNormal }}</div>
                      <div class="muted" style="margin-bottom: 4px">{{ i18n.t().companionRunSimLabel }}</div>
                      <div class="row" style="gap: 8px">
                        <code
                          style="flex: 1; padding: 6px 8px; border-radius: 6px; background: rgba(0, 0, 0, 0.3); font-size: 11.5px; word-break: break-all"
                        >{{ buildCompanionCliCommand(ch.companionKey) }}</code>
                        <button
                          type="button"
                          class="btn btn-sm"
                          (click)="copyKey(buildCompanionCliCommand(ch.companionKey), 'cli-' + ch.id)"
                        >
                          {{ copiedKey() === 'cli-' + ch.id ? i18n.t().copied : i18n.t().copy }}
                        </button>
                      </div>
                    </div>
                  </div>
                }
              </div>
            }
          </div>
        }
      </div>

      <div class="card">
        <h3 class="section-title">{{ i18n.t().uploadCardTitle }}</h3>
        <p class="muted" style="margin-top: 0">{{ i18n.t().uploadCardSub }}</p>

        <div class="stack">
          <div>
            <label class="field-label">{{ i18n.t().selectSessionLabel }}</label>
            <select class="select" [(ngModel)]="selectedSessionId">
              @for (s of sessions(); track s.id) {
                <option [value]="s.id">{{ s.label }}</option>
              }
            </select>
          </div>

          <input
            class="input"
            [placeholder]="i18n.t().clipTitlePlaceholder"
            [(ngModel)]="uploadTitle"
          />

          <div class="file-picker">
            <input
              type="file"
              accept=".mp4,.mov,.mkv,.webm"
              (change)="onRawFileSelected($event)"
            />
          </div>

          <button
            type="button"
            class="btn btn-primary"
            style="justify-content: center"
            (click)="uploadRawClip()"
            [disabled]="!selectedRawFile || !selectedSessionId || busy()"
          >
            {{
              busy()
                ? (uploadProgress() !== null
                    ? i18n.t().uploadingPercent.replace('{pct}', uploadProgress()!.toString())
                    : i18n.t().uploadingRaw)
                : i18n.t().uploadRawBtn
            }}
          </button>
        </div>

        @if (statusMessage()) {
          <p class="muted" style="margin: 10px 0 0">{{ statusMessage() }}</p>
        }
      </div>
    </div>

    <div class="card">
      <div class="row" style="justify-content: space-between; margin-bottom: 8px">
        <div>
          <h3 class="section-title">🎬 {{ i18n.t().vodFinderTitle }}</h3>
          <div class="muted">{{ i18n.t().vodFinderSub }}</div>
        </div>
        <div class="row" style="gap: 6px">
          @if (aiStatus(); as st) {
            <span
              class="badge"
              [style.borderColor]="st.presignedUploadEnabled ? 'rgba(56, 189, 248, 0.5)' : 'var(--border)'"
            >
              <span class="dot" [class.dot-online]="!!st.presignedUploadEnabled"></span>
              {{ st.presignedUploadEnabled ? i18n.t().storageModeR2 : i18n.t().storageModeLocal }}
            </span>
            <span
              class="badge"
              [style.borderColor]="st.geminiConfigured ? 'rgba(16, 185, 129, 0.5)' : 'var(--border)'"
            >
              <span class="dot" [class.dot-online]="st.geminiConfigured"></span>
              {{ st.geminiConfigured ? i18n.t().vodAiReady : i18n.t().vodAiNotSet }}
            </span>
          }
          @if (vodResult(); as res) {
            <span class="badge">
              {{ res.isDemoMode ? i18n.t().aiBadgeDemo : i18n.t().aiBadgeLive }} · {{ res.modelUsed }}
            </span>
          }
        </div>
      </div>

      <div class="row" style="margin-top: 12px">
        <input
          class="input"
          style="flex: 1; min-width: 240px"
          [(ngModel)]="vodUrl"
          [placeholder]="i18n.t().vodUrlPlaceholder"
        />
        <input
          class="input"
          style="width: 135px"
          type="number"
          min="0"
          [(ngModel)]="vodFromMinutes"
          [placeholder]="i18n.t().vodFromMinPlaceholder"
        />
        <input
          class="input"
          style="width: 135px"
          type="number"
          min="1"
          [(ngModel)]="vodToMinutes"
          [placeholder]="i18n.t().vodToMinPlaceholder"
        />
        <button
          type="button"
          class="btn btn-primary"
          (click)="analyzeVod()"
          [disabled]="vodBusy() || !vodUrl.trim()"
        >
          {{ vodBusy() ? i18n.t().vodAnalyzing : i18n.t().vodAnalyzeBtn }}
        </button>
      </div>

      @if (vodError()) {
        <div class="badge badge-changes" style="margin-top: 10px; border-radius: 8px; padding: 6px 10px">
          {{ vodError() }}
        </div>
      }

      @if (vodResult(); as res) {
        <div class="stack" style="margin-top: 14px">
          @if (res.summary) {
            <div class="muted" style="color: var(--text)">{{ res.summary }}</div>
          }
          @for (item of res.highlights; track item.startSeconds + '-' + item.title) {
            <div
              class="card-subtle row"
              style="justify-content: space-between; align-items: center"
            >
              <div style="flex: 1; min-width: 240px">
                <div class="row" style="gap: 8px; margin-bottom: 4px">
                  <span class="badge badge-new">{{ item.timestampRange }}</span>
                  <strong>{{ item.title }}</strong>
                  <span class="badge">{{ item.confidenceLabel }}</span>
                </div>
                <div class="muted">{{ item.reason }}</div>
              </div>
              <button
                type="button"
                class="btn btn-sm btn-success"
                (click)="createClipFromVod(item)"
                [disabled]="vodMarkedKeys()[item.startSeconds + '-' + item.title] || channels().length === 0"
              >
                {{
                  vodMarkedKeys()[item.startSeconds + '-' + item.title]
                    ? i18n.t().vodCreatedClip
                    : i18n.t().vodCreateClipBtn
                }}
              </button>
            </div>
          }
        </div>
      }
    </div>

    <div class="card">
      <div class="row" style="justify-content: space-between; margin-bottom: 14px">
        <h3 class="section-title" style="margin: 0">{{ i18n.t().reviewQueueTitle }}</h3>
        <button type="button" class="btn btn-sm" (click)="loadAll()">{{ i18n.t().refresh }}</button>
      </div>

      <div class="filter-pills" style="margin-bottom: 16px">
        <button
          type="button"
          class="pill"
          [class.active]="activeFilter() === 'ALL'"
          (click)="activeFilter.set('ALL')"
        >
          {{ i18n.t().filterAll }} ({{ clips().length }})
        </button>
        <button
          type="button"
          class="pill"
          [class.active]="activeFilter() === 'PendingReview'"
          (click)="activeFilter.set('PendingReview')"
        >
          {{ i18n.t().filterPendingReview }} ({{ countByStatus('PendingReview') }})
        </button>
        <button
          type="button"
          class="pill"
          [class.active]="activeFilter() === 'IN_PROGRESS'"
          (click)="activeFilter.set('IN_PROGRESS')"
        >
          {{ i18n.t().filterWaitingEdit }} ({{ countInProgress() }})
        </button>
        <button
          type="button"
          class="pill"
          [class.active]="activeFilter() === 'ChangesRequested'"
          (click)="activeFilter.set('ChangesRequested')"
        >
          {{ i18n.t().filterChangesRequested }} ({{ countByStatus('ChangesRequested') }})
        </button>
        <button
          type="button"
          class="pill"
          [class.active]="activeFilter() === 'Approved'"
          (click)="activeFilter.set('Approved')"
        >
          {{ i18n.t().filterApproved }} ({{ countByStatus('Approved') }})
        </button>
      </div>

      <div class="stack">
        @for (clip of filteredClips(); track clip.id) {
          <div class="card-subtle">
            <div class="row" style="justify-content: space-between; margin-bottom: 12px">
              <div>
                <strong style="font-size: 16px">{{ clip.title }}</strong>
                <div class="muted">
                  {{ clip.channelName }} ({{ clip.platform }}) · {{ i18n.sourceLabel(clip.source) }} ·
                  @if (clip.delaySeconds > 0) {
                    {{ i18n.t().delayBadge.replace('{sec}', clip.delaySeconds.toString()) }} ·
                  }
                  {{ clip.createdAt | date: 'short' }}
                </div>
              </div>
              <div class="row" style="gap: 6px">
                @if (clip.aiStatus) {
                  <span class="badge">
                    ✨ {{ clip.aiStatus === 'Demo' ? i18n.t().aiBadgeDemo : i18n.t().aiBadgeLive }}
                  </span>
                }
                <span class="badge" [ngClass]="statusBadgeClass(clip.status)">
                  {{ i18n.statusLabel(clip.status) }}
                </span>
              </div>
            </div>

            @if (clip.aiTitle || clip.aiCutOffWarning || clip.aiReviewCheck) {
              <div
                class="card-subtle"
                style="margin-bottom: 12px; border-color: rgba(139, 92, 246, 0.4)"
              >
                @if (clip.aiTitle) {
                  <div class="row" style="justify-content: space-between; margin-bottom: 4px">
                    <div>
                      <strong>✨ {{ clip.aiTitle }}</strong>
                      @if (clip.aiTrimStartSeconds !== null && clip.aiTrimStartSeconds !== undefined && clip.aiTrimEndSeconds !== null && clip.aiTrimEndSeconds !== undefined) {
                        <span class="badge badge-new" style="margin-left: 8px">
                          ✂️ {{ i18n.t().aiBestTrim }}: {{ formatTime(clip.aiTrimStartSeconds) }} – {{ formatTime(clip.aiTrimEndSeconds) }}
                        </span>
                      }
                    </div>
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
                  </div>
                }
                @if (clip.aiHookSummary) {
                  <div class="muted" style="white-space: pre-line; color: var(--text); margin-bottom: 4px">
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
                @if (clip.aiReviewCheck; as check) {
                  <div
                    style="margin-top: 8px; padding-top: 8px; border-top: 1px solid var(--border)"
                  >
                    <div class="row" style="gap: 6px; margin-bottom: 4px">
                      <span class="badge badge-approved">🤖 {{ i18n.t().aiPreCheckTitle }}</span>
                      <span class="badge">{{ i18n.t().aiSafeZone }}: {{ check.safeZoneStatus }}</span>
                      <span class="badge">{{ i18n.t().aiHookStrength }}: {{ check.hookStrength }}</span>
                      <span class="badge">{{ i18n.t().aiAudioClarity }}: {{ check.audioClarity }}</span>
                    </div>
                    <div class="muted" style="color: var(--text); font-size: 12.5px">
                      {{ check.overallNote }}
                    </div>
                  </div>
                }
              </div>
            }

            <div class="grid-2">
              <div>
                <div class="field-label">{{ i18n.t().rawClipTitle }}</div>
                @if (clip.hasRawClip) {
                  <video
                    #rawVideo
                    class="clip-player"
                    controls
                    [src]="api.mediaUrl(clip.id, 'raw')"
                  ></video>
                } @else {
                  <div class="empty-box muted">
                    <p style="margin-top: 0">{{ i18n.t().waitingRawClip }}</p>
                    <div class="row" style="justify-content: center">
                      <input
                        type="file"
                        accept=".mp4,.mov,.mkv,.webm"
                        (change)="onAttachFileSelected(clip.id, $event)"
                      />
                      <button
                        type="button"
                        class="btn btn-primary btn-sm"
                        (click)="attachRawClip(clip.id)"
                        [disabled]="!attachFiles[clip.id] || attachingId() === clip.id"
                      >
                        {{ attachingId() === clip.id ? i18n.t().attaching : i18n.t().attachRawBtn }}
                      </button>
                    </div>
                  </div>
                }
              </div>

              <div>
                <div class="field-label">{{ i18n.t().editedClipTitle }}</div>
                @if (clip.hasEditedClip) {
                  <video
                    #editedVideo
                    class="clip-player"
                    controls
                    [src]="api.mediaUrl(clip.id, 'edited')"
                  ></video>
                  <div class="row" style="margin-top: 10px">
                    <button
                      type="button"
                      class="btn btn-success"
                      (click)="setStatus(clip.id, 'Approved')"
                    >
                      {{ i18n.t().approveBtn }}
                    </button>
                    <button
                      type="button"
                      class="btn btn-warning"
                      (click)="setStatus(clip.id, 'ChangesRequested')"
                    >
                      {{ i18n.t().requestChangesBtn }}
                    </button>
                  </div>
                } @else {
                  <div class="empty-box muted">
                    {{ i18n.t().waitingEditedClip }}
                  </div>
                }
              </div>
            </div>

            <div style="margin-top: 14px; padding-top: 12px; border-top: 1px solid var(--border)">
              <div class="field-label">
                {{ i18n.t().reviewNotesTitle }} ({{ clip.comments.length }})
              </div>
              @for (c of clip.comments; track c.id) {
                <div class="muted" style="margin-top: 4px; color: var(--text)">
                  <span class="badge" style="margin-right: 6px">{{ formatTime(c.videoTimestampSeconds) }}</span>
                  <strong>{{ c.authorName }}:</strong> {{ c.body }}
                </div>
              }
              <div class="row" style="margin-top: 10px">
                <input
                  class="input"
                  style="max-width: 96px"
                  type="number"
                  min="0"
                  [placeholder]="i18n.t().secondsPlaceholder"
                  [(ngModel)]="commentSeconds[clip.id]"
                />
                @if (clip.hasEditedClip || clip.hasRawClip) {
                  <button
                    type="button"
                    class="btn btn-sm"
                    (click)="captureVideoTime(clip.id, clip.id)"
                  >
                    ⏱ {{ i18n.t().useVideoTime }}
                  </button>
                }
                <input
                  class="input"
                  style="flex: 1; min-width: 200px"
                  [placeholder]="i18n.t().notePlaceholder"
                  [(ngModel)]="commentDrafts[clip.id]"
                />
                <button type="button" class="btn" (click)="addComment(clip.id)">
                  {{ i18n.t().addNoteBtn }}
                </button>
              </div>
            </div>
          </div>
        } @empty {
          <div class="empty-box muted">{{ i18n.t().noClipsStreamer }}</div>
        }
      </div>
    </div>
  `,
})
export class StreamerDashboardComponent implements OnInit {
  readonly api = inject(StreamClipApiService);
  readonly i18n = inject(I18nService);
  private readonly hub = inject(StreamHubService);
  private readonly destroyRef = inject(DestroyRef);

  readonly statusBadgeClass = statusBadgeClass;

  readonly channels = signal<ChannelDto[]>([]);
  readonly sessions = signal<Array<SessionDto & { label: string }>>([]);
  readonly clips = signal<ClipItemDto[]>([]);
  readonly activeFilter = signal<StreamerFilter>('ALL');
  readonly showAddChannel = signal(false);
  readonly busy = signal(false);
  readonly uploadProgress = signal<number | null>(null);
  readonly attachingId = signal<string | null>(null);
  readonly copiedKey = signal<string | null>(null);
  readonly openSetupChannelId = signal<string | null>(null);
  readonly statusMessage = signal('');

  vodUrl = '';
  vodFromMinutes: number | null = null;
  vodToMinutes: number | null = null;
  readonly aiStatus = signal<AiStatusDto | null>(null);
  readonly vodBusy = signal(false);
  readonly vodError = signal('');
  readonly vodResult = signal<AnalyzeVodResponseDto | null>(null);
  readonly vodMarkedKeys = signal<Record<string, boolean>>({});

  readonly filteredClips = computed(() => {
    const filter = this.activeFilter();
    const list = this.clips();
    if (filter === 'ALL') return list;
    if (filter === 'IN_PROGRESS') {
      return list.filter((c) => c.status === 'New' || c.status === 'Claimed' || c.status === 'Editing');
    }
    return list.filter((c) => c.status === filter);
  });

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

  countByStatus(status: ClipStatus): number {
    return this.clips().filter((c) => c.status === status).length;
  }

  countInProgress(): number {
    return this.clips().filter(
      (c) => c.status === 'New' || c.status === 'Claimed' || c.status === 'Editing'
    ).length;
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
    this.api.getAiStatus().subscribe({
      next: (st) => this.aiStatus.set(st),
      error: () => this.aiStatus.set(null),
    });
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
          this.showAddChannel.set(false);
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
    this.uploadProgress.set(0);
    this.statusMessage.set(this.i18n.t().uploadingRaw);
    this.api
      .uploadRawClip(this.selectedSessionId, this.selectedRawFile, this.uploadTitle, (pct) => {
        this.uploadProgress.set(pct);
        if (pct === null) {
          this.statusMessage.set(this.i18n.t().finalizingUpload);
        } else {
          this.statusMessage.set(this.i18n.t().uploadingPercent.replace('{pct}', pct.toString()));
        }
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.uploadProgress.set(null);
          this.uploadTitle = '';
          this.selectedRawFile = null;
          this.statusMessage.set(this.i18n.t().uploadSuccess);
          this.loadAll();
        },
        error: () => {
          this.busy.set(false);
          this.uploadProgress.set(null);
          this.statusMessage.set(this.i18n.t().uploadFailed);
        },
      });
  }

  setStatus(clipId: string, status: ClipStatus): void {
    this.api.updateStatus(clipId, status).subscribe(() => this.loadAll());
  }

  captureVideoTime(clipId: string, _key: string): void {
    const players = Array.from(document.querySelectorAll<HTMLVideoElement>('video.clip-player'))
      .filter((v) => v.src.includes(clipId));
    const edited = players.find((v) => v.src.includes('/media/edited') && v.currentTime > 0);
    const active = edited ?? players.find((v) => v.currentTime > 0) ?? players[0];
    this.commentSeconds[clipId] = active ? Math.floor(active.currentTime) : 0;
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

  copyKey(value: string, labelId: string = value): void {
    void navigator.clipboard?.writeText(value);
    this.copiedKey.set(labelId);
    setTimeout(() => {
      if (this.copiedKey() === labelId) {
        this.copiedKey.set(null);
      }
    }, 1500);
  }

  toggleCompanionSetup(channelId: string): void {
    this.openSetupChannelId.update((curr) => (curr === channelId ? null : channelId));
  }

  buildCompanionConfigJson(companionKey: string): string {
    return JSON.stringify(
      {
        Companion: {
          ApiBaseUrl: this.api.apiOrigin,
          CompanionKey: companionKey,
          ObsWebSocketUrl: 'ws://localhost:4455',
          ObsPassword: '',
          SimulateWhenObsOffline: false,
          ReplaySaveTimeoutSeconds: 20,
          DefaultDelaySeconds: 10,
          DefaultPreBufferSeconds: 90,
          DefaultPostBufferSeconds: 15,
          PreferRecordingSlice: false,
        },
      },
      null,
      2
    );
  }

  buildCompanionCliCommand(companionKey: string): string {
    return `StreamClip.Companion.exe --api=${this.api.apiOrigin} --key=${companionKey} --simulate`;
  }

  downloadCompanionConfig(companionKey: string): void {
    const json = this.buildCompanionConfigJson(companionKey);
    const blob = new Blob([json], { type: 'application/json;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = 'appsettings.json';
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  formatTime(totalSeconds: number): string {
    const mins = Math.floor(totalSeconds / 60);
    const secs = totalSeconds % 60;
    return `${mins}:${secs.toString().padStart(2, '0')}`;
  }

  analyzeVod(): void {
    const url = this.vodUrl.trim();
    if (!url) {
      return;
    }

    this.vodBusy.set(true);
    this.vodError.set('');
    this.vodMarkedKeys.set({});

    this.api
      .analyzeYoutubeVod({
        youTubeUrl: url,
        companionKey: this.channels()[0]?.companionKey,
        language: this.i18n.lang(),
        startSeconds:
          this.vodFromMinutes !== null && this.vodFromMinutes >= 0
            ? Math.floor(this.vodFromMinutes * 60)
            : undefined,
        endSeconds:
          this.vodToMinutes !== null && this.vodToMinutes > 0
            ? Math.floor(this.vodToMinutes * 60)
            : undefined,
      })
      .subscribe({
        next: (res) => {
          this.vodBusy.set(false);
          this.vodResult.set(res);
        },
        error: (err) => {
          this.vodBusy.set(false);
          this.vodError.set(err?.error?.error || this.i18n.t().vodErrorInvalid);
        },
      });
  }

  createClipFromVod(item: VodHighlightSuggestionDto): void {
    const companionKey = this.channels()[0]?.companionKey;
    if (!companionKey) {
      return;
    }

    const key = `${item.startSeconds}-${item.title}`;
    this.api
      .markHighlight({
        companionKey,
        title: `${item.title} (${item.timestampRange})`,
        source: 'ManualUpload',
        offsetSeconds: item.startSeconds,
        delaySeconds: 0,
      })
      .subscribe({
        next: () => {
          this.vodMarkedKeys.update((curr) => ({ ...curr, [key]: true }));
          this.loadAll();
        },
      });
  }
}
