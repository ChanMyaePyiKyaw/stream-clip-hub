import { CommonModule } from '@angular/common';
import { Component, HostListener, inject, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { I18nService } from '../core/i18n/i18n.service';

@Component({
  selector: 'app-system-guide-modal',
  standalone: true,
  imports: [CommonModule, RouterLink],
  template: `
    @if (open()) {
      <div
        class="guide-backdrop"
        role="dialog"
        aria-modal="true"
        aria-labelledby="system-guide-title"
        (click)="closed.emit()"
      >
        <div class="guide-dialog" (click)="$event.stopPropagation()">
          <div class="row" style="justify-content: space-between; align-items: flex-start; gap: 12px">
            <div>
              <h2 id="system-guide-title" style="margin: 0 0 6px; font-size: 20px">
                📖 {{ i18n.t().guideTitle }}
              </h2>
              <p class="muted" style="margin: 0">{{ i18n.t().guideSubtitle }}</p>
            </div>
            <button type="button" class="btn btn-sm" (click)="closed.emit()">
              ✕ {{ i18n.t().guideCloseBtn }}
            </button>
          </div>

          <div
            class="card-subtle"
            style="margin-top: 14px; border-color: rgba(59, 130, 246, 0.45); font-size: 13px"
          >
            <strong>🔄 Workflow:</strong> {{ i18n.t().guideFlowLabel }}
          </div>

          <h3 style="margin: 18px 0 10px; font-size: 15px">✨ {{ i18n.t().guideHighlightsTitle }}</h3>
          <div class="guide-grid">
            <div class="card-subtle">
              <div style="font-weight: 600; margin-bottom: 4px">🎯 {{ i18n.t().guideFeat1Title }}</div>
              <div class="muted" style="color: var(--text); font-size: 12.5px">
                {{ i18n.t().guideFeat1Desc }}
              </div>
            </div>
            <div class="card-subtle">
              <div style="font-weight: 600; margin-bottom: 4px">🤖 {{ i18n.t().guideFeat2Title }}</div>
              <div class="muted" style="color: var(--text); font-size: 12.5px">
                {{ i18n.t().guideFeat2Desc }}
              </div>
            </div>
            <div class="card-subtle">
              <div style="font-weight: 600; margin-bottom: 4px">🎬 {{ i18n.t().guideFeat3Title }}</div>
              <div class="muted" style="color: var(--text); font-size: 12.5px">
                {{ i18n.t().guideFeat3Desc }}
              </div>
            </div>
          </div>

          <h3 style="margin: 18px 0 10px; font-size: 15px">🚀 {{ i18n.t().guideStepsTitle }}</h3>
          <div class="stack">
            <div class="card-subtle">
              <div style="font-weight: 600; color: #93c5fd; margin-bottom: 4px">
                {{ i18n.t().guideStep1Title }}
              </div>
              <div class="muted" style="color: var(--text)">{{ i18n.t().guideStep1Body }}</div>
            </div>
            <div class="card-subtle">
              <div style="font-weight: 600; color: #fcd34d; margin-bottom: 4px">
                {{ i18n.t().guideStep2Title }}
              </div>
              <div class="muted" style="color: var(--text)">{{ i18n.t().guideStep2Body }}</div>
            </div>
            <div class="card-subtle">
              <div style="font-weight: 600; color: #c4b5fd; margin-bottom: 4px">
                {{ i18n.t().guideStep3Title }}
              </div>
              <div class="muted" style="color: var(--text)">{{ i18n.t().guideStep3Body }}</div>
            </div>
            <div class="card-subtle">
              <div style="font-weight: 600; color: #6ee7b7; margin-bottom: 4px">
                {{ i18n.t().guideStep4Title }}
              </div>
              <div class="muted" style="color: var(--text)">{{ i18n.t().guideStep4Body }}</div>
            </div>
          </div>

          <div
            class="row"
            style="justify-content: space-between; margin-top: 18px; padding-top: 14px; border-top: 1px solid var(--border)"
          >
            <div class="row" style="gap: 8px">
              <a routerLink="/streamer" class="btn btn-sm btn-primary" (click)="closed.emit()">
                {{ i18n.t().guideGoStreamer }}
              </a>
              <a routerLink="/mod" class="btn btn-sm" (click)="closed.emit()">
                {{ i18n.t().guideGoMod }}
              </a>
              <a routerLink="/editor" class="btn btn-sm" (click)="closed.emit()">
                {{ i18n.t().guideGoEditor }}
              </a>
            </div>
            <button type="button" class="btn btn-sm" (click)="closed.emit()">
              {{ i18n.t().guideCloseBtn }}
            </button>
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    .guide-backdrop {
      position: fixed;
      inset: 0;
      z-index: 60;
      background: rgba(5, 8, 18, 0.78);
      backdrop-filter: blur(4px);
      display: flex;
      align-items: center;
      justify-content: center;
      padding: 16px;
    }

    .guide-dialog {
      width: 100%;
      max-width: 820px;
      max-height: 88vh;
      overflow-y: auto;
      background: var(--surface);
      border: 1px solid var(--border);
      border-radius: 16px;
      padding: 22px;
      box-shadow: 0 24px 60px rgba(0, 0, 0, 0.55);
    }

    .guide-grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
      gap: 10px;
    }
  `,
})
export class SystemGuideModalComponent {
  readonly i18n = inject(I18nService);
  readonly open = input.required<boolean>();
  readonly closed = output<void>();

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.open()) {
      this.closed.emit();
    }
  }
}
