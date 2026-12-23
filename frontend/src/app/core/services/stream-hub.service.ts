import { Injectable, NgZone, OnDestroy, inject, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { Subject } from 'rxjs';
import { getApiOrigin } from '../config/app-config';
import {
  ClipsChangedEvent,
  CompanionStatusDto,
  TriggerClipEvent,
} from '../models/clip.models';

export type HubConnectionStatus = 'connected' | 'reconnecting' | 'disconnected';

@Injectable({ providedIn: 'root' })
export class StreamHubService implements OnDestroy {
  private readonly zone = inject(NgZone);
  private connection: HubConnection | null = null;
  private startPromise: Promise<void> | null = null;

  readonly connectionState = signal<HubConnectionStatus>('disconnected');

  private readonly clipsChangedSubject = new Subject<ClipsChangedEvent>();
  private readonly companionStatusSubject = new Subject<CompanionStatusDto>();
  private readonly triggerClipSubject = new Subject<TriggerClipEvent>();

  readonly clipsChanged$ = this.clipsChangedSubject.asObservable();
  readonly companionStatus$ = this.companionStatusSubject.asObservable();
  readonly triggerClip$ = this.triggerClipSubject.asObservable();

  connect(): void {
    if (this.connection || this.startPromise) {
      return;
    }

    const conn = new HubConnectionBuilder()
      .withUrl(`${getApiOrigin()}/hubs/stream`)
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    conn.on('ClipsChanged', (payload: ClipsChangedEvent) => {
      this.zone.run(() => this.clipsChangedSubject.next(payload));
    });

    conn.on('CompanionStatusChanged', (payload: CompanionStatusDto) => {
      this.zone.run(() => this.companionStatusSubject.next(payload));
    });

    conn.on('TriggerClip', (payload: TriggerClipEvent) => {
      this.zone.run(() => this.triggerClipSubject.next(payload));
    });

    conn.onreconnecting(() => {
      this.zone.run(() => this.connectionState.set('reconnecting'));
    });

    conn.onreconnected(async () => {
      this.zone.run(() => this.connectionState.set('connected'));
      try {
        await conn.invoke('JoinDashboard');
      } catch {
        // Ignore transient rejoin failures.
      }
    });

    conn.onclose(() => {
      this.zone.run(() => this.connectionState.set('disconnected'));
    });

    this.connection = conn;
    this.startPromise = conn
      .start()
      .then(async () => {
        this.zone.run(() => this.connectionState.set('connected'));
        await conn.invoke('JoinDashboard');
      })
      .catch(() => {
        this.zone.run(() => this.connectionState.set('disconnected'));
      })
      .finally(() => {
        this.startPromise = null;
      });
  }

  ngOnDestroy(): void {
    if (this.connection && this.connection.state !== HubConnectionState.Disconnected) {
      void this.connection.stop();
    }
    this.clipsChangedSubject.complete();
    this.companionStatusSubject.complete();
    this.triggerClipSubject.complete();
  }
}
