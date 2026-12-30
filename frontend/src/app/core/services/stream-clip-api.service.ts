import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { getApiOrigin } from '../config/app-config';
import {
  AiStatusDto,
  AnalyzeVodResponseDto,
  ChannelDto,
  ClipItemDto,
  ClipStatus,
  CompanionStatusDto,
  ReviewCommentDto,
  SessionDto,
  StreamPlatform,
  TriggerSource,
} from '../models/clip.models';

@Injectable({ providedIn: 'root' })
export class StreamClipApiService {
  private readonly http = inject(HttpClient);
  readonly apiOrigin = getApiOrigin();
  private readonly baseUrl = `${this.apiOrigin}/api`;

  getChannels(): Observable<ChannelDto[]> {
    return this.http.get<ChannelDto[]>(`${this.baseUrl}/channels`);
  }

  getCompanionStatus(companionKey: string): Observable<CompanionStatusDto> {
    return this.http.get<CompanionStatusDto>(
      `${this.baseUrl}/channels/${encodeURIComponent(companionKey)}/companion-status`
    );
  }

  createChannel(payload: {
    channelName: string;
    platform: StreamPlatform;
    externalChannelId?: string;
  }): Observable<ChannelDto> {
    return this.http.post<ChannelDto>(`${this.baseUrl}/channels`, payload);
  }

  getSessions(channelId: string): Observable<SessionDto[]> {
    return this.http.get<SessionDto[]>(`${this.baseUrl}/channels/${channelId}/sessions`);
  }

  createSession(payload: {
    channelId: string;
    title: string;
    platformVideoUrl?: string;
    isLive: boolean;
  }): Observable<SessionDto> {
    return this.http.post<SessionDto>(`${this.baseUrl}/channels/sessions`, payload);
  }

  getClips(status?: ClipStatus): Observable<ClipItemDto[]> {
    let params = new HttpParams();
    if (status) {
      params = params.set('status', status);
    }
    return this.http.get<ClipItemDto[]>(`${this.baseUrl}/clips`, { params });
  }

  markHighlight(payload: {
    companionKey: string;
    title?: string;
    source: TriggerSource;
    offsetSeconds: number;
    delaySeconds?: number;
    preBufferSeconds?: number;
    postBufferSeconds?: number;
  }): Observable<ClipItemDto> {
    return this.http.post<ClipItemDto>(`${this.baseUrl}/clips/mark`, payload);
  }

  analyzeRawClip(clipId: string, force = false): Observable<ClipItemDto> {
    const params = force ? new HttpParams().set('force', 'true') : undefined;
    return this.http.post<ClipItemDto>(`${this.baseUrl}/clips/${clipId}/analyze-raw`, {}, { params });
  }

  analyzeEditedClip(clipId: string, force = false): Observable<ClipItemDto> {
    const params = force ? new HttpParams().set('force', 'true') : undefined;
    return this.http.post<ClipItemDto>(
      `${this.baseUrl}/clips/${clipId}/analyze-edited`,
      {},
      { params }
    );
  }

  getAiStatus(): Observable<AiStatusDto> {
    return this.http.get<AiStatusDto>(`${this.baseUrl}/clips/ai-status`);
  }

  analyzeYoutubeVod(payload: {
    youTubeUrl: string;
    companionKey?: string;
    language?: string;
    startSeconds?: number;
    endSeconds?: number;
  }): Observable<AnalyzeVodResponseDto> {
    return this.http.post<AnalyzeVodResponseDto>(`${this.baseUrl}/clips/analyze-vod`, payload);
  }

  subtitlesUrl(clipId: string): string {
    return `${this.baseUrl}/clips/${clipId}/subtitles.srt`;
  }

  uploadRawClip(sessionId: string, file: File, title?: string): Observable<ClipItemDto> {
    const form = new FormData();
    form.append('sessionId', sessionId);
    if (title) {
      form.append('title', title);
    }
    form.append('file', file);
    return this.http.post<ClipItemDto>(`${this.baseUrl}/clips/upload-raw`, form);
  }

  attachRawClip(clipId: string, file: File): Observable<ClipItemDto> {
    const form = new FormData();
    form.append('clipId', clipId);
    form.append('file', file);
    return this.http.post<ClipItemDto>(`${this.baseUrl}/clips/upload-raw`, form);
  }

  uploadEditedClip(clipId: string, file: File): Observable<ClipItemDto> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<ClipItemDto>(`${this.baseUrl}/clips/${clipId}/upload-edited`, form);
  }

  updateStatus(clipId: string, status: ClipStatus): Observable<ClipItemDto> {
    return this.http.patch<ClipItemDto>(`${this.baseUrl}/clips/${clipId}/status`, { status });
  }

  addComment(
    clipId: string,
    payload: { videoTimestampSeconds: number; body: string; authorName?: string }
  ): Observable<ReviewCommentDto> {
    return this.http.post<ReviewCommentDto>(`${this.baseUrl}/clips/${clipId}/comments`, payload);
  }

  mediaUrl(clipId: string, kind: 'raw' | 'edited'): string {
    return `${this.baseUrl}/clips/${clipId}/media/${kind}`;
  }
}
