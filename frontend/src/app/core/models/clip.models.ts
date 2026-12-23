export type StreamPlatform = 'YouTube' | 'Facebook';

export type TriggerSource =
  | 'ManualUpload'
  | 'Hotkey'
  | 'ModButton'
  | 'VoiceKeyword'
  | 'ChatSpike'
  | 'AudioPeak';

export type ClipStatus =
  | 'New'
  | 'Claimed'
  | 'Editing'
  | 'PendingReview'
  | 'ChangesRequested'
  | 'Approved'
  | 'Skipped';

export interface ChannelDto {
  id: string;
  channelName: string;
  platform: StreamPlatform;
  externalChannelId?: string | null;
  companionKey: string;
  createdAt: string;
  isCompanionOnline: boolean;
  obsConnected: boolean;
}

export interface CompanionStatusDto {
  companionKey: string;
  isOnline: boolean;
  obsConnected: boolean;
  connectionCount: number;
}

export interface ClipsChangedEvent {
  clipId: string;
  reason: string;
}

export interface TriggerClipEvent {
  clipId: string;
  sessionId: string;
  companionKey: string;
  title: string;
  offsetSeconds: number;
  source: TriggerSource;
}

export interface SessionDto {
  id: string;
  channelId: string;
  title: string;
  platformVideoUrl?: string | null;
  isLive: boolean;
  startedAt: string;
}

export interface ReviewCommentDto {
  id: string;
  authorName: string;
  videoTimestampSeconds: number;
  body: string;
  createdAt: string;
}

export interface ClipItemDto {
  id: string;
  streamSessionId: string;
  sessionTitle: string;
  channelName: string;
  platform: StreamPlatform;
  title: string;
  source: TriggerSource;
  status: ClipStatus;
  offsetSeconds: number;
  hasRawClip: boolean;
  hasEditedClip: boolean;
  fileSizeBytes: number;
  createdAt: string;
  comments: ReviewCommentDto[];
}
