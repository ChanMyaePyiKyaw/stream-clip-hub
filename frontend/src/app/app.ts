import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { I18nService } from './core/i18n/i18n.service';
import { StreamHubService } from './core/services/stream-hub.service';
import { SystemGuideModalComponent } from './shared/system-guide-modal.component';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, SystemGuideModalComponent],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App implements OnInit {
  readonly hub = inject(StreamHubService);
  readonly i18n = inject(I18nService);
  readonly guideOpen = signal(false);

  ngOnInit(): void {
    this.hub.connect();
  }
}
